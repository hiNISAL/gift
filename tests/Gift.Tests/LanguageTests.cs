using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using Gift.Services;
using Gift.Windows;

namespace Gift.Tests;

public class LanguageTests
{
    [Theory]
    [InlineData("System", "zh-CN", "zh-Hans")]
    [InlineData("System", "zh-SG", "zh-Hans")]
    [InlineData("System", "zh-TW", "zh-Hant")]
    [InlineData("System", "zh-HK", "zh-Hant")]
    [InlineData("System", "zh-MO", "zh-Hant")]
    [InlineData("System", "en-GB", "en-GB")]
    [InlineData("System", "en-US", "en-US")]
    [InlineData("System", "ja-JP", "ja")]
    [InlineData("System", "ko-KR", "ko")]
    [InlineData("System", "id-ID", "id")]
    [InlineData("System", "fr-CA", "fr")]
    [InlineData("System", "pt-PT", "pt-BR")]
    [InlineData("System", "sv-SE", "en-US")]
    [InlineData("en-GB", "zh-CN", "en-GB")]
    [InlineData("zh-Hant", "en-US", "zh-Hant")]
    [InlineData("missing", "ko-KR", "ko")]
    [InlineData(null, "fr-FR", "fr")]
    public void Resolve_UsesExplicitChoiceThenWindowsThenEnglish(string? preference, string culture, string expected) =>
        Assert.Equal(expected, LanguageManager.Resolve(preference, CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void OlderSettings_DefaultToSystemAndRoundTripTheNewPreference()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"FrameRate":30,"Theme":"Dark"}""")!;
        Assert.Equal("System", settings.Language);
        settings.Language = "id";
        var reloaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal("id", reloaded.Language);
        Assert.Equal(30, reloaded.FrameRate);
        Assert.Equal(ThemePreference.Dark, reloaded.Theme);
    }

    [Fact]
    public void AllLanguages_LoadAndSwitchOnTheSameWindow()
    {
        // Load the compiled dictionaries and the actual WPF menu without starting the tray or capturing the desktop.
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                LanguageManager.Apply(LanguageManager.Fallback);
                var original = LanguageManager.Load(LanguageManager.Fallback);
                var keys = original.Keys.Cast<string>().Order().ToArray();
                string? shortcutError = null;
                var window = new MainWindow(HotkeyBinding.Default, true, ThemePreference.System, _ => shortcutError,
                    () => { }, _ => { }, LanguageManager.Apply);
                var items = window.LanguageMenu.Items.Cast<MenuItem>().ToArray();
                Assert.Equal(LanguageManager.Languages.Count + 1, items.Length);

                foreach (var tag in LanguageManager.Languages.Keys.Reverse())
                {
                    ThemeManager.Preference = ThemeManager.IsDark ? ThemePreference.Light : ThemePreference.Dark;
                    var translated = LanguageManager.Load(tag);
                    Assert.Equal(keys, translated.Keys.Cast<string>().Order().ToArray());
                    foreach (string key in keys)
                    {
                        var text = Assert.IsType<string>(translated[key]);
                        Assert.False(string.IsNullOrWhiteSpace(text), $"{tag} {key}");
                        Assert.Equal(CompositeFormat.Parse((string)original[key]).MinimumArgumentCount,
                            CompositeFormat.Parse(text).MinimumArgumentCount);
                    }

                    var item = items.Single(i => Equals(i.Tag, tag));
                    item.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent, item));
                    Assert.Same(item, Assert.Single(items, i => i.IsChecked));
                    Assert.Equal(tag, LanguageManager.Preference);
                    Assert.Equal(translated["Loc.ShortcutHint"], window.HotkeyNote.Text);
                    Assert.Equal(translated["Loc.Language"], window.LanguageButton.ToolTip);
                    Assert.Contains(LanguageManager.Get("System"), window.ThemeToggle.ToolTip!.ToString());
                    Assert.Equal(translated["Loc.Stop"], LanguageManager.Get("Stop"));
                    Assert.Same(app.FindResource("Brush.WindowBackground"), window.Background);
                    Assert.DoesNotContain('|', LanguageManager.Get("GifFilter"));
                }

                void Click(Button button) => button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent, button));

                Click(window.EditShortcut);
                Assert.True(window.IsEditingShortcut);
                Assert.False(window.RecordButton.IsEnabled);
                Assert.Contains("Ctrl / Alt / Win", window.HotkeyNote.Text);
                shortcutError = "ShortcutConflict";
                Click(window.ResetShortcut);
                Assert.True(window.IsEditingShortcut);
                Assert.Equal(LanguageManager.Get("ShortcutConflict"), window.HotkeyNote.Text);
                Click(window.CancelShortcut);
                Assert.False(window.IsEditingShortcut);
                Assert.True(window.RecordButton.IsEnabled);
                Assert.Equal(LanguageManager.Get("ShortcutHint"), window.HotkeyNote.Text);
                shortcutError = null;
                Click(window.EditShortcut);
                Click(window.ResetShortcut);
                Assert.False(window.IsEditingShortcut);
                Assert.Equal(5, window.HotkeyKeys.Children.Count);
                window.CloseForExit();
                app.Shutdown();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The WPF test timed out.");
        failure?.Throw();
    }
}
