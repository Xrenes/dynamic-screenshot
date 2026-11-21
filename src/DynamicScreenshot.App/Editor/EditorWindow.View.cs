using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>Zoom (100% = one image pixel per screen pixel), panning, tiled image display and window placement.</summary>
internal partial class EditorWindow
{
    private const double MinZoom = 0.05;
    private const double MaxZoom = 8;
    private const double CanvasMargin = 28;
    private const int TileHeight = 4096; // keeps each bitmap within GPU texture limits for very long captures
    private const long LargeImagePixels = 16_000_000;

    private double _zoom = 1;
    private double _dpiScale = 1;
    private PixelBuffer? _tiledImage;
    private int _tileBuild;
    private Point? _panStart;
    private Point _panOffsets;

    private double EffectiveScale => _zoom / _dpiScale;

    private void HookViewEvents()
    {
        Scroller.PreviewMouseWheel += OnScrollerWheel;
        Scroller.PreviewMouseDown += OnScrollerPanStart;
        Scroller.PreviewMouseMove += OnScrollerPanMove;
        Scroller.PreviewMouseUp += OnScrollerPanEnd;
        Scroller.ScrollChanged += (_, _) => SyncContentHostSize();
        Scroller.SizeChanged += (_, _) => SyncContentHostSize();
        DpiChanged += (_, e) =>
        {
            _dpiScale = e.NewDpi.DpiScaleX;
            SetZoom(_zoom);
        };
    }

    private void ApplyInitialZoom()
    {
        UpdateLayout();
        var document = Document;
        if (document.Height > document.Width * 1.6)
        {
            FitWidth();
            Scroller.ScrollToTop();
        }
        else
        {
            FitPage();
        }
    }

    private void SetZoom(double zoom, Point? anchor = null)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        var viewportPoint = anchor ?? new Point(Scroller.ViewportWidth / 2, Scroller.ViewportHeight / 2);
        var imagePoint = Scroller.TranslatePoint(viewportPoint, Surface);
        _zoom = zoom;
        ZoomTransform.ScaleX = EffectiveScale;
        ZoomTransform.ScaleY = EffectiveScale;
        RenderOptions.SetBitmapScalingMode(TileHost, _zoom >= 2 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        Surface.ScreenScale = EffectiveScale;
        ZoomText.Text = $"{Math.Round(_zoom * 100)}%";
        UpdateLayout();
        var moved = Surface.TranslatePoint(imagePoint, Scroller);
        Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset + (moved.X - viewportPoint.X));
        Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + (moved.Y - viewportPoint.Y));
    }

    private void ZoomBy(double factor) => SetZoom(_zoom * factor);

    private void FitWidth()
    {
        double available = Math.Max(50, Scroller.ViewportWidth - (2 * CanvasMargin));
        SetZoom(Math.Min(1, available * _dpiScale / Document.Width));
    }

    private void FitPage()
    {
        double width = Math.Max(50, Scroller.ViewportWidth - (2 * CanvasMargin)) * _dpiScale / Document.Width;
        double height = Math.Max(50, Scroller.ViewportHeight - (2 * CanvasMargin)) * _dpiScale / Document.Height;
        SetZoom(Math.Min(1, Math.Min(width, height)));
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => ZoomBy(1.25);

    private void OnZoomOut(object sender, RoutedEventArgs e) => ZoomBy(0.8);

    private void OnFitWidth(object sender, RoutedEventArgs e) => FitWidth();

    private void OnFitPage(object sender, RoutedEventArgs e) => FitPage();

    private void OnActualSize(object sender, RoutedEventArgs e) => SetZoom(1);

    /// <summary>Ctrl+wheel zooms at the cursor; Shift+wheel scrolls sideways.</summary>
    private void OnScrollerWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            SetZoom(_zoom * Math.Pow(1.15, e.Delta / 120.0), e.GetPosition(Scroller));
            e.Handled = true;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - e.Delta);
            e.Handled = true;
        }
    }

    /// <summary>Middle-button drag pans the canvas.</summary>
    private void OnScrollerPanStart(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        _panStart = e.GetPosition(Scroller);
        _panOffsets = new Point(Scroller.HorizontalOffset, Scroller.VerticalOffset);
        Scroller.CaptureMouse();
        Scroller.Cursor = Cursors.ScrollAll;
        e.Handled = true;
    }

    private void OnScrollerPanMove(object sender, MouseEventArgs e)
    {
        if (_panStart is not { } start)
        {
            return;
        }

        var position = e.GetPosition(Scroller);
        Scroller.ScrollToHorizontalOffset(_panOffsets.X - (position.X - start.X));
        Scroller.ScrollToVerticalOffset(_panOffsets.Y - (position.Y - start.Y));
    }

    private void OnScrollerPanEnd(object sender, MouseButtonEventArgs e)
    {
        if (_panStart is null || e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        _panStart = null;
        Scroller.ReleaseMouseCapture();
        Scroller.Cursor = null;
        e.Handled = true;
    }

    /// <summary>Lets small images sit centered in the viewport.</summary>
    private void SyncContentHostSize()
    {
        ContentHost.MinWidth = Scroller.ViewportWidth;
        ContentHost.MinHeight = Scroller.ViewportHeight;
    }

    /// <summary>Big enough that showing it takes a noticeable moment (about a 1080p screen scrolled 8 times).</summary>
    private static bool IsLargeImage(PixelBuffer image) => (long)image.Width * image.Height > LargeImagePixels;

    private void RebuildTilesIfNeeded(PixelBuffer image)
    {
        if (ReferenceEquals(_tiledImage, image))
        {
            return;
        }

        StartTiles(image);
        for (int top = 0; top < image.Height; top += TileHeight)
        {
            AddTile(image, top);
        }

        _tiledImage = image;
    }

    /// <summary>The same as <see cref="RebuildTilesIfNeeded"/>, one tile at a time so a loading animation keeps moving.</summary>
    private async Task BuildTilesAsync(PixelBuffer image, IProgress<double> progress)
    {
        StartTiles(image);
        int build = _tileBuild;
        for (int top = 0; top < image.Height; top += TileHeight)
        {
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (build != _tileBuild)
            {
                return; // a newer build replaced this one while it waited
            }

            AddTile(image, top);
            progress.Report(Math.Min(1, (top + TileHeight) / (double)image.Height));
        }

        _tiledImage = image; // only once every tile exists, so a failure part-way is rebuilt later
    }

    private void StartTiles(PixelBuffer image)
    {
        _tiledImage = null;
        _tileBuild++;
        TileHost.Children.Clear();
        TileHost.Width = image.Width;
        TileHost.Height = image.Height;
    }

    private void AddTile(PixelBuffer image, int top)
    {
        int height = Math.Min(TileHeight, image.Height - top);
        TileHost.Children.Add(new Image
        {
            Source = BitmapInterop.ToBitmapSource(image.CropRows(top, height), opaque: true),
            Width = image.Width,
            Height = height,
            Stretch = Stretch.Fill,
        });
    }

    /// <summary>Opens on the monitor where the capture happened, sized to the image (max 88% of the work area).</summary>
    private void PlaceWindow(PixelRect screenArea, PixelBuffer image)
    {
        var monitors = Monitors.GetAll();
        if (monitors.Count == 0)
        {
            return;
        }

        var monitor = Monitors.FromPoint(monitors, screenArea.X + (screenArea.Width / 2), screenArea.Y + (screenArea.Height / 2));
        double scale = monitor.Scale;
        double workX = monitor.WorkArea.X / scale, workY = monitor.WorkArea.Y / scale;
        double workWidth = monitor.WorkArea.Width / scale, workHeight = monitor.WorkArea.Height / scale;
        const double ChromeWidth = 46 + (2 * CanvasMargin) + 26;
        const double ChromeHeight = 44 + 30 + (2 * CanvasMargin) + 6;
        // Small captures still get room for the export sheet; the minimum never exceeds the screen.
        double maxWidth = workWidth * 0.88;
        double maxHeight = workHeight * 0.88;
        double width = Math.Clamp((image.Width / scale) + ChromeWidth, Math.Min(760, maxWidth), maxWidth);
        double height = Math.Clamp((image.Height / scale) + ChromeHeight, Math.Min(660, maxHeight), maxHeight);
        Width = width;
        Height = height;
        Left = workX + ((workWidth - width) / 2);
        Top = workY + ((workHeight - height) / 2);
    }
}
