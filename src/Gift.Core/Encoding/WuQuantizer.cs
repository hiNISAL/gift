namespace Gift.Core.Encoding;

/// <summary>
/// Xiaolin Wu's color quantizer ("Efficient Statistical Computations for Optimal Color Quantization",
/// Graphics Gems II). Colors are binned into a 32x32x32 histogram; the RGB cube is then split recursively
/// along the plane that minimizes the summed variance of the two halves.
/// </summary>
internal sealed class WuQuantizer
{
    // Histogram indices run 1..32 on each axis; index 0 holds the zero base for cumulative moments.
    private const int Side = 33;
    private const int TableSize = Side * Side * Side;

    private readonly long[] _weights = new long[TableSize];
    private readonly long[] _momentsR = new long[TableSize];
    private readonly long[] _momentsG = new long[TableSize];
    private readonly long[] _momentsB = new long[TableSize];
    private readonly double[] _moments2 = new double[TableSize];
    private readonly Box[] _boxes = new Box[256];
    private readonly double[] _variances = new double[256];

    private enum Axis
    {
        Red,
        Green,
        Blue,
    }

    private struct Box
    {
        public int R0, R1, G0, G1, B0, B1, Volume;
    }

    public void Reset()
    {
        Array.Clear(_weights);
        Array.Clear(_momentsR);
        Array.Clear(_momentsG);
        Array.Clear(_momentsB);
        Array.Clear(_moments2);
    }

    /// <summary>Adds <paramref name="count"/> pixels of color <paramref name="rgb"/> (0xRRGGBB).</summary>
    public void Add(int rgb, int count)
    {
        int r = (rgb >> 16) & 0xFF;
        int g = (rgb >> 8) & 0xFF;
        int b = rgb & 0xFF;
        int index = Index((r >> 3) + 1, (g >> 3) + 1, (b >> 3) + 1);
        _weights[index] += count;
        _momentsR[index] += (long)r * count;
        _momentsG[index] += (long)g * count;
        _momentsB[index] += (long)b * count;
        _moments2[index] += (double)(r * r + g * g + b * b) * count;
    }

    /// <summary>Builds a palette of at most <paramref name="maxColors"/> colors from the added pixels.</summary>
    /// <returns>The number of colors written to <paramref name="palette"/>.</returns>
    public int BuildPalette(int maxColors, Span<int> palette)
    {
        maxColors = Math.Clamp(maxColors, 1, 256);
        ComputeCumulativeMoments();

        _boxes[0] = new Box { R0 = 0, R1 = 32, G0 = 0, G1 = 32, B0 = 0, B1 = 32, Volume = 32 * 32 * 32 };
        int boxCount = maxColors;
        int next = 0;
        for (int i = 1; i < boxCount; i++)
        {
            if (Cut(ref _boxes[next], ref _boxes[i]))
            {
                // Boxes of volume 1 cannot be split further.
                _variances[next] = _boxes[next].Volume > 1 ? Variance(in _boxes[next]) : 0;
                _variances[i] = _boxes[i].Volume > 1 ? Variance(in _boxes[i]) : 0;
            }
            else
            {
                _variances[next] = 0; // don't try to split this box again
                i--;                  // box i was not created
            }

            next = 0;
            double best = _variances[0];
            for (int k = 1; k <= i; k++)
            {
                if (_variances[k] > best)
                {
                    best = _variances[k];
                    next = k;
                }
            }

            if (best <= 0)
            {
                boxCount = i + 1;
                break;
            }
        }

        int count = 0;
        for (int k = 0; k < boxCount; k++)
        {
            long weight = Volume(in _boxes[k], _weights);
            if (weight <= 0)
            {
                continue;
            }

            int r = (int)((Volume(in _boxes[k], _momentsR) + weight / 2) / weight);
            int g = (int)((Volume(in _boxes[k], _momentsG) + weight / 2) / weight);
            int b = (int)((Volume(in _boxes[k], _momentsB) + weight / 2) / weight);
            palette[count++] = (Math.Clamp(r, 0, 255) << 16) | (Math.Clamp(g, 0, 255) << 8) | Math.Clamp(b, 0, 255);
        }

        return count;
    }

    private static int Index(int r, int g, int b) => (r * Side + g) * Side + b;

    private void ComputeCumulativeMoments()
    {
        Span<long> area = stackalloc long[Side];
        Span<long> areaR = stackalloc long[Side];
        Span<long> areaG = stackalloc long[Side];
        Span<long> areaB = stackalloc long[Side];
        Span<double> area2 = stackalloc double[Side];

        for (int r = 1; r < Side; r++)
        {
            area.Clear();
            areaR.Clear();
            areaG.Clear();
            areaB.Clear();
            area2.Clear();

            for (int g = 1; g < Side; g++)
            {
                long line = 0, lineR = 0, lineG = 0, lineB = 0;
                double line2 = 0;

                for (int b = 1; b < Side; b++)
                {
                    int index = Index(r, g, b);
                    line += _weights[index];
                    lineR += _momentsR[index];
                    lineG += _momentsG[index];
                    lineB += _momentsB[index];
                    line2 += _moments2[index];

                    area[b] += line;
                    areaR[b] += lineR;
                    areaG[b] += lineG;
                    areaB[b] += lineB;
                    area2[b] += line2;

                    int previous = index - Side * Side; // [r - 1][g][b]
                    _weights[index] = _weights[previous] + area[b];
                    _momentsR[index] = _momentsR[previous] + areaR[b];
                    _momentsG[index] = _momentsG[previous] + areaG[b];
                    _momentsB[index] = _momentsB[previous] + areaB[b];
                    _moments2[index] = _moments2[previous] + area2[b];
                }
            }
        }
    }

    /// <summary>Sum of a statistic over a box, from its cumulative moments.</summary>
    private static long Volume(in Box box, long[] moment) =>
        moment[Index(box.R1, box.G1, box.B1)]
        - moment[Index(box.R1, box.G1, box.B0)]
        - moment[Index(box.R1, box.G0, box.B1)]
        + moment[Index(box.R1, box.G0, box.B0)]
        - moment[Index(box.R0, box.G1, box.B1)]
        + moment[Index(box.R0, box.G1, box.B0)]
        + moment[Index(box.R0, box.G0, box.B1)]
        - moment[Index(box.R0, box.G0, box.B0)];

    /// <summary>Part of <see cref="Volume"/> that does not depend on the upper bound along <paramref name="axis"/>.</summary>
    private static long Bottom(in Box box, Axis axis, long[] moment) => axis switch
    {
        Axis.Red =>
            -moment[Index(box.R0, box.G1, box.B1)]
            + moment[Index(box.R0, box.G1, box.B0)]
            + moment[Index(box.R0, box.G0, box.B1)]
            - moment[Index(box.R0, box.G0, box.B0)],
        Axis.Green =>
            -moment[Index(box.R1, box.G0, box.B1)]
            + moment[Index(box.R1, box.G0, box.B0)]
            + moment[Index(box.R0, box.G0, box.B1)]
            - moment[Index(box.R0, box.G0, box.B0)],
        _ =>
            -moment[Index(box.R1, box.G1, box.B0)]
            + moment[Index(box.R1, box.G0, box.B0)]
            + moment[Index(box.R0, box.G1, box.B0)]
            - moment[Index(box.R0, box.G0, box.B0)],
    };

    /// <summary>Remainder of <see cref="Volume"/> with the upper bound along <paramref name="axis"/> replaced by <paramref name="position"/>.</summary>
    private static long Top(in Box box, Axis axis, int position, long[] moment) => axis switch
    {
        Axis.Red =>
            moment[Index(position, box.G1, box.B1)]
            - moment[Index(position, box.G1, box.B0)]
            - moment[Index(position, box.G0, box.B1)]
            + moment[Index(position, box.G0, box.B0)],
        Axis.Green =>
            moment[Index(box.R1, position, box.B1)]
            - moment[Index(box.R1, position, box.B0)]
            - moment[Index(box.R0, position, box.B1)]
            + moment[Index(box.R0, position, box.B0)],
        _ =>
            moment[Index(box.R1, box.G1, position)]
            - moment[Index(box.R1, box.G0, position)]
            - moment[Index(box.R0, box.G1, position)]
            + moment[Index(box.R0, box.G0, position)],
    };

    /// <summary>Weighted variance of a box (scaled by the pixel count, which doesn't matter for comparisons).</summary>
    private double Variance(in Box box)
    {
        double dr = Volume(in box, _momentsR);
        double dg = Volume(in box, _momentsG);
        double db = Volume(in box, _momentsB);
        double xx =
            _moments2[Index(box.R1, box.G1, box.B1)]
            - _moments2[Index(box.R1, box.G1, box.B0)]
            - _moments2[Index(box.R1, box.G0, box.B1)]
            + _moments2[Index(box.R1, box.G0, box.B0)]
            - _moments2[Index(box.R0, box.G1, box.B1)]
            + _moments2[Index(box.R0, box.G1, box.B0)]
            + _moments2[Index(box.R0, box.G0, box.B1)]
            - _moments2[Index(box.R0, box.G0, box.B0)];
        long weight = Volume(in box, _weights);
        return weight == 0 ? 0 : xx - (dr * dr + dg * dg + db * db) / weight;
    }

    /// <summary>
    /// Finds the split position along <paramref name="axis"/> that maximizes the sum over both halves of
    /// |mean|^2 * weight, which is equivalent to minimizing the summed variance.
    /// </summary>
    private double Maximize(in Box box, Axis axis, int first, int last, out int cut, long wholeR, long wholeG, long wholeB, long wholeW)
    {
        long baseR = Bottom(in box, axis, _momentsR);
        long baseG = Bottom(in box, axis, _momentsG);
        long baseB = Bottom(in box, axis, _momentsB);
        long baseW = Bottom(in box, axis, _weights);

        double max = 0;
        cut = -1;
        for (int i = first; i < last; i++)
        {
            long halfR = baseR + Top(in box, axis, i, _momentsR);
            long halfG = baseG + Top(in box, axis, i, _momentsG);
            long halfB = baseB + Top(in box, axis, i, _momentsB);
            long halfW = baseW + Top(in box, axis, i, _weights);
            if (halfW == 0)
            {
                continue; // never split into an empty box
            }

            double temp = ((double)halfR * halfR + (double)halfG * halfG + (double)halfB * halfB) / halfW;

            halfR = wholeR - halfR;
            halfG = wholeG - halfG;
            halfB = wholeB - halfB;
            halfW = wholeW - halfW;
            if (halfW == 0)
            {
                continue;
            }

            temp += ((double)halfR * halfR + (double)halfG * halfG + (double)halfB * halfB) / halfW;
            if (temp > max)
            {
                max = temp;
                cut = i;
            }
        }

        return max;
    }

    private bool Cut(ref Box set1, ref Box set2)
    {
        long wholeR = Volume(in set1, _momentsR);
        long wholeG = Volume(in set1, _momentsG);
        long wholeB = Volume(in set1, _momentsB);
        long wholeW = Volume(in set1, _weights);

        double maxR = Maximize(in set1, Axis.Red, set1.R0 + 1, set1.R1, out int cutR, wholeR, wholeG, wholeB, wholeW);
        double maxG = Maximize(in set1, Axis.Green, set1.G0 + 1, set1.G1, out int cutG, wholeR, wholeG, wholeB, wholeW);
        double maxB = Maximize(in set1, Axis.Blue, set1.B0 + 1, set1.B1, out int cutB, wholeR, wholeG, wholeB, wholeW);

        Axis axis;
        if (maxR >= maxG && maxR >= maxB)
        {
            axis = Axis.Red;
            if (cutR < 0)
            {
                return false; // can't split the box
            }
        }
        else if (maxG >= maxR && maxG >= maxB)
        {
            axis = Axis.Green;
        }
        else
        {
            axis = Axis.Blue;
        }

        set2.R1 = set1.R1;
        set2.G1 = set1.G1;
        set2.B1 = set1.B1;

        switch (axis)
        {
            case Axis.Red:
                set2.R0 = set1.R1 = cutR;
                set2.G0 = set1.G0;
                set2.B0 = set1.B0;
                break;
            case Axis.Green:
                set2.G0 = set1.G1 = cutG;
                set2.R0 = set1.R0;
                set2.B0 = set1.B0;
                break;
            default:
                set2.B0 = set1.B1 = cutB;
                set2.R0 = set1.R0;
                set2.G0 = set1.G0;
                break;
        }

        set1.Volume = (set1.R1 - set1.R0) * (set1.G1 - set1.G0) * (set1.B1 - set1.B0);
        set2.Volume = (set2.R1 - set2.R0) * (set2.G1 - set2.G0) * (set2.B1 - set2.B0);
        return true;
    }
}
