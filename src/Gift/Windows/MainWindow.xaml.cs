using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Gift.Interop;
using Gift.Services;

namespace Gift.Windows;

public partial class MainWindow : Window
{
    private readonly Action _startRecording;
    private readonly Action<ThemePreference> _themeSelected;
    private readonly Action<string> _languageSelected;
    private ThemePreference _themePreference;
    private bool _exiting;

    internal MainWindow(IReadOnlyList<string> hotkeyKeys, bool hotkeyRegistered, ThemePreference theme,
        Action startRecording, Action<ThemePreference> themeSelected, Action<string> languageSelected)
    {
        InitializeComponent();
        _startRecording = startRecording;
        _themeSelected = themeSelected;
        _languageSelected = languageSelected;
        _themePreference = Enum.IsDefined(theme) ? theme : ThemePreference.System;

        for (int i = 0; i < hotkeyKeys.Count; i++)
        {
            if (i > 0)
            {
                var plus = new TextBlock { Text = "+", Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
                plus.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextTertiary");
                HotkeyKeys.Children.Add(plus);
            }

            HotkeyKeys.Children.Add(new Border
            {
                Style = (Style)FindResource("Keycap"),
                Child = new TextBlock { Text = hotkeyKeys[i], HorizontalAlignment = HorizontalAlignment.Center },
            });
        }

        if (!hotkeyRegistered)
        {
            HotkeyNote.SetResourceReference(TextBlock.TextProperty, "Loc.ShortcutBusy");
            HotkeyNote.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Critical");
        }

        foreach (var (tag, name) in LanguageManager.Languages)
        {
            LanguageMenu.Items.Add(new MenuItem { Header = name, Tag = tag, Language = XmlLanguage.GetLanguage(tag) });
        }

        UpdateLanguage();

        WindowEffects.ApplyTheme(this);
        // Hide instantly (no fade-out) so the window never shows up in the region selector's screenshot.
        SourceInitialized += (_, _) => WindowHelper.DisableAnimations(this);
    }

    /// <summary>Raised when the user closes the window, which only hides it to the tray.</summary>
    public event EventHandler? HiddenToTray;

    public void ShowAndActivate()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        Activate();
    }

    public void CloseForExit()
    {
        _exiting = true;
        Close();
    }

    internal void RefreshPreferences(ThemePreference theme)
    {
        _themePreference = theme;
        UpdateLanguage();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
        }

        base.OnClosing(e);
    }

    private void OnRecordClick(object sender, RoutedEventArgs e) => _startRecording();

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        LanguageMenu.PlacementTarget = LanguageButton;
        LanguageMenu.IsOpen = true;
    }

    private void OnLanguageSelected(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is MenuItem { Tag: string language })
        {
            _languageSelected(language);
            UpdateLanguage();
        }
    }

    private void UpdateLanguage()
    {
        foreach (MenuItem item in LanguageMenu.Items)
        {
            item.IsChecked = Equals(item.Tag, LanguageManager.Preference);
        }

        UpdateThemeButton();
    }

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        _themePreference = NextTheme(_themePreference);
        _themeSelected(_themePreference);
        UpdateThemeButton();
    }

    private void UpdateThemeButton()
    {
        string name = ThemeName(_themePreference);
        string next = ThemeName(NextTheme(_themePreference));
        string icon = _themePreference switch
        {
            ThemePreference.Light => "Icon.ThemeLight",
            ThemePreference.Dark => "Icon.ThemeDark",
            _ => "Icon.ThemeSystem",
        };

        ThemeIcon.Data = (Geometry)FindResource(icon);
        string label = LanguageManager.Format("Theme", name);
        string help = LanguageManager.Format("NextTheme", next);
        ThemeToggle.ToolTip = $"{label}\n{help}";
        AutomationProperties.SetName(ThemeToggle, label);
        AutomationProperties.SetHelpText(ThemeToggle, help);
    }

    private static ThemePreference NextTheme(ThemePreference theme) => theme switch
    {
        ThemePreference.System => ThemePreference.Light,
        ThemePreference.Light => ThemePreference.Dark,
        _ => ThemePreference.System,
    };

    private static string ThemeName(ThemePreference theme) => LanguageManager.Get(theme.ToString());
}
