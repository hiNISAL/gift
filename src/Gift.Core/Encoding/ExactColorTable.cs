namespace Gift.Core.Encoding;

/// <summary>
/// Collects up to 256 distinct RGB colors. When a frame has few colors (typical for UI recordings)
/// they are used as the palette directly, which makes the frame lossless.
/// </summary>
internal sealed class ExactColorTable
{
    public const int MaxColors = 256;
    private const int Capacity = 512; // power of two, at most half full
    private const int Empty = -1;     // colors are 24-bit, so -1 never collides

    private readonly int[] _keys = new int[Capacity];
    private readonly byte[] _indices = new byte[Capacity];
    private readonly int[] _colors = new int[MaxColors];

    public int Count { get; private set; }

    public ReadOnlySpan<int> Colors => _colors.AsSpan(0, Count);

    public void Reset()
    {
        Array.Fill(_keys, Empty);
        Count = 0;
    }

    /// <summary>Adds <paramref name="rgb"/>; returns false if the table already holds 256 other colors.</summary>
    public bool TryAdd(int rgb)
    {
        int slot = Hash(rgb);
        while (true)
        {
            int key = _keys[slot];
            if (key == rgb)
            {
                return true;
            }

            if (key == Empty)
            {
                if (Count == MaxColors)
                {
                    return false;
                }

                _keys[slot] = rgb;
                _indices[slot] = (byte)Count;
                _colors[Count++] = rgb;
                return true;
            }

            slot = (slot + 1) & (Capacity - 1);
        }
    }

    /// <summary>Returns the palette index of a color previously added with <see cref="TryAdd"/>.</summary>
    public byte IndexOf(int rgb)
    {
        int slot = Hash(rgb);
        while (_keys[slot] != rgb)
        {
            if (_keys[slot] == Empty)
            {
                throw new InvalidOperationException("Color is not in the table.");
            }

            slot = (slot + 1) & (Capacity - 1);
        }

        return _indices[slot];
    }

    private static int Hash(int rgb) => (int)(((uint)rgb * 2654435761u) >> 23); // top 9 bits
}
