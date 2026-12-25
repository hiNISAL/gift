using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows.Input;
using Gift.Services;

namespace Gift.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData(ModifierKeys.None, Key.G, false)]
    [InlineData(ModifierKeys.Shift, Key.G, false)]
    [InlineData(ModifierKeys.Control, Key.C, false)]
    [InlineData(ModifierKeys.Control, Key.S, false)]
    [InlineData(ModifierKeys.None, Key.F9, true)]
    [InlineData(ModifierKeys.Alt, Key.Escape, false)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.D2, true)]
    [InlineData(ModifierKeys.Windows | ModifierKeys.Shift, Key.R, true)]
    [InlineData(ModifierKeys.Alt, Key.R, true)]
    public void ValidatesShortcut(ModifierKeys modifiers, Key key, bool valid) =>
        Assert.Equal(valid, new HotkeyBinding(modifiers, key).IsValid());

    [Fact]
    public void OlderSettingsLoadTheDefaultAndCustomSettingsRoundTrip()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"FrameRate":30}""")!;
        Assert.Equal(HotkeyBinding.Default, settings.Shortcut);
        Assert.Equal("Ctrl + Alt + G", settings.Shortcut.ToString());
        settings.Shortcut = new HotkeyBinding(ModifierKeys.Control | ModifierKeys.Shift, Key.D2);
        var reloaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal(settings.Shortcut, reloaded.Shortcut);
        Assert.Equal("Ctrl + Shift + 2", reloaded.Shortcut.ToString());
        Assert.Equal(30, reloaded.FrameRate);
    }

    [Fact, Trait("Category", "Integration")]
    public void ConflictAndFailedSaveKeepOldHotkeyRegistered()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var manager = new HotkeyManager();
                using var other = new HotkeyManager();
                const ModifierKeys modifiers = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
                var original = new HotkeyBinding(modifiers, Key.J);
                var occupied = new HotkeyBinding(modifiers, Key.K);
                var replacement = new HotkeyBinding(modifiers, Key.D7);
                Assert.True(manager.Register(original));
                Assert.True(manager.Register(original));
                Assert.True(other.Register(occupied));
                Assert.False(manager.Register(occupied, () => Assert.Fail("Conflict should prevent saving")));
                Assert.Equal(original, manager.Current);
                Assert.Throws<IOException>(() => manager.Register(replacement, () => throw new IOException()));
                Assert.False(other.Register(original));
                Assert.True(manager.Register(replacement));
                Assert.True(other.Register(original));
                Assert.Equal(replacement, manager.Current);
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        failure?.Throw();
    }
}
