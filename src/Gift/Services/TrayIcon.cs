using System;
using System.Windows;
using Gift.Interop;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace Gift.Services;

internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _recordItem;
    private readonly Forms.ToolStripMenuItem _openItem;
    private readonly Forms.ToolStripMenuItem _exitItem;
    private string? _hotkeyText;
    private bool _backgroundTipShown;

    public TrayIcon(string? hotkeyText)
    {
        _menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            Padding = new Forms.Padding(4),
            Font = new Drawing.Font("Segoe UI", 9.5f),
        };
        _recordItem = AddItem(() => RecordRequested?.Invoke(this, EventArgs.Empty));
        _recordItem.Font = new Drawing.Font(_menu.Font, Drawing.FontStyle.Bold);
        _openItem = AddItem(() => OpenRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _exitItem = AddItem(() => ExitRequested?.Invoke(this, EventArgs.Empty));

        // Windows 11 style rounded corners for the popup menu.
        _menu.Opened += (_, _) =>
        {
            int preference = Win32.DWMWCP_ROUNDSMALL;
            Win32.DwmSetWindowAttribute(_menu.Handle, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
        };

        ApplyTheme();
        ThemeManager.ThemeChanged += OnThemeChanged;

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            ContextMenuStrip = _menu,
        };
        SetHotkey(hotkeyText);
        LanguageManager.LanguageChanged += OnLanguageChanged;
        _icon.Visible = true;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public event EventHandler? RecordRequested;

    public event EventHandler? OpenRequested;

    public event EventHandler? ExitRequested;

    /// <summary>Tells the user (once per run) that closing the window didn't quit the app.</summary>
    public void ShowRunningInBackgroundTip()
    {
        if (_backgroundTipShown)
        {
            return;
        }

        _backgroundTipShown = true;
        string help = _hotkeyText is null ? LanguageManager.Get("TrayNoShortcut") : LanguageManager.Format("TrayHelp", _hotkeyText);
        _icon.ShowBalloonTip(3000, LanguageManager.Get("TrayRunning"), help, Forms.ToolTipIcon.None);
    }

    public void SetHotkey(string? hotkeyText)
    {
        _hotkeyText = hotkeyText;
        _recordItem.ShortcutKeyDisplayString = hotkeyText;
        RefreshLabels();
    }

    public void SetBusy(bool busy)
    {
        _recordItem.Enabled = _openItem.Enabled = _exitItem.Enabled = !busy;
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLabels();

    private void RefreshLabels()
    {
        _recordItem.Text = LanguageManager.Get("ChooseArea");
        _openItem.Text = LanguageManager.Get("OpenGift");
        _exitItem.Text = LanguageManager.Get("Exit");
        _icon.Text = _hotkeyText is null ? "Gift" : LanguageManager.Format("TrayTitle", _hotkeyText);
    }

    public void Dispose()
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }

    private Forms.ToolStripMenuItem AddItem(Action onClick)
    {
        var item = new Forms.ToolStripMenuItem { Padding = new Forms.Padding(8, 5, 8, 5) };
        item.Click += (_, _) => onClick();
        _menu.Items.Add(item);
        return item;
    }

    private void OnThemeChanged(object? sender, EventArgs e) => ApplyTheme();

    private void ApplyTheme() => _menu.Renderer = new MenuRenderer(ThemeManager.IsDark);

    private static Drawing.Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Gift;component/Assets/gift.ico"))
            ?? throw new InvalidOperationException("Icon resource missing.");
        using var stream = resource.Stream;
        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    /// <summary>Flat light/dark menu matching the app theme (WinForms menus don't follow dark mode).</summary>
    private sealed class MenuRenderer : Forms.ToolStripRenderer
    {
        private readonly Drawing.Color _background;
        private readonly Drawing.Color _border;
        private readonly Drawing.Color _highlight;
        private readonly Drawing.Color _text;
        private readonly Drawing.Color _secondaryText;
        private readonly Drawing.Color _separator;

        public MenuRenderer(bool dark)
        {
            _background = dark ? Drawing.Color.FromArgb(0x2C, 0x2C, 0x2C) : Drawing.Color.FromArgb(0xF9, 0xF9, 0xF9);
            _border = dark ? Drawing.Color.FromArgb(0x45, 0x45, 0x45) : Drawing.Color.FromArgb(0xD9, 0xD9, 0xD9);
            _highlight = dark ? Drawing.Color.FromArgb(0x3D, 0x3D, 0x3D) : Drawing.Color.FromArgb(0xEA, 0xEA, 0xEA);
            _text = dark ? Drawing.Color.White : Drawing.Color.FromArgb(0x1B, 0x1B, 0x1B);
            _secondaryText = dark ? Drawing.Color.FromArgb(0xA8, 0xA8, 0xA8) : Drawing.Color.FromArgb(0x6E, 0x6E, 0x6E);
            _separator = dark ? Drawing.Color.FromArgb(0x42, 0x42, 0x42) : Drawing.Color.FromArgb(0xE0, 0xE0, 0xE0);
        }

        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) => e.Graphics.Clear(_background);

        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(_border);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
            {
                return;
            }

            var bounds = new Drawing.Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            using var path = RoundedRectangle(bounds, 4);
            using var brush = new Drawing.SolidBrush(_highlight);
            e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            bool isShortcut = e.Item is Forms.ToolStripMenuItem { ShortcutKeyDisplayString: { } shortcut } && e.Text == shortcut;
            e.TextColor = isShortcut || !e.Item.Enabled ? _secondaryText : _text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Drawing.Pen(_separator);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        private static Drawing2D.GraphicsPath RoundedRectangle(Drawing.Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new Drawing2D.GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
