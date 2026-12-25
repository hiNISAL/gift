using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;
using static Gift.Interop.Win32;

namespace Gift.Services;

/// <summary>Registers a system-wide hotkey and raises <see cref="Pressed"/> on the UI thread.</summary>
internal sealed class HotkeyManager : IDisposable
{
    private const int HotkeyId = 0x4749;
    private readonly HwndSource _sink;
    private bool _registered;

    public HotkeyManager()
    {
        // A message-only window receives WM_HOTKEY.
        _sink = new HwndSource(new HwndSourceParameters("Gift hotkey sink") { ParentWindow = HWND_MESSAGE, WindowStyle = 0 });
        _sink.AddHook(WndProc);
    }

    public event EventHandler? Pressed;

    public bool Register(ModifierKeys modifiers, Key key)
    {
        Unregister();
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        // ModifierKeys uses the same bit values as MOD_ALT / MOD_CONTROL / MOD_SHIFT / MOD_WIN.
        _registered = RegisterHotKey(_sink.Handle, HotkeyId, (uint)modifiers | MOD_NOREPEAT, virtualKey);
        return _registered;
    }

    public static string Format(ModifierKeys modifiers, Key key) => string.Join(" + ", KeyNames(modifiers, key));

    /// <summary>Key names in display order, e.g. ["Ctrl", "Alt", "G"].</summary>
    public static IReadOnlyList<string> KeyNames(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(key.ToString());
        return parts;
    }

    public void Dispose()
    {
        Unregister();
        _sink.Dispose();
    }

    private void Unregister()
    {
        if (_registered)
        {
            UnregisterHotKey(_sink.Handle, HotkeyId);
            _registered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }
}
