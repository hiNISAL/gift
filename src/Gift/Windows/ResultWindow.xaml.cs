using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Gift.Controls;
using Gift.Core;
using Gift.Core.Recording;
using Gift.Interop;
using Gift.Services;
using Microsoft.Win32;

namespace Gift.Windows;

/// <summary>Shows the finished GIF with copy / save / record-again actions.</summary>
public partial class ResultWindow : Window
{
    private readonly RecordingResult _result;
    private readonly AppSettings _settings;
    private readonly Action _recordAgain;
    private readonly GifPlayer? _player;
    private readonly DispatcherTimer _toastTimer;
    private string? _revealPath;

    internal ResultWindow(RecordingResult result, PixelRect region, AppSettings settings, Action recordAgain)
    {
        InitializeComponent();
        _result = result;
        _settings = settings;
        _recordAgain = recordAgain;
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _toastTimer.Tick += (_, _) => HideToast();

        UpdateMetadata();
        LanguageManager.LanguageChanged += OnLanguageChanged;

        try
        {
            _player = new GifPlayer(result.FilePath);
            Preview.Source = _player.Source;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or COMException)
        {
            ShowToast(LanguageManager.Format("PreviewError", ex.Message), success: false);
        }

        WindowEffects.ApplyTheme(this);
        SourceInitialized += (_, _) =>
        {
            WindowHelper.DisableAnimations(this);
            UpdatePreviewSize();
        };
        DpiChanged += (_, _) => UpdatePreviewSize();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _player?.Play();
            }
            else
            {
                _player?.Pause();
            }
        };
        Closed += (_, _) =>
        {
            _player?.Dispose();
            LanguageManager.LanguageChanged -= OnLanguageChanged;
            _toastTimer.Stop();
        };
        WindowHelper.CenterOnMonitorOf(this, region);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C)
        {
            Copy();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
        {
            Save();
        }
        else if (e.Key == Key.Escape)
        {
            Close();
        }
        else
        {
            base.OnKeyDown(e);
            return;
        }

        e.Handled = true;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e) => Copy();

    private void OnSaveClick(object sender, RoutedEventArgs e) => Save();

    private void OnRecordAgainClick(object sender, RoutedEventArgs e)
    {
        // The new session waits for this window to close before it takes its screenshot.
        _recordAgain();
        Close();
    }

    private void OnRevealClick(object sender, RoutedEventArgs e)
    {
        if (_revealPath is not null && File.Exists(_revealPath))
        {
            Process.Start("explorer.exe", $"/select,\"{_revealPath}\"");
        }
    }

    private void Copy()
    {
        try
        {
            ClipboardHelper.CopyFile(_result.FilePath);
            ShowToast(LanguageManager.Get("Copied"), success: true);
        }
        catch (ExternalException ex)
        {
            ShowToast(LanguageManager.Format("CopyError", ex.Message), success: false);
        }
    }

    private void Save()
    {
        var dialog = new SaveFileDialog
        {
            Title = LanguageManager.Get("SaveTitle"),
            Filter = LanguageManager.Get("GifFilter") + "|*.gif",
            DefaultExt = ".gif",
            AddExtension = true,
            FileName = Path.GetFileName(_result.FilePath),
            InitialDirectory = Directory.Exists(_settings.LastSaveFolder)
                ? _settings.LastSaveFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            File.Copy(_result.FilePath, dialog.FileName, overwrite: true);
            _settings.LastSaveFolder = Path.GetDirectoryName(dialog.FileName);
            _settings.Save();
            ShowToast(LanguageManager.Format("Saved", Path.GetFileName(dialog.FileName)), success: true, revealPath: dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast(LanguageManager.Format("SaveError", ex.Message), success: false);
        }
    }

    private void ShowToast(string message, bool success, string? revealPath = null)
    {
        ToastIcon.Text = success ? "" : ""; // CheckMark / Error
        ToastIcon.SetResourceReference(TextBlock.ForegroundProperty, success ? "Brush.Success" : "Brush.Critical");
        ToastText.Text = message;
        _revealPath = revealPath;
        ToastLinkHost.Visibility = revealPath is null ? Visibility.Collapsed : Visibility.Visible;

        Toast.Visibility = Visibility.Visible;
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(success && revealPath is null ? 2.5 : 6);
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300));
        fade.Completed += (_, _) =>
        {
            if (Toast.Opacity == 0)
            {
                Toast.Visibility = Visibility.Collapsed;
            }
        };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        UpdateMetadata();
        HideToast();
    }

    private void UpdateMetadata()
    {
        Meta.Children.Clear();
        AddChip($"{_result.Width} × {_result.Height}");
        AddChip(LanguageManager.Format("Duration", _result.Duration.TotalSeconds));
        AddChip(LanguageManager.Format(_result.FrameCount == 1 ? "Frame" : "Frames", _result.FrameCount));
        AddChip(FormatSize(_result.FileSize));
    }

    private void AddChip(string text) =>
        Meta.Children.Add(new Border { Style = (Style)FindResource("Chip"), Child = new TextBlock { Text = text } });

    /// <summary>Shows the GIF at its real pixel size when it fits on screen, scaled down otherwise.</summary>
    private void UpdatePreviewSize()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var monitor = Monitors.FromWindow(WindowHelper.GetHandle(this));
        double maxWidth = Math.Min(1000, monitor.WorkArea.Width / monitor.Scale * 0.75);
        double maxHeight = Math.Min(680, monitor.WorkArea.Height / monitor.Scale * 0.65);
        double width = _result.Width / scale;
        double height = _result.Height / scale;
        double fit = Math.Min(1, Math.Min(maxWidth / width, maxHeight / height));

        Preview.Width = width * fit;
        Preview.Height = height * fit;
        Preview.Clip = new RectangleGeometry(new Rect(0, 0, Preview.Width, Preview.Height), 7, 7);
        RenderOptions.SetBitmapScalingMode(Preview, fit < 1 ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024):0.##} MB",
    };
}
