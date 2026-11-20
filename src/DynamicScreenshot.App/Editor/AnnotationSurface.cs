using System.Windows;
using System.Windows.Media;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// The drawing layer over the screenshot tiles. Renders annotations (effects first, then vectors — the same
/// order as export), the in-progress annotation, the selection handles and the crop overlay.
/// Coordinates are image pixels; the parent applies the zoom transform.
/// </summary>
internal sealed class AnnotationSurface : FrameworkElement
{
    private static readonly IReadOnlySet<Guid> NoIds = new HashSet<Guid>();
    private static readonly Brush AccentBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x5B, 0x8C, 0xFF)));
    private static readonly Brush CropShade = Freeze(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)));

    private EditorDocument? _document;
    private Annotation? _preview;
    private Guid? _selectedId;
    private IReadOnlySet<Guid> _hidden = NoIds;
    private RectD? _cropRect;
    private double _screenScale = 1;

    public EffectCache Effects { get; } = new();

    public EditorDocument? Document
    {
        get => _document;
        set
        {
            _document = value;
            if (value is not null)
            {
                Width = value.Width;
                Height = value.Height;
                Effects.Retain(value);
            }

            InvalidateVisual();
        }
    }

    public Annotation? Preview
    {
        get => _preview;
        set
        {
            _preview = value;
            InvalidateVisual();
        }
    }

    public Guid? SelectedId
    {
        get => _selectedId;
        set
        {
            _selectedId = value;
            InvalidateVisual();
        }
    }

    public IReadOnlySet<Guid> Hidden
    {
        get => _hidden;
        set
        {
            _hidden = value ?? NoIds;
            InvalidateVisual();
        }
    }

    public RectD? CropRect
    {
        get => _cropRect;
        set
        {
            _cropRect = value;
            InvalidateVisual();
        }
    }

    /// <summary>Screen DIPs per image pixel, so handles keep a constant on-screen size at any zoom.</summary>
    public double ScreenScale
    {
        get => _screenScale;
        set
        {
            _screenScale = Math.Max(0.01, value);
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var document = _document;
        if (document is null)
        {
            return;
        }

        var bounds = new Rect(0, 0, document.Width, document.Height);
        dc.DrawRectangle(Brushes.Transparent, null, bounds); // hit-testable everywhere
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var visible = document.Annotations.Where(a => !_hidden.Contains(a.Id)).ToList();

        dc.PushClip(new RectangleGeometry(bounds));
        foreach (var obscure in visible.OfType<ObscureAnnotation>())
        {
            AnnotationPainter.Paint(dc, obscure, Effects, document.Image, pixelsPerDip);
        }

        if (_preview is ObscureAnnotation previewObscure)
        {
            AnnotationPainter.Paint(dc, previewObscure, Effects, document.Image, pixelsPerDip);
        }

        // Spotlights dim the screenshot as one layer; annotations stay bright on top of it (same as export).
        var spotlights = visible.OfType<SpotlightAnnotation>().ToList();
        if (_preview is SpotlightAnnotation previewSpotlight)
        {
            spotlights.Add(previewSpotlight);
        }

        AnnotationPainter.PaintSpotlights(dc, spotlights, bounds);
        foreach (var annotation in visible.Where(a => a is not (ObscureAnnotation or SpotlightAnnotation)))
        {
            AnnotationPainter.Paint(dc, annotation, Effects, document.Image, pixelsPerDip);
        }

        if (_preview is not null and not (ObscureAnnotation or SpotlightAnnotation))
        {
            AnnotationPainter.Paint(dc, _preview, Effects, document.Image, pixelsPerDip);
        }

        dc.Pop();
        DrawSelection(dc, document);
        DrawCrop(dc, bounds);
    }

    private void DrawSelection(DrawingContext dc, EditorDocument document)
    {
        var selected = _preview is not null && _preview.Id == _selectedId
            ? _preview
            : _selectedId is { } id && !_hidden.Contains(id) ? document.Find(id) : null;
        if (selected is null)
        {
            return;
        }

        double unit = 1 / _screenScale;
        var frame = AnnotationGeometry.Inflate(AnnotationGeometry.Bounds(selected), 4 * unit);
        var dashed = new Pen(AccentBrush, 1.5 * unit) { DashStyle = new DashStyle([4, 3], 0) };
        dc.DrawRectangle(null, dashed, frame);
        foreach (var (_, position) in AnnotationGeometry.Handles(selected))
        {
            DrawHandle(dc, position, unit);
        }
    }

    private void DrawCrop(DrawingContext dc, Rect bounds)
    {
        if (_cropRect is not { } crop)
        {
            return;
        }

        double unit = 1 / _screenScale;
        var area = AnnotationGeometry.ToRect(crop);
        var shade = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(bounds), new RectangleGeometry(area));
        dc.DrawGeometry(CropShade, null, shade);
        dc.DrawRectangle(null, new Pen(Brushes.White, 1.5 * unit), area);
        var guide = new Pen(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), unit);
        for (int i = 1; i <= 2; i++)
        {
            double x = area.X + (area.Width * i / 3);
            double y = area.Y + (area.Height * i / 3);
            dc.DrawLine(guide, new Point(x, area.Top), new Point(x, area.Bottom));
            dc.DrawLine(guide, new Point(area.Left, y), new Point(area.Right, y));
        }

        var probe = new ShapeAnnotation(crop, default, 0, ShapeKind.Rectangle, Filled: false);
        foreach (var (_, position) in AnnotationGeometry.Handles(probe))
        {
            DrawHandle(dc, position, unit);
        }
    }

    private static void DrawHandle(DrawingContext dc, Point center, double unit)
    {
        double half = 4.5 * unit;
        dc.DrawRectangle(Brushes.White, new Pen(AccentBrush, 1.5 * unit), new Rect(center.X - half, center.Y - half, 2 * half, 2 * half));
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
