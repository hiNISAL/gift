using Gift.Core.Capture;
using Gift.Core.Recording;

namespace Gift.Core.Tests;

/// <summary>Integration tests that read (but never change) the real desktop.</summary>
[Trait("Category", "Integration")]
public class ScreenRecordingTests
{
    [Fact]
    public void CaptureOnce_ReturnsOpaquePixels()
    {
        var frame = ScreenCapturer.CaptureOnce(new PixelRect(0, 0, 48, 32), drawCursor: true);

        Assert.Equal(48 * 32, frame.Pixels.Length);
        Assert.All(frame.Pixels, p => Assert.Equal(0xFFu, p >> 24));
    }

    [Fact]
    public async Task Recorder_ProducesADecodableGif()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gift-test-{Guid.NewGuid():N}.gif");
        try
        {
            var recorder = new GifRecorder(new PixelRect(0, 0, 120, 80), new RecordingOptions { FrameRate = 20 }, path);
            recorder.Start();
            await Task.Delay(600);
            var result = await recorder.StopAsync();

            Assert.True(recorder.FramesCaptured >= 5, $"Only {recorder.FramesCaptured} frames captured.");
            Assert.Equal((120, 80), (result.Width, result.Height));
            Assert.InRange(result.FrameCount, 1, recorder.FramesCaptured);
            Assert.InRange(result.Duration.TotalMilliseconds, 500, 900);
            Assert.Equal(new FileInfo(path).Length, result.FileSize);

            var (width, height, frames) = GifTestDecoder.Decode(await File.ReadAllBytesAsync(path));
            Assert.Equal((120, 80), (width, height));
            Assert.Equal(result.FrameCount, frames.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Recorder_Discard_DeletesTheFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gift-test-{Guid.NewGuid():N}.gif");
        var recorder = new GifRecorder(new PixelRect(0, 0, 64, 64), new RecordingOptions(), path);
        recorder.Start();
        await Task.Delay(200);
        await recorder.DiscardAsync();

        Assert.False(File.Exists(path));
    }
}
