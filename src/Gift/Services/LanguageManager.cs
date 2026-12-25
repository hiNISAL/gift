using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace Gift.Services;

/// <summary>UI strings use WPF resources. Keep the user's regional number and date formats.</summary>
internal static class LanguageManager
{
    public const string SystemLanguage = "System";
    public const string Fallback = "en-US";

    // Native names stay readable even when the user cannot read the current UI.
    public static IReadOnlyDictionary<string, string> Languages { get; } = new Dictionary<string, string>
    {
        ["id"] = "Bahasa Indonesia",
        ["zh-Hans"] = "简体中文",
        ["zh-Hant"] = "繁體中文",
        ["en-US"] = "English (US)",
        ["en-GB"] = "English (UK)",
        ["ja"] = "日本語",
        ["ko"] = "한국어",
        ["de"] = "Deutsch",
        ["es"] = "Español",
        ["fr"] = "Français",
        ["it"] = "Italiano",
        ["pt-BR"] = "Português (Brasil)",
        ["ru"] = "Русский",
        ["th"] = "ไทย",
        ["tr"] = "Türkçe",
        ["vi"] = "Tiếng Việt",
    };

    private static ResourceDictionary? _translation;

    public static string Preference { get; private set; } = SystemLanguage;
    public static event EventHandler? LanguageChanged;

    internal static string Resolve(string? preference, CultureInfo systemLanguage)
    {
        if (preference is not null && Languages.ContainsKey(preference))
        {
            return preference;
        }

        // Follow the culture hierarchy (e.g. zh-TW → zh-Hant, fr-CA → fr).
        for (var culture = systemLanguage; culture != CultureInfo.InvariantCulture; culture = culture.Parent)
        {
            if (Languages.ContainsKey(culture.Name))
            {
                return culture.Name;
            }
        }

        return systemLanguage.TwoLetterISOLanguageName switch
        {
            "zh" => "zh-Hans",
            "pt" => "pt-BR",
            _ => Fallback,
        };
    }

    public static void Apply(string? preference)
    {
        Preference = preference is not null && Languages.ContainsKey(preference) ? preference : SystemLanguage;
        string language = Resolve(Preference, CultureInfo.CurrentUICulture);
        var resources = Application.Current.Resources;
        var dictionaries = resources.MergedDictionaries;
        var translation = language == Fallback ? null : Load(language);
        if (_translation is not null)
        {
            dictionaries.Remove(_translation);
        }

        _translation = translation;
        if (translation is not null)
        {
            dictionaries.Add(translation);
        }

        resources["UiLanguage"] = XmlLanguage.GetLanguage(language);
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    internal static ResourceDictionary Load(string language) => new()
    {
        Source = new Uri($"pack://application:,,,/Gift;component/Languages/{language}.xaml"),
    };

    public static string Get(string key) => (string)Application.Current.FindResource("Loc." + key);

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
