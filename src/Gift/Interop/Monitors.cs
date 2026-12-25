using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Gift.Core;
using static Gift.Interop.Win32;

namespace Gift.Interop;

/// <param name="Bounds">Monitor area in physical pixels.</param>
/// <param name="WorkArea">Area excluding the taskbar, in physical pixels.</param>
/// <param name="Scale">Effective DPI / 96.</param>
internal sealed record MonitorInfo(PixelRect Bounds, PixelRect WorkArea, double Scale);

internal static class Monitors
{
    /// <summary>Bounding box of all monitors, in physical pixels.</summary>
    public static PixelRect VirtualScreen => new(
        GetSystemMetrics(SM_XVIRTUALSCREEN),
        GetSystemMetrics(SM_YVIRTUALSCREEN),
        GetSystemMetrics(SM_CXVIRTUALSCREEN),
        GetSystemMetrics(SM_CYVIRTUALSCREEN));

    public static (int X, int Y) CursorPosition
    {
        get
        {
            GetCursorPos(out var point);
            return (point.X, point.Y);
        }
    }

    public static IReadOnlyList<MonitorInfo> GetAll()
    {
        var monitors = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
        {
            monitors.Add(FromHandle(handle));
            return true;
        }, IntPtr.Zero);
        return monitors;
    }

    public static MonitorInfo FromPoint(int x, int y) =>
        FromHandle(MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST));

    public static MonitorInfo FromRect(PixelRect rect)
    {
        var r = RECT.From(rect);
        return FromHandle(MonitorFromRect(ref r, MONITOR_DEFAULTTONEAREST));
    }

    public static MonitorInfo FromWindow(IntPtr hwnd) => FromHandle(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST));

    private static MonitorInfo FromHandle(IntPtr handle)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(handle, ref info);
        double scale = GetDpiForMonitor(handle, MDT_EFFECTIVE_DPI, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
        return new MonitorInfo(info.rcMonitor.ToPixelRect(), info.rcWork.ToPixelRect(), scale);
    }
}
