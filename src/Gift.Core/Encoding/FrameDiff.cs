namespace Gift.Core.Encoding;

internal static class FrameDiff
{
    /// <summary>Finds the smallest rectangle containing every pixel that differs between two frames.</summary>
    /// <returns>False if the frames are identical.</returns>
    public static bool TryGetChangedBounds(ReadOnlySpan<uint> previous, ReadOnlySpan<uint> current, int width, int height, out PixelRect bounds)
    {
        int top = 0;
        while (top < height && Row(previous, top, width).SequenceEqual(Row(current, top, width)))
        {
            top++;
        }

        if (top == height)
        {
            bounds = default;
            return false;
        }

        int bottom = height - 1;
        while (bottom > top && Row(previous, bottom, width).SequenceEqual(Row(current, bottom, width)))
        {
            bottom--;
        }

        int left = width;
        int right = -1;
        for (int y = top; y <= bottom; y++)
        {
            var p = Row(previous, y, width);
            var c = Row(current, y, width);
            int first = p.CommonPrefixLength(c);
            if (first == width)
            {
                continue; // identical row
            }

            if (first < left)
            {
                left = first;
            }

            // Only columns right of the current bound can widen it.
            int last = width - 1;
            while (last > right && p[last] == c[last])
            {
                last--;
            }

            if (last > right)
            {
                right = last;
            }
        }

        bounds = PixelRect.FromEdges(left, top, right + 1, bottom + 1);
        return true;
    }

    private static ReadOnlySpan<uint> Row(ReadOnlySpan<uint> pixels, int y, int width) => pixels.Slice(y * width, width);
}
