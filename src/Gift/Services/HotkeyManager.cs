using System;
using System.Windows.Input;
using System.Windows.Interop;
using static Gift.Interop.Win32;

namespace Gift.Services;

/// <summary>Registers a system-wide hotkey and raises <see cref="Pressed"/> on the UI thread.</summary>
internal sealed class HotkeyManager : IDisposable
{
    private int _hotkeyId = 0x4749;
    private readonly HwndSource _sink;
    public HotkeyBinding? Current { get; private set; }

    public HotkeyManager()
    {
        // A message-only window receives WM_HOTKEY.
        _sink = new HwndSource(new HwndSourceParameters("Gift hotkey sink") { ParentWindow = HWND_MESSAGE, WindowStyle = 0 });
        _sink.AddHook(WndProc);
    }

    public event EventHandler? Pressed;

    public bool Register(HotkeyBinding binding, Action? persist = null)
    {
        if (!binding.IsValid())
        {
            return false;
        }

        if (Current == binding)
        {
            return true;
        }

        // Use a separate ID so a conflict or failed settings write leaves the old binding live.
        int nextId = _hotkeyId == 0xBFFF ? 0x4749 : _hotkeyId + 1;
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(binding.Key);
        if (!RegisterHotKey(_sink.Handle, nextId, (uint)binding.Modifiers | MOD_NOREPEAT, virtualKey))
        {
            return false;
        }

        try
        {
            persist?.Invoke();
        }
        catch
        {
            UnregisterHotKey(_sink.Handle, nextId);
            throw;
        }

        Unregister();
        _hotkeyId = nextId;
        Current = binding;
        return true;
    }

    public void Dispose()
    {
        Unregister();
        _sink.Dispose();
    }

    private void Unregister()
    {
        if (Current.HasValue)
        {
            UnregisterHotKey(_sink.Handle, _hotkeyId);
            Current = null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == _hotkeyId && Current.HasValue)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }
}
