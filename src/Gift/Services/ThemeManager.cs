using System;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.Win32;

namespace Gift.Services;

[JsonConverter(typeof(JsonStringEnumConverter<ThemePreference>))]
internal enum ThemePreference
{
    System,
    Light,
    Dark,
}

/// <summary>
/// Overlays Dark.xaml on the default light palette and follows the Windows app mode in System mode.
/// </summary>
internal static class ThemeManager
{
    private static ResourceDictionary? _darkPalette;
    private static ThemePreference _preference;
    private static bool _initialized;

    /// <summary>Raised on the UI thread after the theme dictionary has been swapped.</summary>
    public static event EventHandler? ThemeChanged;

    public static bool IsDark { get; private set; }

    public static ThemePreference Preference
    {
        get => _preference;
        set
        {
            _preference = value;
            Refresh();
        }
    }

    public static void Initialize(ThemePreference preference)
    {
        _preference = preference;
        if (!_initialized)
        {
            _initialized = true;
            // Fired (on another thread) for many settings; re-check the theme each time.
            SystemEvents.UserPreferenceChanged += (_, _) => Application.Current?.Dispatcher.InvokeAsync(Refresh);
        }

        Refresh();
    }

    private static void Refresh()
    {
        bool dark = _preference switch
        {
            ThemePreference.Light => false,
            ThemePreference.Dark => true,
            _ => SystemUsesDarkTheme(),
        };
        if (dark == IsDark)
        {
            return;
        }

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        if (dark)
        {
            _darkPalette ??= new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Gift;component/Themes/Dark.xaml"),
            };
            dictionaries.Add(_darkPalette);
        }
        else if (_darkPalette is not null)
        {
            dictionaries.Remove(_darkPalette);
        }

        IsDark = dark;
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    private static bool SystemUsesDarkTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }
}
