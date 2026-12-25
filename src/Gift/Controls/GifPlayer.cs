using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Gift.Controls;

/// <summary>
/// Plays an animated GIF into a <see cref="WriteableBitmap"/>. WPF's Image control only shows the first
/// frame, so frames are decoded with WIC and composited here (partial frames drawn over the previous
/// ones, honouring transparency and the disposal method), one frame at a time.
/// </summary>
internal sealed class GifPlayer : IDisposable
{
    private readonly GifBitmapDecoder _decoder;
    private readonly FrameInfo[] _frames;
    private readonly WriteableBitmap _canvas;
    private readonly DispatcherTimer _timer;
    private byte[] _buffer = [];
    private int _current = -1;

    public GifPlayer(string path)
    {
        // Decode from memory so the file isn't kept open (it may be copied, saved or deleted meanwhile).
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 13)
        {
            throw new FileFormatException("Not a GIF file.");
        }

        _decoder = new GifBitmapDecoder(new MemoryStream(bytes), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
        _frames = _decoder.Frames.Select(ReadFrameInfo).ToArray();

        // Canvas size is the logical screen size from the GIF header (bytes 6-9).
        int width = BitConverter.ToUInt16(bytes, 6);
        int height = BitConverter.ToUInt16(bytes, 8);
        _canvas = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        _timer = new DispatcherTimer(DispatcherPriority.Render);
        _timer.Tick += (_, _) => ShowNextFrame();
        ShowNextFrame();
    }

    public ImageSource Source => _canvas;

    public void Play()
    {
        if (_frames.Length > 1)
        {
            _timer.Start();
        }
    }

    public void Pause() => _timer.Stop();

    public void Dispose() => Pause();

    private static FrameInfo ReadFrameInfo(BitmapFrame frame)
    {
        var metadata = frame.Metadata as BitmapMetadata;

        int Query(string query, int fallback)
        {
            try
            {
                return metadata?.GetQuery(query) is { } value ? Convert.ToInt32(value) : fallback;
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                return fallback;
            }
        }

        int delay = Query("/grctlext/Delay", 10);
        return new FrameInfo(
            Query("/imgdesc/Left", 0),
            Query("/imgdesc/Top", 0),
            frame.PixelWidth,
            frame.PixelHeight,
            TimeSpan.FromMilliseconds(delay <= 1 ? 100 : delay * 10), // browsers treat 0-1 cs as 100 ms
            Query("/grctlext/Disposal", 0));
    }

    private void ShowNextFrame()
    {
        int next = (_current + 1) % _frames.Length;
        _canvas.Lock();
        try
        {
            if (next == 0)
            {
                Clear(new Int32Rect(0, 0, _canvas.PixelWidth, _canvas.PixelHeight));
            }
            else if (_frames[_current].Disposal == 2)
            {
                var previous = _frames[_current];
                Clear(new Int32Rect(previous.Left, previous.Top, previous.Width, previous.Height));
            }

            Draw(next);
            _canvas.AddDirtyRect(new Int32Rect(0, 0, _canvas.PixelWidth, _canvas.PixelHeight));
        }
        finally
        {
            _canvas.Unlock();
        }

        _current = next;
        _timer.Interval = _frames[next].Delay;
    }

    private unsafe void Draw(int index)
    {
        var info = _frames[index];
        var source = new FormatConvertedBitmap(_decoder.Frames[index], PixelFormats.Bgra32, null, 0);
        int stride = info.Width * 4;
        if (_buffer.Length < stride * info.Height)
        {
            _buffer = new byte[stride * info.Height];
        }

        source.CopyPixels(_buffer, stride, 0);

        int canvasWidth = _canvas.PixelWidth;
        int canvasHeight = _canvas.PixelHeight;
        byte* canvas = (byte*)_canvas.BackBuffer;
        int canvasStride = _canvas.BackBufferStride;
        fixed (byte* pixels = _buffer)
        {
            for (int y = 0; y < info.Height; y++)
            {
                int cy = info.Top + y;
                if (cy < 0 || cy >= canvasHeight)
                {
                    continue;
                }

                uint* src = (uint*)(pixels + y * stride);
                uint* dst = (uint*)(canvas + cy * canvasStride);
                for (int x = 0; x < info.Width; x++)
                {
                    int cx = info.Left + x;
                    if (cx >= 0 && cx < canvasWidth && src[x] >> 24 != 0)
                    {
                        dst[cx] = src[x]; // transparent pixels keep what the previous frames drew
                    }
                }
            }
        }
    }

    private unsafe void Clear(Int32Rect rect)
    {
        byte* canvas = (byte*)_canvas.BackBuffer;
        int canvasStride = _canvas.BackBufferStride;
        int right = Math.Min(rect.X + rect.Width, _canvas.PixelWidth);
        int bottom = Math.Min(rect.Y + rect.Height, _canvas.PixelHeight);
        for (int y = Math.Max(rect.Y, 0); y < bottom; y++)
        {
            uint* row = (uint*)(canvas + y * canvasStride);
            for (int x = Math.Max(rect.X, 0); x < right; x++)
            {
                row[x] = 0;
            }
        }
    }

    private readonly record struct FrameInfo(int Left, int Top, int Width, int Height, TimeSpan Delay, int Disposal);
}
