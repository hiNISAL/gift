using System;
using System.Windows;
using System.Windows.Controls;
using Gift.Services;
using static Gift.Interop.Win32;

namespace Gift.Interop;

/// <summary>Applies an opaque theme background and matching native title bar.</summary>
internal static class WindowEffects
{
    /// <summary>
    /// Keeps the background neutral on every Windows version and follows the app theme in the title bar.
    /// Call from the constructor.
    /// </summary>
    public static void ApplyTheme(Window window)
    {
        window.SetResourceReference(Control.BackgroundProperty, "Brush.WindowBackground");
        EventHandler onThemeChanged = (_, _) => ApplyTitleBarTheme(window);
        window.SourceInitialized += (_, _) =>
        {
            ApplyTitleBarTheme(window);
            ThemeManager.ThemeChanged += onThemeChanged;
        };
        window.Closed += (_, _) => ThemeManager.ThemeChanged -= onThemeChanged;
    }

    private static void ApplyTitleBarTheme(Window window)
    {
        int dark = ThemeManager.IsDark ? 1 : 0;
        DwmSetWindowAttribute(WindowHelper.GetHandle(window), DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }
}
