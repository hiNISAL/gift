using Gift.Core.Capture;
using Gift.Core.Encoding;

namespace Gift.Core.Tests;

public class GifEncoderTests
{
    private const uint Background = 0xFF20242A;
    private const uint Square = 0xFFE5484D;
    private const uint Text = 0xFFF0F0F0;

    [Fact]
    public void FewColors_AreEncodedLosslessly()
    {
        // A moving square over a static "UI": every frame differs in a small area only.
        var frames = new List<Frame>();
        for (int i = 0; i < 12; i++)
        {
            frames.Add(MakeUiFrame(97, 61, squareX: 5 + i * 6, squareY: 10 + i, TimeSpan.FromMilliseconds(i * 100)));
        }

        var gif = Encode(frames, TimeSpan.FromMilliseconds(1200), out var summary);
        var (width, height, decoded) = GifTestDecoder.Decode(gif);

        Assert.Equal((97, 61), (width, height));
        Assert.Equal(12, summary.FrameCount);
        Assert.Equal(12, decoded.Count);
        for (int i = 0; i < frames.Count; i++)
        {
            Assert.Equal(frames[i].Pixels, decoded[i].Canvas);
            Assert.Equal(10, decoded[i].DelayCentiseconds);
        }

        // Later frames only contain the changed rectangle.
        Assert.True(decoded[5].Width * decoded[5].Height < width * height / 4);
    }

    [Fact]
    public void IdenticalFrames_AreMergedIntoOneLongerFrame()
    {
        var a = MakeUiFrame(40, 30, 2, 2, TimeSpan.Zero);
        var b = MakeUiFrame(40, 30, 2, 2, TimeSpan.FromMilliseconds(70));
        var c = MakeUiFrame(40, 30, 2, 2, TimeSpan.FromMilliseconds(140));
        var d = MakeUiFrame(40, 30, 9, 9, TimeSpan.FromMilliseconds(210));

        var gif = Encode([a, b, c, d], TimeSpan.FromMilliseconds(500), out var summary);
        var (_, _, decoded) = GifTestDecoder.Decode(gif);

        Assert.Equal(2, decoded.Count);
        Assert.Equal(21, decoded[0].DelayCentiseconds);
        Assert.Equal(29, decoded[1].DelayCentiseconds);
        Assert.Equal(TimeSpan.FromMilliseconds(500), summary.Duration);
        Assert.Equal(d.Pixels, decoded[1].Canvas);
    }

    [Fact]
    public void Delays_FollowTimestampsWithoutDrift()
    {
        // 30 fps is 3.33 cs per frame; cumulative rounding should alternate 3/4 cs and add up exactly.
        var frames = new List<Frame>();
        for (int i = 0; i < 30; i++)
        {
            frames.Add(MakeUiFrame(30, 20, i % 20, 3, TimeSpan.FromSeconds(i / 30.0)));
        }

        var gif = Encode(frames, TimeSpan.FromSeconds(1), out _);
        var (_, _, decoded) = GifTestDecoder.Decode(gif);

        Assert.Equal(100, decoded.Sum(f => f.DelayCentiseconds));
        Assert.All(decoded, f => Assert.InRange(f.DelayCentiseconds, 3, 4));
    }

    [Theory]
    [InlineData(65535, 1)]
    [InlineData(65536, 2)] // A naive split would leave a 1 cs delay.
    [InlineData(65537, 2)]
    [InlineData(131070, 2)]
    [InlineData(131071, 3)]
    public void StaticImage_PreservesDurationAcrossDelayLimit(int centiseconds, int expectedFrames)
    {
        var image = MakeUiFrame(40, 30, 2, 2, TimeSpan.Zero);
        var end = TimeSpan.FromMilliseconds(centiseconds * 10);
        var gif = Encode([image], end, out var summary);
        var (_, _, decoded) = GifTestDecoder.Decode(gif);

        Assert.Equal((expectedFrames, end), summary);
        Assert.Equal(expectedFrames, decoded.Count);
        Assert.Equal(centiseconds, decoded.Sum(f => f.DelayCentiseconds));
        Assert.All(decoded, frame =>
        {
            Assert.InRange(frame.DelayCentiseconds, 2, ushort.MaxValue);
            Assert.Equal(image.Pixels, frame.Canvas);
        });
    }

    [Fact]
    public void LongPause_DoesNotShiftTheNextChange()
    {
        var first = MakeUiFrame(40, 30, 2, 2, TimeSpan.FromSeconds(1));
        var moved = MakeUiFrame(40, 30, 9, 9, TimeSpan.FromSeconds(1.1));
        var still = MakeUiFrame(40, 30, 9, 9, TimeSpan.FromSeconds(600));
        var next = MakeUiFrame(40, 30, 6, 7, TimeSpan.FromSeconds(901.1));
        var gif = Encode([first, moved, still, next], TimeSpan.FromSeconds(901.3), out var summary);
        var (_, _, decoded) = GifTestDecoder.Decode(gif);

        Assert.Equal((4, TimeSpan.FromSeconds(900.3)), summary);
        Assert.Equal(10, decoded[0].DelayCentiseconds);
        Assert.Equal(90000, decoded[1].DelayCentiseconds + decoded[2].DelayCentiseconds);
        Assert.Equal(moved.Pixels, decoded[1].Canvas);
        Assert.Equal(moved.Pixels, decoded[2].Canvas);
        Assert.Equal(20, decoded[3].DelayCentiseconds);
        Assert.Equal(next.Pixels, decoded[3].Canvas);
    }

    [Fact]
    public void UnrepresentableDuration_FailsBeforeWritingDelayFrames()
    {
        var image = MakeUiFrame(10, 10, 0, 0, TimeSpan.Zero);
        using var stream = new MemoryStream();

        Assert.Throws<OverflowException>(() => GifEncoder.Encode([image], TimeSpan.MaxValue, stream));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void ManyColors_AreQuantizedClosely()
    {
        const int width = 256, height = 128;
        var frame = new Frame(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                frame.Pixels[y * width + x] = 0xFF000000 | (uint)(x << 16) | (uint)((y * 2) << 8) | (uint)((x + y) & 0xFF);
            }
        }

        var gif = Encode([frame], TimeSpan.FromMilliseconds(100), out _);
        var (_, _, decoded) = GifTestDecoder.Decode(gif);

        double totalError = 0;
        int maxError = 0;
        for (int i = 0; i < frame.Pixels.Length; i++)
        {
            uint expected = frame.Pixels[i];
            uint actual = decoded[0].Canvas[i];
            int error = Math.Abs((int)((expected >> 16) & 0xFF) - (int)((actual >> 16) & 0xFF))
                + Math.Abs((int)((expected >> 8) & 0xFF) - (int)((actual >> 8) & 0xFF))
                + Math.Abs((int)(expected & 0xFF) - (int)(actual & 0xFF));
            totalError += error;
            maxError = Math.Max(maxError, error);
        }

        Assert.True(totalError / frame.Pixels.Length < 24, $"Mean error {totalError / frame.Pixels.Length:0.0}");
        Assert.True(maxError < 120, $"Max error {maxError}");
    }

    [Fact]
    public void ReducedColorLimit_IsRespected()
    {
        var frame = new Frame(64, 64);
        var random = new Random(7);
        for (int i = 0; i < frame.Pixels.Length; i++)
        {
            frame.Pixels[i] = 0xFF000000 | (uint)random.Next(0x1000000);
        }

        var gif = Encode([frame], TimeSpan.FromMilliseconds(100), out _, maxColors: 32);
        var (_, _, decoded) = GifTestDecoder.Decode(gif);

        Assert.InRange(decoded[0].Canvas.Distinct().Count(), 2, 32);
        int globalTableSize = 2 << (gif[10] & 0x07);
        Assert.True(globalTableSize <= 32, $"Global color table has {globalTableSize} entries.");
    }

    [Fact]
    public void FileStructure_HasHeaderLoopExtensionAndTrailer()
    {
        var gif = Encode([MakeUiFrame(10, 10, 0, 0, TimeSpan.Zero)], TimeSpan.FromMilliseconds(40), out _);

        Assert.Equal("GIF89a"u8.ToArray(), gif[..6]);
        Assert.Contains("NETSCAPE2.0", System.Text.Encoding.ASCII.GetString(gif));
        Assert.Equal(0x3B, gif[^1]);
    }

    private static byte[] Encode(IEnumerable<Frame> frames, TimeSpan end, out (int FrameCount, TimeSpan Duration) summary, int maxColors = 256)
    {
        using var stream = new MemoryStream();
        summary = GifEncoder.Encode(frames, end, stream, maxColors);
        return stream.ToArray();
    }

    private static Frame MakeUiFrame(int width, int height, int squareX, int squareY, TimeSpan timestamp)
    {
        var frame = new Frame(width, height) { Timestamp = timestamp };
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool inSquare = x >= squareX && x < squareX + 8 && y >= squareY && y < squareY + 8;
                bool isText = y % 6 == 1 && x % 3 != 0 && x > 2 && x < width - 3;
                frame.Pixels[y * width + x] = inSquare ? Square : isText ? Text : Background;
            }
        }

        return frame;
    }
}
