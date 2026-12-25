using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Gift.Core;
using static Gift.Interop.Win32;

namespace Gift.Interop;

/// <summary>Win32 plumbing for WPF windows that have to line up with physical screen pixels.</summary>
internal static class WindowHelper
{
    public static IntPtr GetHandle(Window window) => new WindowInteropHelper(window).EnsureHandle();

    /// <summary>
    /// Stops WPF from rescaling and resizing the window when it lands on a monitor with a different DPI.
    /// The window keeps rendering at the DPI it was created with, and its size is managed in physical pixels
    /// (see <see cref="SetPhysicalBounds"/>). Used for overlays that must match exact screen coordinates.
    /// </summary>
    public static void PinDpi(Window window) => HwndSource.FromHwnd(GetHandle(window))!.AddHook(SuppressDpiChanged);

    /// <summary>Device pixels per DIP that WPF is rendering the window with.</summary>
    public static double GetRenderScale(Window window) =>
        HwndSource.FromHwnd(GetHandle(window))?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

    public static void SetPhysicalBounds(Window window, PixelRect bounds, bool topmost = true) =>
        SetWindowPos(GetHandle(window), topmost ? HWND_TOPMOST : IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            SWP_NOACTIVATE | (topmost ? 0 : SWP_NOZORDER));

    public static void MovePhysical(Window window, int x, int y) =>
        SetWindowPos(GetHandle(window), IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);

    public static PixelRect GetPhysicalBounds(Window window)
    {
        GetWindowRect(GetHandle(window), out var rect);
        return rect.ToPixelRect();
    }

    /// <summary>Hides the window from screenshots and recordings (Windows 10 2004+), including our own.</summary>
    public static void ExcludeFromCapture(Window window) => SetWindowDisplayAffinity(GetHandle(window), WDA_EXCLUDEFROMCAPTURE);

    /// <summary>Makes showing/hiding instant, so a hidden window can't linger in a screenshot while fading out.</summary>
    public static void DisableAnimations(Window window)
    {
        int disabled = 1;
        DwmSetWindowAttribute(GetHandle(window), DWMWA_TRANSITIONS_FORCEDISABLED, ref disabled, sizeof(int));
    }

    public static void AddExtendedStyles(Window window, long styles)
    {
        IntPtr hwnd = GetHandle(window);
        long current = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(current | styles));
    }

    /// <summary>Blocks until DWM has presented new frames, so windows hidden just before are really off screen.</summary>
    public static void WaitForComposition()
    {
        DwmFlush();
        DwmFlush();
    }

    /// <summary>
    /// Opens a normal (DPI-scaled) window centered on the monitor that contains <paramref name="target"/>
    /// instead of the primary monitor. Call before <see cref="Window.Show"/>.
    /// </summary>
    public static void CenterOnMonitorOf(Window window, PixelRect target)
    {
        var monitor = Monitors.FromRect(target);
        window.WindowStartupLocation = WindowStartupLocation.Manual;

        // Put the window on the target monitor before its first layout, so WPF sizes it for that monitor's
        // DPI, and keep it cloaked (invisible) until its final size is known and it has been centered.
        window.SourceInitialized += (_, _) =>
        {
            SetCloaked(window, true);
            MovePhysical(window, monitor.WorkArea.X, monitor.WorkArea.Y);
        };
        window.Loaded += (_, _) => window.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                var size = GetPhysicalBounds(window);
                var work = monitor.WorkArea;
                MovePhysical(window, work.X + Math.Max(0, (work.Width - size.Width) / 2), work.Y + Math.Max(0, (work.Height - size.Height) / 2));
            }
            finally
            {
                SetCloaked(window, false);
            }
        }, DispatcherPriority.Background);
    }

    private static void SetCloaked(Window window, bool cloaked)
    {
        int value = cloaked ? 1 : 0;
        DwmSetWindowAttribute(GetHandle(window), DWMWA_CLOAK, ref value, sizeof(int));
    }

    private static IntPtr SuppressDpiChanged(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_DPICHANGED)
        {
            handled = true;
        }

        return IntPtr.Zero;
    }
}
