using System.Buffers;

namespace Gift.Core.Encoding;

/// <summary>A frame that has been diffed, quantized and LZW-compressed, ready to be written to a GIF.</summary>
internal sealed class EncodedFrame
{
    private EncodedFrame(TimeSpan timestamp)
    {
        Timestamp = timestamp;
        IsUnchanged = true;
        Palette = [];
        Data = [];
    }

    public EncodedFrame(TimeSpan timestamp, PixelRect bounds, int[] palette, int paletteBits, int transparentIndex, byte[] data, int dataLength)
    {
        Timestamp = timestamp;
        Bounds = bounds;
        Palette = palette;
        PaletteBits = paletteBits;
        TransparentIndex = transparentIndex;
        Data = data;
        DataLength = dataLength;
    }

    public TimeSpan Timestamp { get; }

    /// <summary>True if the frame is identical to the previous one and only extends its display time.</summary>
    public bool IsUnchanged { get; }

    /// <summary>The changed area, relative to the canvas.</summary>
    public PixelRect Bounds { get; }

    /// <summary>RGB colors (0xRRGGBB); the length is a power of two between 2 and 256.</summary>
    public int[] Palette { get; }

    public int PaletteBits { get; }

    /// <summary>Palette index used for unchanged pixels, or -1 if every pixel in <see cref="Bounds"/> changed.</summary>
    public int TransparentIndex { get; }

    /// <summary>LZW minimum code size, data sub-blocks and terminator. Rented from <see cref="ArrayPool{T}.Shared"/>.</summary>
    public byte[] Data { get; private set; }

    public int DataLength { get; }

    public static EncodedFrame Unchanged(TimeSpan timestamp) => new(timestamp);

    public void ReleaseData()
    {
        if (Data.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(Data);
            Data = [];
        }
    }
}
