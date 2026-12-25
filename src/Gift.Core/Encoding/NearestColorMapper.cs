namespace Gift.Core.Encoding;

/// <summary>Maps RGB colors to the closest palette entry, with a direct-mapped cache for repeated colors.</summary>
internal sealed class NearestColorMapper
{
    private const int CacheBits = 16;
    private const int Empty = -1;

    private readonly int[] _cacheKeys = new int[1 << CacheBits];
    private readonly byte[] _cacheValues = new byte[1 << CacheBits];
    private readonly int[] _red = new int[256];
    private readonly int[] _green = new int[256];
    private readonly int[] _blue = new int[256];
    private int _count;

    public void SetPalette(ReadOnlySpan<int> palette)
    {
        _count = palette.Length;
        for (int i = 0; i < palette.Length; i++)
        {
            _red[i] = (palette[i] >> 16) & 0xFF;
            _green[i] = (palette[i] >> 8) & 0xFF;
            _blue[i] = palette[i] & 0xFF;
        }

        Array.Fill(_cacheKeys, Empty);
    }

    public byte Map(int rgb)
    {
        int slot = (int)(((uint)rgb * 2654435761u) >> (32 - CacheBits));
        if (_cacheKeys[slot] == rgb)
        {
            return _cacheValues[slot];
        }

        byte index = FindNearest(rgb);
        _cacheKeys[slot] = rgb;
        _cacheValues[slot] = index;
        return index;
    }

    private byte FindNearest(int rgb)
    {
        int r = (rgb >> 16) & 0xFF;
        int g = (rgb >> 8) & 0xFF;
        int b = rgb & 0xFF;
        int best = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < _count; i++)
        {
            int dr = r - _red[i];
            int dg = g - _green[i];
            int db = b - _blue[i];
            int distance = dr * dr + dg * dg + db * db;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
                if (distance == 0)
                {
                    break;
                }
            }
        }

        return (byte)best;
    }
}
