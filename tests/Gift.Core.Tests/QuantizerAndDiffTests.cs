using Gift.Core.Encoding;

namespace Gift.Core.Tests;

public class QuantizerAndDiffTests
{
    [Fact]
    public void Wu_WithFewDistinctColors_ReproducesThemExactly()
    {
        int[] colors = [0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF];
        var quantizer = new WuQuantizer();
        quantizer.Reset();
        foreach (int c in colors)
        {
            quantizer.Add(c, 100);
        }

        var palette = new int[256];
        int count = quantizer.BuildPalette(4, palette);

        Assert.Equal(colors.Order(), palette.Take(count).Order());
    }

    [Theory]
    [InlineData(16, 12)]
    [InlineData(255, 200)]
    public void Wu_WithManyColors_RespectsTheLimit(int maxColors, int atLeast)
    {
        var random = new Random(42);
        var quantizer = new WuQuantizer();
        quantizer.Reset();
        for (int i = 0; i < 5000; i++)
        {
            quantizer.Add(random.Next(0x1000000), random.Next(1, 20));
        }

        var palette = new int[256];
        int count = quantizer.BuildPalette(maxColors, palette);
        Assert.InRange(count, atLeast, maxColors);
        Assert.Equal(count, palette.Take(count).Distinct().Count());
    }

    [Fact]
    public void Wu_SingleColor_GivesOneEntry()
    {
        var quantizer = new WuQuantizer();
        quantizer.Reset();
        quantizer.Add(0x336699, 1000);
        var palette = new int[256];
        Assert.Equal(1, quantizer.BuildPalette(256, palette));
        Assert.Equal(0x336699, palette[0]);
    }

    [Fact]
    public void Diff_IdenticalFrames_ReportsNoChange()
    {
        var a = Enumerable.Range(0, 64).Select(i => (uint)i).ToArray();
        Assert.False(FrameDiff.TryGetChangedBounds(a, (uint[])a.Clone(), 8, 8, out _));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 3)]
    [InlineData(9, 6)]
    public void Diff_SinglePixel(int x, int y)
    {
        const int width = 10, height = 7;
        var a = new uint[width * height];
        var b = (uint[])a.Clone();
        b[y * width + x] = 1;

        Assert.True(FrameDiff.TryGetChangedBounds(a, b, width, height, out var bounds));
        Assert.Equal(new PixelRect(x, y, 1, 1), bounds);
    }

    [Fact]
    public void Diff_MultipleChanges_ReturnsBoundingBox()
    {
        const int width = 20, height = 10;
        var a = new uint[width * height];
        var b = (uint[])a.Clone();
        b[2 * width + 15] = 1;
        b[7 * width + 3] = 1;
        b[5 * width + 9] = 1;

        Assert.True(FrameDiff.TryGetChangedBounds(a, b, width, height, out var bounds));
        Assert.Equal(PixelRect.FromEdges(3, 2, 16, 8), bounds);
    }
}
