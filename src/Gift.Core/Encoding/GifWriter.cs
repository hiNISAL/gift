using System.Buffers.Binary;

namespace Gift.Core.Encoding;

/// <summary>
/// Writes the GIF89a container. The first frame's palette becomes the global color table; later frames
/// carry local color tables. Every frame uses disposal method 1 ("do not dispose") so partial frames are
/// drawn on top of what is already shown.
/// </summary>
internal sealed class GifWriter
{
    private readonly Stream _stream;
    private readonly int _width;
    private readonly int _height;

    public GifWriter(Stream stream, int width, int height)
    {
        if (width is < 1 or > ushort.MaxValue || height is < 1 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "GIF dimensions must be between 1 and 65535.");
        }

        _stream = stream;
        _width = width;
        _height = height;
    }

    public int FrameCount { get; private set; }

    public void WriteFrame(EncodedFrame frame, int delayCentiseconds)
    {
        if (frame.IsUnchanged)
        {
            throw new ArgumentException("Unchanged frames have no image data.", nameof(frame));
        }

        bool first = FrameCount == 0;
        if (first)
        {
            if (frame.Bounds != new PixelRect(0, 0, _width, _height))
            {
                throw new InvalidOperationException("The first frame must cover the whole canvas.");
            }

            WriteHeader(frame.Palette, frame.PaletteBits);
        }

        WriteGraphicControlExtension(delayCentiseconds, frame.TransparentIndex);
        WriteImageDescriptor(frame.Bounds, first ? 0 : 0x80 | (frame.PaletteBits - 1));
        if (!first)
        {
            WriteColorTable(frame.Palette);
        }

        _stream.Write(frame.Data, 0, frame.DataLength);
        FrameCount++;
    }

    public void WriteTrailer() => _stream.WriteByte(0x3B);

    private void WriteHeader(int[] globalPalette, int paletteBits)
    {
        Span<byte> header = stackalloc byte[13];
        "GIF89a"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)_width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)_height);
        header[10] = (byte)(0x80 | 0x70 | (paletteBits - 1)); // global color table, 8-bit color resolution
        header[11] = 0; // background color index
        header[12] = 0; // no pixel aspect ratio
        _stream.Write(header);

        WriteColorTable(globalPalette);

        // NETSCAPE2.0 application extension: loop forever.
        _stream.Write([0x21, 0xFF, 0x0B]);
        _stream.Write("NETSCAPE2.0"u8);
        _stream.Write([0x03, 0x01, 0x00, 0x00, 0x00]);
    }

    private void WriteGraphicControlExtension(int delayCentiseconds, int transparentIndex)
    {
        Span<byte> block = stackalloc byte[8];
        block[0] = 0x21; // extension introducer
        block[1] = 0xF9; // graphic control label
        block[2] = 4;    // block size
        block[3] = (byte)((1 << 2) | (transparentIndex >= 0 ? 1 : 0)); // disposal 1 = do not dispose
        BinaryPrimitives.WriteUInt16LittleEndian(block[4..], (ushort)Math.Clamp(delayCentiseconds, 0, ushort.MaxValue));
        block[6] = (byte)Math.Max(transparentIndex, 0);
        block[7] = 0; // block terminator
        _stream.Write(block);
    }

    private void WriteImageDescriptor(PixelRect bounds, int packedFields)
    {
        Span<byte> block = stackalloc byte[10];
        block[0] = 0x2C;
        BinaryPrimitives.WriteUInt16LittleEndian(block[1..], (ushort)bounds.X);
        BinaryPrimitives.WriteUInt16LittleEndian(block[3..], (ushort)bounds.Y);
        BinaryPrimitives.WriteUInt16LittleEndian(block[5..], (ushort)bounds.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(block[7..], (ushort)bounds.Height);
        block[9] = (byte)packedFields;
        _stream.Write(block);
    }

    private void WriteColorTable(int[] palette)
    {
        var table = new byte[palette.Length * 3];
        for (int i = 0; i < palette.Length; i++)
        {
            table[i * 3] = (byte)(palette[i] >> 16);
            table[i * 3 + 1] = (byte)(palette[i] >> 8);
            table[i * 3 + 2] = (byte)palette[i];
        }

        _stream.Write(table);
    }
}
