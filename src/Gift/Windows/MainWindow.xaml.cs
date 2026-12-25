using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
    private readonly Func<HotkeyBinding, string?> _changeShortcut;
    private bool _shortcutRegistered;
    private bool _exiting;

    internal bool IsEditingShortcut => ShortcutActions.Visibility == Visibility.Visible;

    internal MainWindow(HotkeyBinding shortcut, bool hotkeyRegistered, ThemePreference theme,
        Func<HotkeyBinding, string?> changeShortcut,
        Action startRecording, Action<ThemePreference> themeSelected, Action<string> languageSelected)
    {
        InitializeComponent();
        _startRecording = startRecording;
        _themeSelected = themeSelected;
        _languageSelected = languageSelected;
        _themePreference = Enum.IsDefined(theme) ? theme : ThemePreference.System;

        _changeShortcut = changeShortcut;
        _shortcutRegistered = hotkeyRegistered;
        ShowShortcut(shortcut);
        CancelShortcutEdit();
        Deactivated += (_, _) => CancelShortcutEdit();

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

    private void ShowShortcut(HotkeyBinding binding)
    {
        AutomationProperties.SetHelpText(EditShortcut, binding.ToString());
        HotkeyKeys.Children.Clear();
        var hotkeyKeys = binding.KeyNames();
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
    }

    private void OnEditShortcut(object sender, RoutedEventArgs e)
    {
        SetShortcutEditing(editing: true);
        ShowShortcutNote("ShortcutInput");
        CancelShortcut.Focus();
    }

    private void SetShortcutEditing(bool editing)
    {
        EditShortcut.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        ShortcutActions.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        ShortcutLabel.SetResourceReference(TextBlock.TextProperty, editing ? "Loc.ShortcutPress" : "Loc.Shortcut");
        RecordButton.IsEnabled = !editing;
    }

    private void ShowShortcutNote(string key)
    {
        if (key == "ShortcutInput")
        {
            HotkeyNote.Text = LanguageManager.Format(key, "Ctrl / Alt / Win");
        }
        else
        {
            HotkeyNote.SetResourceReference(TextBlock.TextProperty, "Loc." + key);
        }

        HotkeyNote.SetResourceReference(TextBlock.ForegroundProperty,
            key is "ShortcutHint" or "ShortcutInput" ? "Brush.TextTertiary" : "Brush.Critical");
    }

    internal void CancelShortcutEdit()
    {
        SetShortcutEditing(editing: false);
        ShowShortcutNote(_shortcutRegistered ? "ShortcutHint" : "ShortcutBusy");
    }

    private void OnResetShortcut(object sender, RoutedEventArgs e) => ApplyShortcut(HotkeyBinding.Default);

    private void OnCancelShortcut(object sender, RoutedEventArgs e) => CancelShortcutEdit();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!IsEditingShortcut)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            CancelShortcutEdit();
            return;
        }

        if (e.IsRepeat || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        ApplyShortcut(new HotkeyBinding(Keyboard.Modifiers, key));
    }

    private void ApplyShortcut(HotkeyBinding binding)
    {
        string? error = binding.IsValid() ? _changeShortcut(binding) : "ShortcutInvalid";
        if (error != null)
        {
            ShowShortcutNote(error);
            return;
        }

        _shortcutRegistered = true;
        ShowShortcut(binding);
        CancelShortcutEdit();
    }

    private void OnRecordClick(object sender, RoutedEventArgs e) => _startRecording();

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        CancelShortcutEdit();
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
