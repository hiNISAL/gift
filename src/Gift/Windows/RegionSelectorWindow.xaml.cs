using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Gift.Core;
using Gift.Interop;
using Gift.Services;

namespace Gift.Windows;

/// <summary>
/// Full-screen overlay over a frozen screenshot of all monitors. The user drags out a region (or clicks a
/// window / monitor), adjusts it with the handles, and confirms with Enter, a double-click or the button.
/// All geometry is kept in physical pixels relative to the virtual screen's top-left corner.
/// </summary>
public partial class RegionSelectorWindow : Window
{
    private const int MinimumSize = 8;         // physical pixels
    private const int DragThreshold = 4;       // physical pixels
    private const double HandleSize = 7;       // DIPs
    private const double HandleTolerance = 6;  // DIPs
    private const double Gap = 8;              // DIPs between the selection and the badge / action bar

    private readonly PixelRect _screen;
    private readonly IReadOnlyList<PixelRect> _windows;
    private readonly IReadOnlyList<MonitorArea> _monitors;
    private readonly TaskCompletionSource<PixelRect?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Rectangle[] _handles = new Rectangle[8];
    private readonly Brush _selectionBrush;
    private readonly Brush _hoverBrush;

    private double _scale = 1;
    private Mode _mode = Mode.Idle;
    private bool _hasSelection;
    private PixelRect _selection;
    private PixelRect? _hover;
    private (int X, int Y) _pressPoint;
    private PixelRect _pressSelection;
    private Edges _dragEdges;
    private bool _dragStarted;

    private RegionSelectorWindow(PixelRect screen, BitmapSource snapshot, IReadOnlyList<PixelRect> windows, IReadOnlyList<MonitorArea> monitors)
    {
        InitializeComponent();
        _screen = screen;
        _windows = windows;
        _monitors = monitors;
        _selectionBrush = (Brush)FindResource("Brush.Selection");
        _hoverBrush = (Brush)FindResource("Brush.SelectionHover");
        Snapshot.Source = snapshot;

        for (int i = 0; i < _handles.Length; i++)
        {
            _handles[i] = new Rectangle
            {
                Width = HandleSize,
                Height = HandleSize,
                Fill = (Brush)FindResource("Brush.SelectionHandle"),
                Stroke = _selectionBrush,
                StrokeThickness = 1.5,
                RadiusX = 1.5,
                RadiusY = 1.5,
            };
            Handles.Children.Add(_handles[i]);
        }

        Root.MouseLeftButtonDown += OnRootMouseLeftButtonDown;
        Root.MouseMove += OnRootMouseMove;
        Root.MouseLeftButtonUp += OnRootMouseLeftButtonUp;
        Root.MouseRightButtonUp += OnRootMouseRightButtonUp;
        ActionBar.MouseLeftButtonDown += (_, e) => e.Handled = true; // clicks between the buttons don't start a new selection
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += (_, _) => _result.TrySetResult(null);
    }

    private enum Mode
    {
        Idle,
        Creating,
        Moving,
        Resizing,
    }

    [Flags]
    private enum Edges
    {
        None = 0,
        Left = 1,
        Top = 2,
        Right = 4,
        Bottom = 8,
        Inside = 16,
    }

    /// <summary>Shows the overlay and returns the chosen region in physical screen pixels, or null if cancelled.</summary>
    public static async Task<PixelRect?> SelectAsync(CancellationToken cancellationToken)
    {
        WindowHelper.WaitForComposition(); // windows hidden just before must be gone from the snapshot
        var screen = Monitors.VirtualScreen;
        var snapshot = ScreenSnapshot.Capture(screen);
        var windows = WindowFinder.GetVisibleWindows()
            .Select(w => w.Intersect(screen))
            .Where(w => !w.IsEmpty)
            .Select(w => w.Offset(-screen.X, -screen.Y))
            .ToList();
        var monitors = Monitors.GetAll().Select(m => new MonitorArea(m.Bounds.Offset(-screen.X, -screen.Y), m.Scale)).ToList();

        var window = new RegionSelectorWindow(screen, snapshot, windows, monitors);
        window.Show();
        window.Activate();
        using var registration = cancellationToken.Register(window.Cancel);
        return await window._result.Task;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowHelper.PinDpi(this);
        WindowHelper.ExcludeFromCapture(this);
        WindowHelper.DisableAnimations(this);
        WindowHelper.SetPhysicalBounds(this, _screen);

        _scale = WindowHelper.GetRenderScale(this);
        Root.Width = Snapshot.Width = _screen.Width / _scale;
        Root.Height = Snapshot.Height = _screen.Height / _scale;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        WindowHelper.SetPhysicalBounds(this, _screen); // in case WPF adjusted the size while showing
        Activate();
        Keyboard.Focus(this);

        var cursor = Monitors.CursorPosition;
        var point = Clamp(cursor.X - _screen.X, cursor.Y - _screen.Y);
        _hover = FindCandidate(point);
        Render();
        PlaceHint(point);
    }

    private void OnRootMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var point = ToPixel(e.GetPosition(Root));
        if (e.ClickCount == 2 && _hasSelection && _selection.Contains(point.X, point.Y))
        {
            Confirm();
            return;
        }

        _pressPoint = point;
        _dragStarted = false;
        var edges = _hasSelection ? HitTest(point) : Edges.None;
        _pressSelection = _selection;
        _dragEdges = edges;
        _mode = edges switch
        {
            Edges.None => Mode.Creating,
            Edges.Inside => Mode.Moving,
            _ => Mode.Resizing,
        };

        Root.CaptureMouse();
        e.Handled = true;
    }

    private void OnRootMouseMove(object sender, MouseEventArgs e)
    {
        var point = ToPixel(e.GetPosition(Root));
        int dx = point.X - _pressPoint.X;
        int dy = point.Y - _pressPoint.Y;

        switch (_mode)
        {
            case Mode.Idle:
                if (_hasSelection)
                {
                    Root.Cursor = CursorFor(HitTest(point));
                }
                else
                {
                    var candidate = FindCandidate(point);
                    if (candidate != _hover)
                    {
                        _hover = candidate;
                        Render();
                    }

                    PlaceHint(point);
                }

                break;

            case Mode.Creating:
                if (!_dragStarted && Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold)
                {
                    break;
                }

                _dragStarted = true;
                _hasSelection = true;
                _selection = PixelRect.FromEdges(
                    Math.Min(_pressPoint.X, point.X),
                    Math.Min(_pressPoint.Y, point.Y),
                    Math.Max(_pressPoint.X, point.X),
                    Math.Max(_pressPoint.Y, point.Y));
                Render();
                break;

            case Mode.Moving:
                _selection = _pressSelection with
                {
                    X = Math.Clamp(_pressSelection.X + dx, 0, _screen.Width - _pressSelection.Width),
                    Y = Math.Clamp(_pressSelection.Y + dy, 0, _screen.Height - _pressSelection.Height),
                };
                Render();
                break;

            case Mode.Resizing:
                _selection = Resize(_pressSelection, _dragEdges, dx, dy);
                Render();
                break;
        }
    }

    private void OnRootMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_mode == Mode.Idle)
        {
            return;
        }

        Root.ReleaseMouseCapture();
        var point = ToPixel(e.GetPosition(Root));

        if (_mode == Mode.Creating && !_dragStarted && !_hasSelection && _hover is { } hover)
        {
            // A click without dragging picks the window (or monitor) under the cursor.
            _selection = hover;
            _hasSelection = true;
        }

        if (_hasSelection && (_selection.Width < MinimumSize || _selection.Height < MinimumSize))
        {
            _hasSelection = false; // too small to be intentional
        }

        _mode = Mode.Idle;
        if (!_hasSelection)
        {
            _hover = FindCandidate(point);
        }

        Root.Cursor = _hasSelection ? CursorFor(HitTest(point)) : Cursors.Cross;
        Render();
        if (!_hasSelection)
        {
            PlaceHint(point);
        }
    }

    private void OnRootMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_mode != Mode.Idle)
        {
            return;
        }

        if (_hasSelection)
        {
            // Right-click drops the selection and goes back to picking.
            _hasSelection = false;
            var point = ToPixel(e.GetPosition(Root));
            _hover = FindCandidate(point);
            Root.Cursor = Cursors.Cross;
            Render();
            PlaceHint(point);
        }
        else
        {
            Cancel();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Escape:
                Cancel();
                break;
            case Key.Enter:
            case Key.Space:
                Confirm();
                break;
            case Key.Left:
                Nudge(-step, 0);
                break;
            case Key.Right:
                Nudge(step, 0);
                break;
            case Key.Up:
                Nudge(0, -step);
                break;
            case Key.Down:
                Nudge(0, step);
                break;
            default:
                base.OnKeyDown(e);
                return;
        }

        e.Handled = true;
    }

    private void OnStartClick(object sender, RoutedEventArgs e) => Confirm();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Cancel();

    private void Confirm()
    {
        var region = _hasSelection ? _selection : _hover;
        if (_mode != Mode.Idle || region is not { } r || r.Width < MinimumSize || r.Height < MinimumSize)
        {
            return;
        }

        _result.TrySetResult(r.Offset(_screen.X, _screen.Y));
        Close();
    }

    private void Cancel()
    {
        _result.TrySetResult(null);
        Close();
    }

    private void Nudge(int dx, int dy)
    {
        if (!_hasSelection || _mode != Mode.Idle)
        {
            return;
        }

        _selection = _selection with
        {
            X = Math.Clamp(_selection.X + dx, 0, _screen.Width - _selection.Width),
            Y = Math.Clamp(_selection.Y + dy, 0, _screen.Height - _selection.Height),
        };
        Render();
    }

    private PixelRect Resize(PixelRect start, Edges edges, int dx, int dy)
    {
        int left = start.X, top = start.Y, right = start.Right, bottom = start.Bottom;
        if (edges.HasFlag(Edges.Left))
        {
            left = Math.Clamp(left + dx, 0, _screen.Width);
        }

        if (edges.HasFlag(Edges.Right))
        {
            right = Math.Clamp(right + dx, 0, _screen.Width);
        }

        if (edges.HasFlag(Edges.Top))
        {
            top = Math.Clamp(top + dy, 0, _screen.Height);
        }

        if (edges.HasFlag(Edges.Bottom))
        {
            bottom = Math.Clamp(bottom + dy, 0, _screen.Height);
        }

        // Dragging an edge past the opposite one flips the rectangle instead of inverting it.
        return PixelRect.FromEdges(Math.Min(left, right), Math.Min(top, bottom), Math.Max(left, right), Math.Max(top, bottom));
    }

    private Edges HitTest((int X, int Y) p)
    {
        if (!_hasSelection)
        {
            return Edges.None;
        }

        var s = _selection;
        int tolerance = (int)Math.Ceiling(HandleTolerance * MonitorOf(s.X + s.Width / 2, s.Y + s.Height / 2).Scale);
        if (p.X < s.X - tolerance || p.X > s.Right + tolerance || p.Y < s.Y - tolerance || p.Y > s.Bottom + tolerance)
        {
            return Edges.None;
        }

        var edges = Edges.None;
        int toLeft = Math.Abs(p.X - s.X), toRight = Math.Abs(p.X - s.Right);
        int toTop = Math.Abs(p.Y - s.Y), toBottom = Math.Abs(p.Y - s.Bottom);
        if (Math.Min(toLeft, toRight) <= tolerance)
        {
            edges |= toLeft <= toRight ? Edges.Left : Edges.Right;
        }

        if (Math.Min(toTop, toBottom) <= tolerance)
        {
            edges |= toTop <= toBottom ? Edges.Top : Edges.Bottom;
        }

        if (edges != Edges.None)
        {
            return edges;
        }

        return s.Contains(p.X, p.Y) ? Edges.Inside : Edges.None;
    }

    private static Cursor CursorFor(Edges edges)
    {
        if (edges == Edges.Inside)
        {
            return Cursors.SizeAll;
        }

        bool horizontal = (edges & (Edges.Left | Edges.Right)) != 0;
        bool vertical = (edges & (Edges.Top | Edges.Bottom)) != 0;
        if (horizontal && vertical)
        {
            // Top-left and bottom-right corners resize along the "\" diagonal, the other two along "/".
            return edges.HasFlag(Edges.Left) == edges.HasFlag(Edges.Top) ? Cursors.SizeNWSE : Cursors.SizeNESW;
        }

        return horizontal ? Cursors.SizeWE : vertical ? Cursors.SizeNS : Cursors.Cross;
    }

    private PixelRect? FindCandidate((int X, int Y) p)
    {
        foreach (var window in _windows)
        {
            if (window.Contains(p.X, p.Y))
            {
                return window;
            }
        }

        foreach (var monitor in _monitors)
        {
            if (monitor.Bounds.Contains(p.X, p.Y))
            {
                return monitor.Bounds;
            }
        }

        return null;
    }

    private void Render()
    {
        var full = new Rect(0, 0, Root.Width, Root.Height);
        PixelRect? shown = _hasSelection ? _selection : _mode == Mode.Idle ? _hover : null;

        if (shown is { } area)
        {
            var rect = ToDip(area);
            var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
            geometry.Children.Add(new RectangleGeometry(full));
            geometry.Children.Add(new RectangleGeometry(rect));
            Dim.Data = geometry;

            // A Rectangle draws its stroke inside its bounds, so inflating by the thickness puts the
            // outline just outside the area without covering any of its pixels.
            double thickness = 2 / _scale;
            Outline.Stroke = _hasSelection ? _selectionBrush : _hoverBrush;
            Outline.StrokeThickness = thickness;
            Place(Outline, rect.X - thickness, rect.Y - thickness, rect.Width + 2 * thickness, rect.Height + 2 * thickness);
            Outline.Visibility = Visibility.Visible;

            SizeText.Text = $"{area.Width} × {area.Height}";
            SizeBadge.Visibility = Visibility.Visible;
            PlaceSizeBadge(rect, area);
        }
        else
        {
            Dim.Data = new RectangleGeometry(full);
            Outline.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
        }

        bool showHandles = _hasSelection && _mode != Mode.Creating;
        Handles.Visibility = showHandles ? Visibility.Visible : Visibility.Collapsed;
        if (showHandles)
        {
            PlaceHandles(ToDip(_selection), MonitorOf(_selection.X + _selection.Width / 2, _selection.Y + _selection.Height / 2));
        }

        bool showActions = _hasSelection && _mode == Mode.Idle;
        ActionBar.Visibility = showActions ? Visibility.Visible : Visibility.Collapsed;
        if (showActions)
        {
            PlaceActionBar(ToDip(_selection), _selection);
        }

        Hint.Visibility = !_hasSelection && _mode == Mode.Idle ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PlaceHandles(Rect r, MonitorArea monitor)
    {
        double size = HandleSize * ContentScale(monitor);
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        (double X, double Y)[] points =
        [
            (r.Left, r.Top), (cx, r.Top), (r.Right, r.Top), (r.Right, cy),
            (r.Right, r.Bottom), (cx, r.Bottom), (r.Left, r.Bottom), (r.Left, cy),
        ];
        for (int i = 0; i < points.Length; i++)
        {
            _handles[i].Width = _handles[i].Height = size;
            Canvas.SetLeft(_handles[i], points[i].X - size / 2);
            Canvas.SetTop(_handles[i], points[i].Y - size / 2);
        }
    }

    private void PlaceSizeBadge(Rect rect, PixelRect area)
    {
        var monitorArea = MonitorOf(area.X, area.Y);
        var size = Measure(SizeBadge, monitorArea);
        var monitor = ToDip(monitorArea.Bounds);
        double x = rect.X;
        double y = rect.Y - size.Height - 6;
        if (y < monitor.Top + 2)
        {
            x = rect.X + 6; // no room above: tuck it inside the top-left corner
            y = rect.Y + 6;
        }

        Canvas.SetLeft(SizeBadge, Math.Clamp(x, monitor.Left + 2, Math.Max(monitor.Left + 2, monitor.Right - size.Width - 2)));
        Canvas.SetTop(SizeBadge, y);
    }

    private void PlaceActionBar(Rect rect, PixelRect area)
    {
        var monitorArea = MonitorOf(area.Right - 1, area.Bottom - 1);
        var size = Measure(ActionBar, monitorArea);
        var monitor = ToDip(monitorArea.Bounds);
        double y = rect.Bottom + Gap;
        if (y + size.Height > monitor.Bottom)
        {
            y = rect.Top - Gap - size.Height; // above the selection
            if (y < monitor.Top)
            {
                y = rect.Bottom - Gap - size.Height; // inside, bottom-right corner
            }
        }

        double x = Math.Clamp(rect.Right - size.Width, monitor.Left + 2, Math.Max(monitor.Left + 2, monitor.Right - size.Width - 2));
        Canvas.SetLeft(ActionBar, x);
        Canvas.SetTop(ActionBar, y);
    }

    private void PlaceHint((int X, int Y) cursor)
    {
        var monitorArea = MonitorOf(cursor.X, cursor.Y);
        var size = Measure(Hint, monitorArea);
        var monitor = ToDip(monitorArea.Bounds);
        double x = monitor.X + (monitor.Width - size.Width) / 2;
        double y = monitor.Y + 28;
        if (SizeBadge.Visibility == Visibility.Visible)
        {
            var badge = new Rect(Canvas.GetLeft(SizeBadge), Canvas.GetTop(SizeBadge),
                SizeBadge.DesiredSize.Width, SizeBadge.DesiredSize.Height);
            badge.Inflate(Gap, Gap);
            if (badge.IntersectsWith(new Rect(new Point(x, y), size)))
            {
                y = monitor.Bottom - 28 - size.Height;
            }
        }

        Canvas.SetLeft(Hint, x);
        Canvas.SetTop(Hint, y);
    }

    private MonitorArea MonitorOf(int x, int y)
    {
        foreach (var monitor in _monitors)
        {
            if (monitor.Bounds.Contains(x, y))
            {
                return monitor;
            }
        }

        return _monitors.Count > 0 ? _monitors[0] : new MonitorArea(new PixelRect(0, 0, _screen.Width, _screen.Height), _scale);
    }

    /// <summary>
    /// The overlay spans all monitors but WPF renders it at a single DPI; scale badges, bars and handles
    /// so they have their normal size on the monitor they're on.
    /// </summary>
    private double ContentScale(MonitorArea monitor) => monitor.Scale / _scale;

    private Size Measure(FrameworkElement element, MonitorArea monitor)
    {
        double factor = ContentScale(monitor);
        element.LayoutTransform = Math.Abs(factor - 1) < 0.01 ? Transform.Identity : new ScaleTransform(factor, factor);
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return element.DesiredSize;
    }

    private static void Place(FrameworkElement element, double x, double y, double width, double height)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        element.Width = width;
        element.Height = height;
    }

    private (int X, int Y) ToPixel(Point dip) =>
        Clamp((int)Math.Round(dip.X * _scale), (int)Math.Round(dip.Y * _scale));

    private (int X, int Y) Clamp(int x, int y) =>
        (Math.Clamp(x, 0, _screen.Width), Math.Clamp(y, 0, _screen.Height));

    private Rect ToDip(PixelRect r) => new(r.X / _scale, r.Y / _scale, r.Width / _scale, r.Height / _scale);

    /// <param name="Bounds">Monitor bounds relative to the virtual screen, in physical pixels.</param>
    /// <param name="Scale">The monitor's DPI scale.</param>
    private readonly record struct MonitorArea(PixelRect Bounds, double Scale);
}
