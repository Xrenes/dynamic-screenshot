using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// The capture surface for one monitor. It shows a frozen snapshot, softly blurred and dimmed, with the
/// hovered or selected area sharp. Behavior is split across partial files:
/// Selection (picking and adjusting the area), Layout (positioning the controls) and Live (scrolling capture).
/// </summary>
public partial class CaptureOverlayWindow : Window
{
    private const double BlurRadiusPerUnit = 1.6;

    private readonly CaptureCoordinator _coordinator;
    private readonly PixelBuffer _snapshot;
    private readonly WindowLocator _locator;
    private readonly bool _visibleToScreenshots = Environment.GetEnvironmentVariable("DS_QA_VISIBLE") == "1";
    private IntPtr _hwnd;
    private double _scale = 1.0;
    private OverlayMode _mode = OverlayMode.Hover;
    private PixelRect _selection;

    internal CaptureOverlayWindow(CaptureCoordinator coordinator, MonitorInfo monitor, PixelBuffer snapshot, WindowLocator locator, AppSettings settings)
    {
        _coordinator = coordinator;
        Monitor = monitor;
        _snapshot = snapshot;
        _locator = locator;
        InitializeComponent();

        var bitmap = BitmapInterop.ToBitmapSource(snapshot, opaque: true);
        SharpImage.Source = bitmap;
        BlurImage.Source = bitmap;
        if (settings.BlurStrength > 0.1)
        {
            BlurFx.Radius = settings.BlurStrength * BlurRadiusPerUnit;
        }
        else
        {
            BlurImage.Effect = null;
        }

        DimRect.Opacity = settings.DimOpacity;

        CreateHandles();
        HookSelectionEvents();
        HookLiveEvents();
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            UpdateScale();
            LayoutChrome();
        };
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        Deactivated += (_, _) => StopDirectInput(); // a held key or middle-click scroll must not outlive the focus
        Closed += (_, _) =>
        {
            StopDirectInput();
            DisposeEngine();
        };
    }

    private enum OverlayMode
    {
        Hover,
        PendingClick,
        Drawing,
        Selected,
        Moving,
        Resizing,
        Live,
        Finishing,
    }

    internal MonitorInfo Monitor { get; }

    private PixelRect MonitorArea => new(0, 0, _snapshot.Width, _snapshot.Height);

    internal void FocusOverlay()
    {
        Activate();
        SetForegroundWindow(_hwnd);
        Keyboard.Focus(this);
    }

    internal void CloseOverlay()
    {
        DisposeEngine();
        if (_hwnd != IntPtr.Zero)
        {
            WindowRegion.Clear(_hwnd);
        }

        Close();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyMonitorBounds();
        UpdateScale();
        LayoutChrome();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyMonitorBounds();
        HookTiltWheel();
    }

    /// <summary>Covers exactly this monitor, in physical pixels (taskbar included).</summary>
    private void ApplyMonitorBounds()
    {
        var bounds = Monitor.Bounds;
        SetWindowPos(_hwnd, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE);
    }

    private void UpdateScale()
    {
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double width = _snapshot.Width / _scale;
        double height = _snapshot.Height / _scale;
        foreach (var element in new FrameworkElement[] { SharpImage, BlurImage, DimRect })
        {
            element.Width = width;
            element.Height = height;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_mode == OverlayMode.Live)
        {
            e.Handled = HandleLiveKey(key, e.IsRepeat);
            return;
        }

        if (_mode == OverlayMode.Finishing)
        {
            e.Handled = true;
            return;
        }

        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool selected = _mode == OverlayMode.Selected;
        switch (key)
        {
            case Key.Escape:
                _coordinator.Cancel();
                e.Handled = true;
                break;
            case Key.Enter when selected:
                CaptureSelection(copyOnly: false);
                e.Handled = true;
                break;
            case Key.C when ctrl && selected:
                CaptureSelection(copyOnly: true);
                e.Handled = true;
                break;
            case Key.Space when selected:
                StartLive(ScrollDirection.Down, autoStart: true);
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when selected && ctrl:
                NudgeSelection(key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1);
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when selected:
                StartTowards(DirectionForKey(key)); // the arrow picks the scrolling direction
                e.Handled = true;
                break;
        }
    }

    private void CaptureSelection(bool copyOnly)
    {
        var area = _selection.Intersect(MonitorArea);
        if (area.IsEmpty)
        {
            return;
        }

        _coordinator.Complete(new CaptureResult(_snapshot.Crop(area), copyOnly, ToScreen(area)));
    }

    private void OnCaptureClick(object sender, RoutedEventArgs e) => CaptureSelection(copyOnly: false);

    private void OnCopyClick(object sender, RoutedEventArgs e) => CaptureSelection(copyOnly: true);

    private void OnScrollCaptureClick(object sender, RoutedEventArgs e) => StartLive(ScrollDirection.Down, autoStart: true);

    private void OnCancelClick(object sender, RoutedEventArgs e) => _coordinator.Cancel();

    // ---- coordinate helpers (selection is kept in monitor-local physical pixels) ----
    private Rect ToDip(PixelRect area) => new(area.X / _scale, area.Y / _scale, area.Width / _scale, area.Height / _scale);

    private PixelRect ToPixels(Rect area) => PixelRect.FromEdges(
        (int)Math.Floor(area.X * _scale), (int)Math.Floor(area.Y * _scale),
        (int)Math.Ceiling(area.Right * _scale), (int)Math.Ceiling(area.Bottom * _scale));

    private (int X, int Y) ToPixel(Point point) => (
        Math.Clamp((int)Math.Round(point.X * _scale), 0, _snapshot.Width),
        Math.Clamp((int)Math.Round(point.Y * _scale), 0, _snapshot.Height));

    private PixelRect ToScreen(PixelRect local) => local.Offset(Monitor.Bounds.X, Monitor.Bounds.Y);

    private PixelRect ToLocal(PixelRect screen) => screen.Offset(-Monitor.Bounds.X, -Monitor.Bounds.Y);

    /// <summary>Shows the given area sharp and undimmed; everything else stays blurred.</summary>
    private void SetVeilHole(PixelRect? hole)
    {
        if (hole is not { IsEmpty: false } area)
        {
            Veil.Clip = null;
            return;
        }

        var full = new RectangleGeometry(new Rect(0, 0, _snapshot.Width / _scale, _snapshot.Height / _scale));
        Veil.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(ToDip(area)));
    }
}
