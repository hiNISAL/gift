using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gift.Core;
using Gift.Interop;
using Gift.Services;

namespace Gift.Windows;

/// <summary>
/// Red border drawn just outside the recorded region. It is click-through, never takes focus and is
/// excluded from screen capture, so it can't end up in the GIF.
/// </summary>
internal sealed class RecordingFrameWindow : Window
{
    private const int ThicknessPx = 2;

    public RecordingFrameWindow(PixelRect region)
    {
        Title = LanguageManager.Get("RecordingArea");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;

        var border = new Border
        {
            BorderBrush = (Brush)Application.Current.FindResource("Brush.Recording"),
            SnapsToDevicePixels = true,
        };
        Content = border;

        SourceInitialized += (_, _) =>
        {
            WindowHelper.PinDpi(this);
            WindowHelper.AddExtendedStyles(this, Interop.Win32.WS_EX_TRANSPARENT | Interop.Win32.WS_EX_TOOLWINDOW | Interop.Win32.WS_EX_NOACTIVATE);
            WindowHelper.ExcludeFromCapture(this);
            WindowHelper.DisableAnimations(this);
            border.BorderThickness = new Thickness(ThicknessPx / WindowHelper.GetRenderScale(this));
            WindowHelper.SetPhysicalBounds(this, region.Inflate(ThicknessPx));
        };
        Loaded += (_, _) => WindowHelper.SetPhysicalBounds(this, region.Inflate(ThicknessPx));
    }
}
