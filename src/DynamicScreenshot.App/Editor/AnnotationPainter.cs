using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Draws annotations with WPF in image-pixel coordinates. The same code renders the editor canvas and the
/// flattened export, so what you see is what gets saved. UI-thread only (caches brushes, fonts and glyphs).
/// Spotlights are drawn as one shared layer by <see cref="PaintSpotlights"/>, not by <see cref="Paint"/>.
/// </summary>
internal static class AnnotationPainter
{
    public const double HighlighterOpacity = 0.42;
    private const double StampGlyphFill = 0.48; // the symbol fills about half of the badge
    private const double StampGlyphWeight = 0.035; // extra outline on the symbol, relative to the sticker size

    private static readonly Typeface StepFace = new(new FontFamily(TextAnnotation.DefaultFont), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface GlyphFace = new(StampCatalog.GlyphFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Dictionary<uint, SolidColorBrush> Brushes = [];
    private static readonly Dictionary<string, FontFamily> Families = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<(string Family, bool Bold, bool Italic), Typeface> Typefaces = [];
    private static readonly Dictionary<(StampSymbol Symbol, double Size), Geometry> StampGlyphs = [];

    public static void Paint(DrawingContext dc, Annotation annotation, EffectCache? effects, PixelBuffer? image, double pixelsPerDip)
    {
        switch (annotation)
        {
            case StrokeAnnotation stroke:
                PaintStroke(dc, stroke);
                break;
            case LineAnnotation line:
                PaintLine(dc, line);
                break;
            case ShapeAnnotation shape:
                PaintShape(dc, shape);
                break;
            case TextAnnotation text:
                PaintText(dc, text, pixelsPerDip);
                break;
            case StepAnnotation step:
                PaintStep(dc, step, pixelsPerDip);
                break;
            case StampAnnotation stamp:
                PaintStamp(dc, stamp);
                break;
            case ObscureAnnotation obscure when effects is not null && image is not null:
                PaintObscure(dc, obscure, effects, image);
                break;
        }
    }

    /// <summary>Dims everything in <paramref name="area"/> except the spotlights' shapes (one layer for all of them).</summary>
    public static void PaintSpotlights(DrawingContext dc, IReadOnlyCollection<SpotlightAnnotation> spotlights, Rect area)
    {
        if (spotlights.Count == 0)
        {
            return;
        }

        Geometry shade = new RectangleGeometry(area);
        foreach (var spotlight in spotlights)
        {
            shade = new CombinedGeometry(GeometryCombineMode.Exclude, shade, SpotlightShape(spotlight));
        }

        double dim = Math.Clamp(spotlights.Max(s => s.Dim), SpotlightAnnotation.MinDim, SpotlightAnnotation.MaxDim);
        dc.DrawGeometry(BrushFor(new ArgbColor((byte)Math.Round(dim * 255), 0, 0, 0)), null, shade);
    }

    public static Geometry SpotlightShape(SpotlightAnnotation spotlight)
    {
        var rect = AnnotationGeometry.ToRect(spotlight.Bounds);
        if (spotlight.Shape == ShapeKind.Ellipse)
        {
            return new EllipseGeometry(rect);
        }

        double radius = Math.Min(10, Math.Min(rect.Width, rect.Height) / 4);
        return new RectangleGeometry(rect, radius, radius);
    }

    public static SolidColorBrush BrushFor(ArgbColor color)
    {
        uint key = color.ToArgb();
        if (!Brushes.TryGetValue(key, out var brush))
        {
            brush = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            brush.Freeze();
            Brushes[key] = brush;
        }

        return brush;
    }

    public static FontFamily FontFamilyFor(string? name)
    {
        string key = string.IsNullOrWhiteSpace(name) ? TextAnnotation.DefaultFont : name;
        if (!Families.TryGetValue(key, out var family))
        {
            family = new FontFamily(key);
            Families[key] = family;
        }

        return family;
    }

    /// <summary>Text drawn on a colored label uses a contrasting color.</summary>
    public static SolidColorBrush TextBrush(TextAnnotation text) => text.HasBackground ? ContrastBrush(text.Color) : BrushFor(text.Color);

    public static FormattedText CreateText(TextAnnotation text, double pixelsPerDip) => new(
        string.IsNullOrEmpty(text.Text) ? " " : text.Text,
        CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight,
        TypefaceFor(text),
        text.FontSize,
        TextBrush(text),
        pixelsPerDip);

    public static double TextPadding(TextAnnotation text) => text.HasBackground ? Math.Round(text.FontSize * 0.3) : 0;

    /// <summary>The area the text covers, including its label, outline, halo or shadow.</summary>
    public static Rect TextBounds(TextAnnotation text)
    {
        var box = LabelBounds(text);
        double margin = text.Style switch
        {
            TextStyle.Label => 0,
            TextStyle.Outline => OutlineWidth(text) / 2,
            TextStyle.Shadow => ShadowOffset(text) * 1.6,
            _ => HaloWidth(text) / 2,
        };
        double italicOverhang = text.Italic ? text.FontSize * 0.2 : 0;
        return new Rect(box.X - margin, box.Y - margin, box.Width + (2 * margin) + italicOverhang, box.Height + (2 * margin));
    }

    public static double ArrowHeadLength(LineAnnotation line) => 10 + (line.Thickness * 3.2);

    private static Typeface TypefaceFor(TextAnnotation text)
    {
        var key = (text.FontFamily, text.Bold, text.Italic);
        if (!Typefaces.TryGetValue(key, out var face))
        {
            face = new Typeface(
                FontFamilyFor(text.FontFamily),
                text.Italic ? FontStyles.Italic : FontStyles.Normal,
                text.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStretches.Normal);
            Typefaces[key] = face;
        }

        return face;
    }

    private static Rect LabelBounds(TextAnnotation text)
    {
        var layout = CreateText(text, 1.0);
        double pad = TextPadding(text);
        return new Rect(text.Origin.X - pad, text.Origin.Y - pad, layout.WidthIncludingTrailingWhitespace + (2 * pad), layout.Height + (2 * pad));
    }

    private static SolidColorBrush ContrastBrush(ArgbColor color) => BrushFor(color.IsLight ? Palette.Black : ArgbColor.White);

    private static double HaloWidth(TextAnnotation text) => Math.Max(2, text.FontSize * 0.14);

    private static double OutlineWidth(TextAnnotation text) => Math.Max(2.5, text.FontSize * 0.18);

    private static double ShadowOffset(TextAnnotation text) => Math.Max(1.5, text.FontSize * 0.07);

    private static void PaintStroke(DrawingContext dc, StrokeAnnotation stroke)
    {
        if (stroke.Points.IsDefaultOrEmpty)
        {
            return;
        }

        var brush = BrushFor(stroke.Color);
        bool highlighter = stroke.Kind == StrokeKind.Highlighter;
        if (highlighter)
        {
            dc.PushOpacity(HighlighterOpacity); // one layer, so overlapping parts don't get darker
        }

        if (stroke.Points.Length == 1)
        {
            dc.DrawEllipse(brush, null, ToPoint(stroke.Points[0]), stroke.Thickness / 2, stroke.Thickness / 2);
        }
        else
        {
            dc.DrawGeometry(null, RoundPen(brush, stroke.Thickness), SmoothPath(stroke.Points));
        }

        if (highlighter)
        {
            dc.Pop();
        }
    }

    private static void PaintLine(DrawingContext dc, LineAnnotation line)
    {
        var brush = BrushFor(line.Color);
        var start = ToPoint(line.Start);
        var end = ToPoint(line.End);
        var pen = RoundPen(brush, line.Thickness, line.Dashed);
        if (line.Kind == LineKind.Line)
        {
            dc.DrawLine(pen, start, end);
            return;
        }

        Vector direction = end - start;
        double length = direction.Length;
        if (length < 0.5)
        {
            return;
        }

        direction /= length;
        double headLength = Math.Min(length * (line.DoubleHeaded ? 0.4 : 0.6), ArrowHeadLength(line));
        double inset = headLength * 0.65; // the shaft ends inside the head so its round cap stays hidden
        dc.DrawLine(pen, line.DoubleHeaded ? start + (direction * inset) : start, end - (direction * inset));
        DrawArrowHead(dc, brush, end, direction, headLength);
        if (line.DoubleHeaded)
        {
            DrawArrowHead(dc, brush, start, -direction, headLength);
        }
    }

    private static void DrawArrowHead(DrawingContext dc, Brush brush, Point tip, Vector direction, double headLength)
    {
        double headHalfWidth = headLength * 0.6;
        var basePoint = tip - (direction * headLength);
        var normal = new Vector(-direction.Y, direction.X);
        var head = new StreamGeometry();
        using (var context = head.Open())
        {
            context.BeginFigure(tip, isFilled: true, isClosed: true);
            context.LineTo(basePoint + (normal * headHalfWidth), isStroked: true, isSmoothJoin: true);
            context.LineTo(basePoint - (normal * headHalfWidth), isStroked: true, isSmoothJoin: true);
        }

        head.Freeze();
        dc.DrawGeometry(brush, new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round }, head);
    }

    private static void PaintShape(DrawingContext dc, ShapeAnnotation shape)
    {
        var brush = BrushFor(shape.Color);
        var pen = new Pen(brush, shape.Thickness) { LineJoin = PenLineJoin.Round };
        if (shape.Dashed)
        {
            pen.DashStyle = new DashStyle([2.6, 1.7], 0);
        }

        var fill = shape.Filled ? BrushFor(shape.Color.WithAlpha(64)) : null;
        var rect = new Rect(shape.Bounds.X, shape.Bounds.Y, shape.Bounds.Width, shape.Bounds.Height);
        if (shape.Kind == ShapeKind.Rectangle)
        {
            dc.DrawRoundedRectangle(fill, pen, rect, 2, 2);
        }
        else
        {
            dc.DrawEllipse(fill, pen, new Point(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)), rect.Width / 2, rect.Height / 2);
        }
    }

    private static void PaintText(DrawingContext dc, TextAnnotation text, double pixelsPerDip)
    {
        var layout = CreateText(text, pixelsPerDip);
        var origin = ToPoint(text.Origin);
        if (text.Style == TextStyle.Label)
        {
            double radius = Math.Max(3, text.FontSize * 0.18);
            dc.DrawRoundedRectangle(BrushFor(text.Color), null, LabelBounds(text), radius, radius);
            dc.DrawText(layout, origin);
            return;
        }

        var geometry = layout.BuildGeometry(origin);
        switch (text.Style)
        {
            case TextStyle.Outline:
                dc.DrawGeometry(null, new Pen(ContrastBrush(text.Color), OutlineWidth(text)) { LineJoin = PenLineJoin.Round }, geometry);
                break;
            case TextStyle.Shadow:
                double offset = ShadowOffset(text);
                dc.PushTransform(new TranslateTransform(offset, offset));
                var soft = new Pen(BrushFor(new ArgbColor(60, 0, 0, 0)), offset) { LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(BrushFor(new ArgbColor(130, 0, 0, 0)), soft, geometry);
                dc.Pop();
                break;
            default:
                // A soft contrasting halo keeps plain text readable on any part of a screenshot.
                var halo = text.Color.IsLight ? new ArgbColor(170, 0, 0, 0) : new ArgbColor(225, 255, 255, 255);
                dc.DrawGeometry(null, new Pen(BrushFor(halo), HaloWidth(text)) { LineJoin = PenLineJoin.Round }, geometry);
                break;
        }

        dc.DrawGeometry(TextBrush(text), null, geometry);
    }

    private static void PaintStep(DrawingContext dc, StepAnnotation step, double pixelsPerDip)
    {
        double radius = step.Diameter / 2;
        var center = ToPoint(step.Center);
        dc.DrawEllipse(BrushFor(step.Color), new Pen(BrushFor(ArgbColor.White), Math.Max(1.5, step.Diameter * 0.07)), center, radius, radius);
        var label = new FormattedText(
            step.Number.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            StepFace,
            step.Diameter * 0.5,
            ContrastBrush(step.Color),
            pixelsPerDip);
        dc.DrawText(label, new Point(center.X - (label.Width / 2), center.Y - (label.Height / 2)));
    }

    /// <summary>A round badge with a soft shadow, a white rim and the symbol in a contrasting color.</summary>
    private static void PaintStamp(DrawingContext dc, StampAnnotation stamp)
    {
        double radius = stamp.Size / 2;
        var center = ToPoint(stamp.Center);
        dc.DrawEllipse(BrushFor(new ArgbColor(70, 0, 0, 0)), null, new Point(center.X, center.Y + (stamp.Size * 0.06)), radius, radius);
        dc.DrawEllipse(BrushFor(stamp.Color), new Pen(BrushFor(ArgbColor.White), Math.Max(1.5, stamp.Size * 0.07)), center, radius, radius);
        // The icon font's line symbols are thin at sticker sizes; a matching outline makes every symbol read boldly.
        var ink = ContrastBrush(stamp.Color);
        dc.PushTransform(new TranslateTransform(center.X, center.Y));
        dc.DrawGeometry(ink, new Pen(ink, stamp.Size * StampGlyphWeight) { LineJoin = PenLineJoin.Round }, StampGlyph(stamp.Symbol, stamp.Size * StampGlyphFill));
        dc.Pop();
    }

    /// <summary>The symbol's outline, scaled to fit a <paramref name="size"/> square centered on (0, 0).</summary>
    private static Geometry StampGlyph(StampSymbol symbol, double size)
    {
        var key = (symbol, Math.Round(size, 1));
        if (StampGlyphs.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var text = new FormattedText(
            StampCatalog.Get(symbol).Glyph.ToString(),
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            GlyphFace,
            100,
            BrushFor(ArgbColor.White),
            1.0);
        var geometry = text.BuildGeometry(new Point(0, 0));
        var bounds = geometry.Bounds;
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return Geometry.Empty; // the icon font is missing: the badge still shows its color
        }

        double scale = key.Item2 / Math.Max(bounds.Width, bounds.Height);
        var transform = new TransformGroup();
        transform.Children.Add(new TranslateTransform(-(bounds.X + (bounds.Width / 2)), -(bounds.Y + (bounds.Height / 2))));
        transform.Children.Add(new ScaleTransform(scale, scale));
        geometry.Transform = transform;
        geometry.Freeze();
        StampGlyphs[key] = geometry;
        return geometry;
    }

    private static void PaintObscure(DrawingContext dc, ObscureAnnotation obscure, EffectCache effects, PixelBuffer image)
    {
        var area = ObscureRenderer.TargetArea(obscure, image);
        var bitmap = area.IsEmpty ? null : effects.Get(obscure, image);
        if (bitmap is not null)
        {
            dc.DrawImage(bitmap, new Rect(area.X, area.Y, area.Width, area.Height));
        }
    }

    private static Pen RoundPen(Brush brush, double thickness, bool dashed = false)
    {
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        if (dashed)
        {
            pen.DashStyle = new DashStyle([1.4, 2.4], 0); // in line widths; round caps lengthen each dash
            pen.DashCap = PenLineCap.Round;
        }

        return pen;
    }

    /// <summary>Quadratic curves through segment midpoints give freehand strokes a smooth look.</summary>
    private static StreamGeometry SmoothPath(ImmutableArray<PointD> points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(ToPoint(points[0]), isFilled: false, isClosed: false);
            for (int i = 1; i < points.Length - 1; i++)
            {
                var control = ToPoint(points[i]);
                var next = ToPoint(points[i + 1]);
                context.QuadraticBezierTo(control, new Point((control.X + next.X) / 2, (control.Y + next.Y) / 2), isStroked: true, isSmoothJoin: true);
            }

            context.LineTo(ToPoint(points[^1]), isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point ToPoint(PointD point) => new(point.X, point.Y);
}
