using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using Gift.Core.Capture;
using Gift.Core.Encoding;
using Gift.Core.Interop;

namespace Gift.Core.Recording;

/// <summary>
/// Records a screen region straight into a GIF file. A dedicated thread captures frames at a fixed rate;
/// frames are diffed/quantized/compressed in parallel on the thread pool and written in order, so the file
/// is ready almost as soon as recording stops and raw frames never pile up in memory.
/// </summary>
public sealed class GifRecorder
{
    private const long NotStopped = -1;

    private readonly PixelRect _region;
    private readonly RecordingOptions _options;
    private readonly Channel<Frame> _frames;
    private readonly ConcurrentBag<Frame> _framePool = new();
    private readonly ConcurrentBag<FrameEncoder> _encoderPool = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = new();
    private Thread? _captureThread;
    private Task<RecordingResult?>? _encodeTask;
    private long _stopTicks = NotStopped;
    private int _framesCaptured;
    private volatile bool _discard;

    public GifRecorder(PixelRect region, RecordingOptions options, string outputPath)
    {
        if (region.IsEmpty || region.Width > ushort.MaxValue || region.Height > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(region), region, "Invalid recording region.");
        }

        _region = region;
        _options = options;
        OutputPath = outputPath;

        // Buffer up to ~256 MB of raw frames in case encoding falls behind; beyond that the capture
        // thread waits, which lowers the effective frame rate instead of exhausting memory.
        long frameBytes = (long)region.Width * region.Height * 4;
        int capacity = (int)Math.Clamp(256L * 1024 * 1024 / frameBytes, 4, 120);
        _frames = Channel.CreateBounded<Frame>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    public string OutputPath { get; }

    public PixelRect Region => _region;

    public TimeSpan Elapsed
    {
        get
        {
            long stopTicks = Interlocked.Read(ref _stopTicks);
            return stopTicks == NotStopped ? _clock.Elapsed : TimeSpan.FromTicks(stopTicks);
        }
    }

    public int FramesCaptured => Volatile.Read(ref _framesCaptured);

    /// <summary>Completes when encoding has finished. If it completes before a stop was requested, recording failed.</summary>
    public Task Completion => _encodeTask ?? Task.CompletedTask;

    public void Start()
    {
        if (_encodeTask is not null)
        {
            throw new InvalidOperationException("The recorder has already been started.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(OutputPath))!);
        _clock.Start();
        _encodeTask = Task.Run(EncodeAsync);
        _captureThread = new Thread(CaptureLoop)
        {
            IsBackground = true,
            Name = "Gift capture",
            Priority = ThreadPriority.AboveNormal,
        };
        _captureThread.Start();
    }

    /// <summary>Stops capturing, finishes encoding and returns the recorded GIF.</summary>
    public async Task<RecordingResult> StopAsync()
    {
        var encodeTask = _encodeTask ?? throw new InvalidOperationException("The recorder has not been started.");
        RequestStop();
        var result = await encodeTask.ConfigureAwait(false);
        return result ?? throw new InvalidOperationException("The recording was discarded.");
    }

    /// <summary>Stops capturing and deletes the output file.</summary>
    public async Task DiscardAsync()
    {
        var encodeTask = _encodeTask ?? throw new InvalidOperationException("The recorder has not been started.");
        _discard = true;
        RequestStop();
        try
        {
            await encodeTask.ConfigureAwait(false);
        }
        catch
        {
            // The recording is thrown away anyway.
        }

        // Discard is only successful when the temporary recording has actually gone.
        File.Delete(OutputPath);
    }

    private void RequestStop()
    {
        Interlocked.CompareExchange(ref _stopTicks, _clock.Elapsed.Ticks, NotStopped);
        _stop.Cancel();
    }

    private void CaptureLoop()
    {
        NativeMethods.timeBeginPeriod(1); // make the waits below accurate to ~1 ms
        Exception? error = null;
        try
        {
            using var capturer = new ScreenCapturer(_region, _options.UseCaptureBlt);
            var token = _stop.Token;
            var interval = TimeSpan.FromSeconds(1.0 / Math.Clamp(_options.FrameRate, 1, 50));
            var due = TimeSpan.Zero;

            while (!token.IsCancellationRequested)
            {
                var frame = RentFrame();
                var timestamp = _clock.Elapsed;
                if (capturer.TryCapture(frame, _options.CaptureCursor))
                {
                    frame.Timestamp = timestamp;
                    frame.SetReferences(2); // released by its own encode task and by the next frame's
                    if (!Enqueue(frame, token))
                    {
                        break;
                    }

                    Interlocked.Increment(ref _framesCaptured);
                }
                else
                {
                    _framePool.Add(frame); // desktop unreadable right now; the last frame stays on screen
                }

                due += interval;
                var now = _clock.Elapsed;
                if (due <= now)
                {
                    due = now; // running late: capture again right away rather than bursting to catch up
                }
                else
                {
                    token.WaitHandle.WaitOne(due - now);
                }
            }
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            Interlocked.CompareExchange(ref _stopTicks, _clock.Elapsed.Ticks, NotStopped);
            _frames.Writer.TryComplete(error);
            NativeMethods.timeEndPeriod(1);
        }
    }

    private bool Enqueue(Frame frame, CancellationToken token)
    {
        try
        {
            while (!_frames.Writer.TryWrite(frame))
            {
                // The encoder is behind; wait for room.
                if (!_frames.Writer.WaitToWriteAsync(token).AsTask().GetAwaiter().GetResult())
                {
                    return false;
                }
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<RecordingResult?> EncodeAsync()
    {
        int maxInFlight = Math.Clamp(Environment.ProcessorCount - 1, 1, 8);
        var inFlight = new Queue<Task<EncodedFrame>>();
        Frame? previous = null;
        GifSequenceWriter writer;

        try
        {
            await using (var file = new FileStream(OutputPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
            {
                writer = new GifSequenceWriter(file, _region.Width, _region.Height);

                await foreach (var frame in _frames.Reader.ReadAllAsync().ConfigureAwait(false))
                {
                    if (_discard)
                    {
                        break;
                    }

                    var prev = previous;
                    inFlight.Enqueue(Task.Run(() => EncodeFrame(prev, frame)));
                    previous = frame;

                    // Write finished frames in order; block only when too many are in flight.
                    while (inFlight.Count > 0 && (inFlight.Count >= maxInFlight || inFlight.Peek().IsCompleted))
                    {
                        writer.Add(await inFlight.Dequeue().ConfigureAwait(false));
                    }
                }

                while (inFlight.Count > 0)
                {
                    writer.Add(await inFlight.Dequeue().ConfigureAwait(false));
                }

                if (_discard)
                {
                    return null;
                }

                if (previous is null)
                {
                    throw new InvalidOperationException("No frames were captured.");
                }

                ReleaseFrame(previous); // nothing will diff against it any more
                writer.Complete(TimeSpan.FromTicks(Interlocked.Read(ref _stopTicks)));
            }

            return new RecordingResult(
                OutputPath,
                _region.Width,
                _region.Height,
                writer.FrameCount,
                writer.Duration,
                new FileInfo(OutputPath).Length);
        }
        catch
        {
            _stop.Cancel(); // make sure the capture thread doesn't wait for a reader that is gone
            throw;
        }
    }

    private EncodedFrame EncodeFrame(Frame? previous, Frame current)
    {
        if (!_encoderPool.TryTake(out var encoder))
        {
            encoder = new FrameEncoder();
        }

        try
        {
            return encoder.Encode(previous, current, _options.MaxColors);
        }
        finally
        {
            _encoderPool.Add(encoder);
            if (previous is not null)
            {
                ReleaseFrame(previous);
            }

            ReleaseFrame(current);
        }
    }

    private Frame RentFrame() =>
        _framePool.TryTake(out var frame) ? frame : new Frame(_region.Width, _region.Height);

    private void ReleaseFrame(Frame frame)
    {
        if (frame.Release())
        {
            _framePool.Add(frame);
        }
    }
}
