namespace Gift.Core.Encoding;

/// <summary>
/// Writes encoded frames in capture order. Frames identical to their predecessor are folded into the
/// previous frame's display time, and capture timestamps are turned into GIF delays (centiseconds) by
/// rounding the cumulative time, so rounding errors never add up.
/// </summary>
internal sealed class GifSequenceWriter
{
    // Browsers and most viewers treat delays of 0 or 1 cs as 10 cs, so never go below 2 (50 fps).
    private const int MinDelay = 2;

    // A transparent pixel keeps the previous canvas intact (disposal 1) without duplicating its image data.
    // LZW: minimum code size 2, two bytes containing [clear, index 0, end], then the block terminator.
    private static readonly EncodedFrame HoldFrame = new(
        TimeSpan.Zero, new PixelRect(0, 0, 1, 1), [0, 0], paletteBits: 1, transparentIndex: 0,
        data: [2, 2, 0x44, 0x01, 0], dataLength: 5);

    private readonly GifWriter _writer;
    private EncodedFrame? _pending;
    private TimeSpan _origin;
    private bool _started;
    private int _elapsedCentiseconds;

    public GifSequenceWriter(Stream stream, int width, int height) => _writer = new GifWriter(stream, width, height);

    /// <summary>Number of frames written so far (the pending frame is not counted until it is written).</summary>
    public int FrameCount => _writer.FrameCount;

    /// <summary>Total play time of the frames written so far.</summary>
    public TimeSpan Duration => TimeSpan.FromMilliseconds(_elapsedCentiseconds * 10.0);

    public void Add(EncodedFrame frame)
    {
        if (!_started)
        {
            if (frame.IsUnchanged)
            {
                throw new InvalidOperationException("The first frame must contain image data.");
            }

            _origin = frame.Timestamp;
            _started = true;
        }

        if (frame.IsUnchanged)
        {
            return; // the pending frame simply stays on screen longer
        }

        if (_pending is not null)
        {
            WritePending(frame.Timestamp);
        }

        _pending = frame;
    }

    /// <summary>Writes the last frame, shown until <paramref name="endTime"/>, and the GIF trailer.</summary>
    public void Complete(TimeSpan endTime)
    {
        if (_pending is null)
        {
            throw new InvalidOperationException("No frames were added.");
        }

        WritePending(endTime);
        _writer.WriteTrailer();
    }

    private void WritePending(TimeSpan end)
    {
        var frame = _pending!;
        try
        {
            int target = checked((int)Math.Round((end - _origin).TotalMilliseconds / 10.0, MidpointRounding.AwayFromZero));
            target = Math.Max(target, checked(_elapsedCentiseconds + MinDelay));
            while (_elapsedCentiseconds < target)
            {
                // GIF's delay is 16 bits. Leave at least MinDelay for the last part of a long pause.
                int remaining = target - _elapsedCentiseconds;
                int delay = remaining > ushort.MaxValue ? Math.Min(ushort.MaxValue, remaining - MinDelay) : remaining;
                _writer.WriteFrame(frame, delay);
                _elapsedCentiseconds += delay;
                frame = HoldFrame;
            }
        }
        finally
        {
            _pending!.ReleaseData();
            _pending = null;
        }
    }
}
