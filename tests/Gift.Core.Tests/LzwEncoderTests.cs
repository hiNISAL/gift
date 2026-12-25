using Gift.Core.Encoding;

namespace Gift.Core.Tests;

public class LzwEncoderTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 1000)]
    [InlineData(2, 5000)]
    [InlineData(4, 12345)]
    [InlineData(8, 1)]
    [InlineData(8, 300)]
    [InlineData(8, 200_000)] // long enough to fill the code table and force clear codes
    public void RandomIndices_RoundTrip(int bits, int length)
    {
        var random = new Random(bits * 7919 + length);
        var indices = new byte[length];
        for (int i = 0; i < length; i++)
        {
            indices[i] = (byte)random.Next(1 << bits);
        }

        AssertRoundTrip(indices, bits);
    }

    [Fact]
    public void RepetitiveIndices_RoundTrip()
    {
        // Long runs exercise the KwKwK case (a code that refers to the entry being defined).
        var indices = new byte[100_000];
        for (int i = 0; i < indices.Length; i++)
        {
            indices[i] = (byte)(i / 5000 % 3);
        }

        AssertRoundTrip(indices, 2);
    }

    [Fact]
    public void SubBlocks_AreAtMost255Bytes()
    {
        var indices = new byte[50_000];
        new Random(1).NextBytes(indices);
        var buffer = new ByteBuffer();
        new LzwEncoder().Encode(indices, 8, buffer);

        var data = buffer.Span.ToArray();
        int pos = 1;
        while (data[pos] != 0)
        {
            Assert.InRange(data[pos], 1, 255);
            pos += data[pos] + 1;
        }

        Assert.Equal(data.Length - 1, pos);
    }

    private static void AssertRoundTrip(byte[] indices, int bits)
    {
        var buffer = new ByteBuffer();
        var encoder = new LzwEncoder();
        encoder.Encode(indices, bits, buffer);
        Assert.Equal(indices, Decode(buffer.Span.ToArray()));

        // The encoder is reused across frames, so a second run must produce identical output.
        var again = new ByteBuffer();
        encoder.Encode(indices, bits, again);
        Assert.Equal(buffer.Span.ToArray(), again.Span.ToArray());
    }

    /// <summary>Reference GIF LZW decoder, written straight from the GIF89a specification.</summary>
    private static byte[] Decode(byte[] data)
    {
        int pos = 0;
        int minCodeSize = data[pos++];
        var bytes = new List<byte>();
        while (true)
        {
            int length = data[pos++];
            if (length == 0)
            {
                break;
            }

            bytes.AddRange(data.AsSpan(pos, length).ToArray());
            pos += length;
        }

        Assert.Equal(data.Length, pos); // nothing after the terminator

        int clearCode = 1 << minCodeSize;
        int endCode = clearCode + 1;
        var prefix = new int[4096];
        var suffix = new byte[4096];
        var first = new byte[4096];
        for (int i = 0; i < clearCode; i++)
        {
            prefix[i] = -1;
            suffix[i] = (byte)i;
            first[i] = (byte)i;
        }

        int codeSize = minCodeSize + 1;
        int nextCode = clearCode + 2;
        int oldCode = -1;
        long bitPosition = 0;
        var output = new List<byte>();
        var stack = new Stack<byte>();

        while (true)
        {
            Assert.True(bitPosition + codeSize <= bytes.Count * 8L, "Ran out of data before the end code.");
            int code = 0;
            for (int i = 0; i < codeSize; i++, bitPosition++)
            {
                code |= ((bytes[(int)(bitPosition >> 3)] >> (int)(bitPosition & 7)) & 1) << i;
            }

            if (code == clearCode)
            {
                codeSize = minCodeSize + 1;
                nextCode = clearCode + 2;
                oldCode = -1;
                continue;
            }

            if (code == endCode)
            {
                break;
            }

            if (oldCode == -1)
            {
                Assert.True(code < clearCode);
                output.Add((byte)code);
                oldCode = code;
                continue;
            }

            Assert.True(code <= nextCode, $"Invalid code {code} (next free code is {nextCode}).");
            byte firstOfCurrent = code < nextCode ? first[code] : first[oldCode];
            if (nextCode < 4096)
            {
                prefix[nextCode] = oldCode;
                suffix[nextCode] = firstOfCurrent;
                first[nextCode] = first[oldCode];
                nextCode++;
                if (nextCode == 1 << codeSize && codeSize < 12)
                {
                    codeSize++;
                }
            }

            for (int c = code; c != -1; c = prefix[c])
            {
                stack.Push(suffix[c]);
            }

            while (stack.Count > 0)
            {
                output.Add(stack.Pop());
            }

            oldCode = code;
        }

        return output.ToArray();
    }
}
