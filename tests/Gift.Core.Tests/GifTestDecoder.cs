using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gift.Core.Tests;

/// <summary>Decodes a GIF with WIC (via WPF) and composites every frame onto a full canvas.</summary>
internal static class GifTestDecoder
{
    public sealed record DecodedFrame(uint[] Canvas, int DelayCentiseconds, int Left, int Top, int Width, int Height);

    public static (int Width, int Height, List<DecodedFrame> Frames) Decode(byte[] gif)
    {
        var decoder = new GifBitmapDecoder(new MemoryStream(gif), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        int width = BitConverter.ToUInt16(gif, 6);
        int height = BitConverter.ToUInt16(gif, 8);
        var canvas = new uint[width * height];
        var frames = new List<DecodedFrame>();

        foreach (var frame in decoder.Frames)
        {
            var metadata = (BitmapMetadata)frame.Metadata;
            int left = Convert.ToInt32(metadata.GetQuery("/imgdesc/Left"));
            int top = Convert.ToInt32(metadata.GetQuery("/imgdesc/Top"));
            int delay = Convert.ToInt32(metadata.GetQuery("/grctlext/Delay"));
            int disposal = Convert.ToInt32(metadata.GetQuery("/grctlext/Disposal"));
            Assert.Equal(1, disposal);

            var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth;
            int h = converted.PixelHeight;
            var pixels = new uint[w * h];
            converted.CopyPixels(pixels, w * 4, 0);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    uint p = pixels[y * w + x];
                    if ((p >> 24) != 0)
                    {
                        canvas[(top + y) * width + left + x] = p | 0xFF000000;
                    }
                }
            }

            frames.Add(new DecodedFrame((uint[])canvas.Clone(), delay, left, top, w, h));
        }

        return (width, height, frames);
    }
}
