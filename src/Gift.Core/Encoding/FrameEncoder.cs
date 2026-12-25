using System.Buffers;
using Gift.Core.Capture;

namespace Gift.Core.Encoding;

/// <summary>
/// Turns a captured frame into GIF image data. Only the rectangle that changed since the previous frame is
/// encoded, and pixels inside it that did not change become transparent so the previous frame shows
/// through. Instances hold reusable scratch buffers and are not thread-safe.
/// </summary>
internal sealed class FrameEncoder
{
    private readonly ExactColorTable _exactColors = new();
    private readonly WuQuantizer _quantizer = new();
    private readonly NearestColorMapper _mapper = new();
    private readonly LzwEncoder _lzw = new();
    private readonly ByteBuffer _output = new(64 * 1024);
    private readonly int[] _colors = new int[256];
    private byte[] _indices = [];

    /// <param name="previous">The previous frame, or null for the first frame (encoded in full).</param>
    /// <param name="current">The frame to encode.</param>
    /// <param name="maxColors">Palette size limit, 2..256 (including the transparent entry).</param>
    public EncodedFrame Encode(Frame? previous, Frame current, int maxColors)
    {
        int width = current.Width;
        PixelRect bounds;
        if (previous is null)
        {
            bounds = new PixelRect(0, 0, width, current.Height);
        }
        else if (!FrameDiff.TryGetChangedBounds(previous.Pixels, current.Pixels, width, current.Height, out bounds))
        {
            return EncodedFrame.Unchanged(current.Timestamp);
        }

        uint[] cur = current.Pixels;
        uint[]? prev = previous?.Pixels;

        // Pass 1: can the changed pixels use an exact palette, and does any pixel inside the bounds stay
        // the same (and therefore need the transparent palette slot)?
        _exactColors.Reset();
        bool exact = true;
        bool hasTransparent = false;
        int lastRgb = -1;
        for (int y = bounds.Y; y < bounds.Bottom; y++)
        {
            int rowStart = y * width;
            for (int i = rowStart + bounds.X, end = rowStart + bounds.Right; i < end; i++)
            {
                uint c = cur[i];
                if (prev is not null && prev[i] == c)
                {
                    hasTransparent = true;
                    continue;
                }

                int rgb = (int)(c & 0xFFFFFF);
                if (exact && rgb != lastRgb)
                {
                    exact = _exactColors.TryAdd(rgb);
                    lastRgb = rgb;
                }
            }

            if (!exact && (hasTransparent || prev is null))
            {
                break; // nothing more to learn from this pass
            }
        }

        int colorBudget = Math.Clamp(maxColors, 2, 256) - (hasTransparent ? 1 : 0);
        bool useExact = exact && _exactColors.Count <= colorBudget;
        int colorCount;
        if (useExact)
        {
            colorCount = _exactColors.Count;
            _exactColors.Colors.CopyTo(_colors);
        }
        else
        {
            colorCount = BuildQuantizedPalette(prev, cur, width, bounds, colorBudget);
            _mapper.SetPalette(_colors.AsSpan(0, colorCount));
        }

        int transparentIndex = hasTransparent ? colorCount : -1;
        int entries = colorCount + (hasTransparent ? 1 : 0);
        int paletteBits = 1;
        while ((1 << paletteBits) < entries)
        {
            paletteBits++;
        }

        var palette = new int[1 << paletteBits];
        _colors.AsSpan(0, colorCount).CopyTo(palette);

        // Pass 2: palette indices for the changed rectangle.
        int pixelCount = bounds.Width * bounds.Height;
        if (_indices.Length < pixelCount)
        {
            _indices = new byte[pixelCount];
        }

        byte transparent = (byte)Math.Max(transparentIndex, 0);
        int cachedRgb = -1;
        byte cachedIndex = 0;
        int k = 0;
        for (int y = bounds.Y; y < bounds.Bottom; y++)
        {
            int rowStart = y * width;
            for (int i = rowStart + bounds.X, end = rowStart + bounds.Right; i < end; i++)
            {
                uint c = cur[i];
                if (prev is not null && prev[i] == c)
                {
                    _indices[k++] = transparent;
                    continue;
                }

                int rgb = (int)(c & 0xFFFFFF);
                if (rgb != cachedRgb)
                {
                    cachedIndex = useExact ? _exactColors.IndexOf(rgb) : _mapper.Map(rgb);
                    cachedRgb = rgb;
                }

                _indices[k++] = cachedIndex;
            }
        }

        _output.Clear();
        _lzw.Encode(_indices.AsSpan(0, pixelCount), paletteBits, _output);
        byte[] data = ArrayPool<byte>.Shared.Rent(_output.Length);
        _output.Span.CopyTo(data);

        return new EncodedFrame(current.Timestamp, bounds, palette, paletteBits, transparentIndex, data, _output.Length);
    }

    private int BuildQuantizedPalette(uint[]? prev, uint[] cur, int width, PixelRect bounds, int maxColors)
    {
        _quantizer.Reset();

        // Screen content has long runs of identical pixels; add each run to the histogram once.
        int runRgb = -1;
        int runLength = 0;
        for (int y = bounds.Y; y < bounds.Bottom; y++)
        {
            int rowStart = y * width;
            for (int i = rowStart + bounds.X, end = rowStart + bounds.Right; i < end; i++)
            {
                uint c = cur[i];
                if (prev is not null && prev[i] == c)
                {
                    continue;
                }

                int rgb = (int)(c & 0xFFFFFF);
                if (rgb == runRgb)
                {
                    runLength++;
                }
                else
                {
                    if (runLength > 0)
                    {
                        _quantizer.Add(runRgb, runLength);
                    }

                    runRgb = rgb;
                    runLength = 1;
                }
            }
        }

        if (runLength > 0)
        {
            _quantizer.Add(runRgb, runLength);
        }

        return _quantizer.BuildPalette(maxColors, _colors);
    }
}
