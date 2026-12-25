using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gift.Core;
using Gift.Core.Capture;

namespace Gift.Services;

internal static class ScreenSnapshot
{
    /// <summary>Captures <paramref name="area"/> (physical pixels) as a frozen bitmap, one bitmap pixel per screen pixel.</summary>
    public static BitmapSource Capture(PixelRect area)
    {
        var frame = ScreenCapturer.CaptureOnce(area);
        var bitmap = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null, frame.Pixels, area.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
