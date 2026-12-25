using System.Numerics;
using System.Runtime.InteropServices;

namespace Gift.Core.Capture;

internal static class PixelOps
{
    private const uint AlphaMask = 0xFF000000;

    /// <summary>
    /// GDI leaves the alpha byte of a screen copy undefined (usually 0, but the cursor overlay may set it),
    /// so force every pixel opaque to make pixel comparisons exact.
    /// </summary>
    public static void SetOpaque(Span<uint> pixels)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var mask = new Vector<uint>(AlphaMask);
            var vectors = MemoryMarshal.Cast<uint, Vector<uint>>(pixels);
            for (int v = 0; v < vectors.Length; v++)
            {
                vectors[v] |= mask;
            }

            i = vectors.Length * Vector<uint>.Count;
        }

        for (; i < pixels.Length; i++)
        {
            pixels[i] |= AlphaMask;
        }
    }
}
