using System;
using System.IO;
using System.Text.Json;
using Gift.Core.Recording;

namespace Gift.Services;

/// <summary>User settings, stored as JSON in %APPDATA%\Gift. Recording options have no UI yet.</summary>
internal sealed record AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gift", "settings.json");

    public int FrameRate { get; set; } = 15;

    public bool CaptureCursor { get; set; } = true;

    /// <summary>Palette size per frame (2..256): the "export quality" knob.</summary>
    public int MaxColors { get; set; } = 256;

    public string? LastSaveFolder { get; set; }

    public ThemePreference Theme { get; set; } = ThemePreference.System;

    public HotkeyBinding Shortcut { get; set; } = HotkeyBinding.Default;

    public string Language { get; set; } = LanguageManager.SystemLanguage;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable settings are not worth failing over; fall back to defaults.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            SaveOrThrow();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void SaveOrThrow()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public RecordingOptions ToRecordingOptions() => new()
    {
        FrameRate = Math.Clamp(FrameRate, 1, 50),
        CaptureCursor = CaptureCursor,
        MaxColors = Math.Clamp(MaxColors, 2, 256),
    };
}
