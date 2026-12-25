namespace Gift.Core.Encoding;

/// <summary>A minimal growable byte buffer that is reused between frames.</summary>
internal sealed class ByteBuffer
{
    private byte[] _data;

    public ByteBuffer(int initialCapacity = 4096) => _data = new byte[initialCapacity];

    public int Length { get; private set; }

    public ReadOnlySpan<byte> Span => _data.AsSpan(0, Length);

    public void Clear() => Length = 0;

    public void Write(byte value)
    {
        if (Length == _data.Length)
        {
            Grow(1);
        }

        _data[Length++] = value;
    }

    public void Write(ReadOnlySpan<byte> values)
    {
        if (Length + values.Length > _data.Length)
        {
            Grow(values.Length);
        }

        values.CopyTo(_data.AsSpan(Length));
        Length += values.Length;
    }

    private void Grow(int extra)
    {
        int size = Math.Max(_data.Length * 2, Length + extra);
        Array.Resize(ref _data, size);
    }
}
