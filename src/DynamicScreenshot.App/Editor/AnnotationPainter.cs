using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Draws annotations with WPF in image-pixel coordinates. The same code renders the editor canvas and the
/// flattened export, so what you see is what gets saved. UI-thread only (caches brushes).
/// </summary>
internal static class AnnotationPainter
{
    public const double HighlighterOpacity = 0.42;

    public static readonly FontFamily TextFont = new("Segoe UI");
    private static readonly Typeface RegularFace = new(TextFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface BoldFace = new(TextFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Dictionary<uint, SolidColorBrush> Brushes = [];

    public static void Paint(DrawingContext dc, Annotation annotation, EffectCache? effects, PixelBuffer image, double pixelsPerDip)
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
            case ObscureAnnotation obscure when effects is not null:
                PaintObscure(dc, obscure, effects, image);
                break;
        }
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

    /// <summary>Text drawn on a colored label uses a contrasting color.</summary>
    public static SolidColorBrush TextBrush(TextAnnotation text) =>
        text.HasBackground ? BrushFor(text.Color.IsLight ? Palette.Black : ArgbColor.White) : BrushFor(text.Color);

    public static FormattedText CreateText(TextAnnotation text, double pixelsPerDip) => new(
        string.IsNullOrEmpty(text.Text) ? " " : text.Text,
        CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight,
        text.Bold ? BoldFace : RegularFace,
        text.FontSize,
        TextBrush(text),
        pixelsPerDip);

    public static double TextPadding(TextAnnotation text) => text.HasBackground ? Math.Round(text.FontSize * 0.3) : 0;

    public static Rect TextBounds(TextAnnotation text)
    {
        var layout = CreateText(text, 1.0);
        double pad = TextPadding(text);
        return new Rect(text.Origin.X - pad, text.Origin.Y - pad, layout.WidthIncludingTrailingWhitespace + (2 * pad), layout.Height + (2 * pad));
    }

    public static double ArrowHeadLength(LineAnnotation line) => 10 + (line.Thickness * 3.2);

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
        if (line.Kind == LineKind.Line)
        {
            dc.DrawLine(RoundPen(brush, line.Thickness), start, end);
            return;
        }

        Vector direction = end - start;
        double length = direction.Length;
        if (length < 0.5)
        {
            return;
        }

        direction /= length;
        double headLength = Math.Min(length * 0.6, ArrowHeadLength(line));
        double headHalfWidth = headLength * 0.6;
        var basePoint = end - (direction * headLength);
        var normal = new Vector(-direction.Y, direction.X);
        dc.DrawLine(RoundPen(brush, line.Thickness), start, basePoint + (direction * (headLength * 0.35)));

        var head = new StreamGeometry();
        using (var context = head.Open())
        {
            context.BeginFigure(end, isFilled: true, isClosed: true);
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
        if (text.HasBackground)
        {
            double radius = Math.Max(3, text.FontSize * 0.18);
            dc.DrawRoundedRectangle(BrushFor(text.Color), null, TextBounds(text), radius, radius);
            dc.DrawText(layout, origin);
            return;
        }

        // A soft contrasting halo keeps plain text readable on any part of a screenshot.
        var geometry = layout.BuildGeometry(origin);
        var halo = text.Color.IsLight ? Color.FromArgb(170, 0, 0, 0) : Color.FromArgb(225, 255, 255, 255);
        var haloPen = new Pen(new SolidColorBrush(halo), Math.Max(2, text.FontSize * 0.14)) { LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, haloPen, geometry);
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
            BoldFace,
            step.Diameter * 0.5,
            BrushFor(step.Color.IsLight ? Palette.Black : ArgbColor.White),
            pixelsPerDip);
        dc.DrawText(label, new Point(center.X - (label.Width / 2), center.Y - (label.Height / 2)));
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

    private static Pen RoundPen(Brush brush, double thickness) => new(brush, thickness)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    };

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
