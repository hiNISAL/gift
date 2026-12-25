using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Gift.Core;
using static Gift.Interop.Win32;

namespace Gift.Interop;

internal static class WindowFinder
{
    /// <summary>
    /// Visible top-level windows of other processes, top of the Z-order first, as their visible bounds
    /// (without the invisible resize borders) in physical pixels. Used to snap the selection to a window.
    /// </summary>
    public static List<PixelRect> GetVisibleWindows()
    {
        var result = new List<PixelRect>();
        uint ownProcess = (uint)Environment.ProcessId;
        var className = new StringBuilder(64);

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
            {
                return true;
            }

            GetWindowThreadProcessId(hwnd, out uint process);
            if (process == ownProcess || IsCloaked(hwnd))
            {
                return true;
            }

            // Click-through overlays (game overlays, glow/shadow windows) aren't things you'd want to select.
            long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if ((exStyle & WS_EX_TRANSPARENT) != 0)
            {
                return true;
            }

            className.Clear();
            GetClassName(hwnd, className, className.Capacity);
            string name = className.ToString();
            if (name is "Progman" or "WorkerW")
            {
                return true; // the desktop: fall back to the monitor instead
            }

            var bounds = GetVisibleBounds(hwnd);
            if (bounds.Width >= 16 && bounds.Height >= 16)
            {
                result.Add(bounds);
            }

            return true;
        }, IntPtr.Zero);

        return result;
    }

    private static bool IsCloaked(IntPtr hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    private static PixelRect GetVisibleBounds(IntPtr hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) == 0)
        {
            return frame.ToPixelRect();
        }

        GetWindowRect(hwnd, out var rect);
        return rect.ToPixelRect();
    }
}
