using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace Gift.Services;

internal readonly record struct HotkeyBinding(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ModifierKeys>))] ModifierKeys Modifiers,
    [property: JsonConverter(typeof(JsonStringEnumConverter<Key>))] Key Key)
{
    public static HotkeyBinding Default => new(ModifierKeys.Control | ModifierKeys.Alt, Key.G);

    public bool IsValid()
    {
        const ModifierKeys primary = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows;
        if ((Modifiers & ~(primary | ModifierKeys.Shift)) != 0)
        {
            return false;
        }

        // Leave ordinary typing and the preview's Copy/Save commands alone.
        if (Modifiers == ModifierKeys.Control && Key is Key.C or Key.S)
        {
            return false;
        }

        return Key is >= Key.F1 and <= Key.F12 ||
            ((Modifiers & primary) != 0 && Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9);
    }

    public IReadOnlyList<string> KeyNames()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString());
        return parts;
    }

    public override string ToString() => string.Join(" + ", KeyNames());
}
