using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Gift.Core;
using Gift.Interop;

namespace Gift.Windows;

/// <summary>
/// Small floating bar with the elapsed time and stop / discard buttons. It sits next to the recorded
/// region, never takes focus away from the app being recorded, and is excluded from capture.
/// </summary>
public partial class RecordingToolbar : Window
{
    private readonly PixelRect _region;
    private readonly DispatcherTimer _timer;
    private Func<TimeSpan>? _elapsed;
    private (int X, int Y)? _dragOffset;

    public RecordingToolbar(PixelRect region)
    {
        InitializeComponent();
        _region = region;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, OnTick, Dispatcher);
        _timer.Stop();

        Bar.MouseLeftButtonDown += OnBarMouseDown;
        Bar.MouseMove += OnBarMouseMove;
        Bar.MouseLeftButtonUp += OnBarMouseUp;
        SourceInitialized += OnSourceInitialized;
        Closed += (_, _) => _timer.Stop();
    }

    public event EventHandler? StopRequested;

    public event EventHandler? DiscardRequested;

    public void StartTimer(Func<TimeSpan> elapsed)
    {
        _elapsed = elapsed;
        _timer.Start();
        OnTick(this, EventArgs.Empty);
        ((Storyboard)Resources["Pulse"]).Begin(this, isControllable: true);
    }

    public void ShowFinishing()
    {
        _timer.Stop();
        ((Storyboard)Resources["Pulse"]).Stop(this);
        Buttons.Visibility = Visibility.Collapsed;
        Busy.Visibility = Visibility.Visible;
        ((Storyboard)Resources["Spin"]).Begin(this);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowHelper.PinDpi(this);
        WindowHelper.AddExtendedStyles(this, Interop.Win32.WS_EX_TOOLWINDOW | Interop.Win32.WS_EX_NOACTIVATE);
        WindowHelper.ExcludeFromCapture(this);
        WindowHelper.DisableAnimations(this);

        // The window keeps the DPI it was created with; scale the content to look right on the
        // monitor it is actually shown on.
        double renderScale = WindowHelper.GetRenderScale(this);
        var monitor = Monitors.FromRect(_region);
        double contentScale = monitor.Scale / renderScale;
        if (Math.Abs(contentScale - 1) > 0.01)
        {
            Bar.LayoutTransform = new ScaleTransform(contentScale, contentScale);
        }

        var content = (FrameworkElement)Content;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        int width = (int)Math.Ceiling(content.DesiredSize.Width * renderScale);
        int height = (int)Math.Ceiling(content.DesiredSize.Height * renderScale);
        var position = ChoosePosition(monitor, width, height);
        WindowHelper.SetPhysicalBounds(this, new PixelRect(position.X, position.Y, width, height));
    }

    /// <summary>Below the region's right edge if there is room, else above it, else inside its bottom-right corner.</summary>
    private (int X, int Y) ChoosePosition(MonitorInfo monitor, int width, int height)
    {
        var work = monitor.WorkArea;
        int gap = (int)Math.Round(2 * monitor.Scale); // the bar's margin already adds some space

        int y = _region.Bottom + gap;
        if (y + height > work.Bottom)
        {
            y = _region.Y - gap - height;
            if (y < work.Y)
            {
                y = _region.Bottom - height - gap;
            }
        }

        int x = Math.Clamp(_region.Right - width, work.X, Math.Max(work.X, work.Right - width));
        return (x, y);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_elapsed is null)
        {
            return;
        }

        var elapsed = _elapsed();
        TimeText.Text = elapsed.TotalHours >= 1 ? elapsed.ToString(@"h\:mm\:ss") : elapsed.ToString(@"mm\:ss");
    }

    private void OnStopClick(object sender, RoutedEventArgs e) => StopRequested?.Invoke(this, EventArgs.Empty);

    private void OnDiscardClick(object sender, RoutedEventArgs e) => DiscardRequested?.Invoke(this, EventArgs.Empty);

    // Dragging is done by hand (not DragMove) so the window never gets activated.
    private void OnBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        var cursor = Monitors.CursorPosition;
        var bounds = WindowHelper.GetPhysicalBounds(this);
        _dragOffset = (cursor.X - bounds.X, cursor.Y - bounds.Y);
        Bar.CaptureMouse();
        e.Handled = true;
    }

    private void OnBarMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragOffset is { } offset && Bar.IsMouseCaptured)
        {
            var cursor = Monitors.CursorPosition;
            WindowHelper.MovePhysical(this, cursor.X - offset.X, cursor.Y - offset.Y);
        }
    }

    private void OnBarMouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragOffset = null;
        Bar.ReleaseMouseCapture();
    }
}
