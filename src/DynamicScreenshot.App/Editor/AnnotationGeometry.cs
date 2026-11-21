using System.Collections.Immutable;
using System.Windows;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

internal enum HandleKind
{
    None,
    Move,
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
    Start,
    End,
}

/// <summary>Bounds, hit testing and resize handles for annotations (image-pixel coordinates).</summary>
internal static class AnnotationGeometry
{
    /// <summary>How far from a spotlight's edge (in image pixels, before tolerance) a click still picks it.</summary>
    private const double SpotlightEdge = 8;

    public static Rect Bounds(Annotation annotation) => annotation switch
    {
        StrokeAnnotation stroke => Inflate(PointBounds(stroke.Points), (stroke.Thickness / 2) + 1),
        LineAnnotation line => Inflate(new Rect(ToPoint(line.Start), ToPoint(line.End)), line.Kind == LineKind.Arrow ? AnnotationPainter.ArrowHeadLength(line) : line.Thickness),
        ShapeAnnotation shape => Inflate(ToRect(shape.Bounds), (shape.Thickness / 2) + 1),
        TextAnnotation text => AnnotationPainter.TextBounds(text),
        StepAnnotation step => new Rect(step.Center.X - (step.Diameter / 2), step.Center.Y - (step.Diameter / 2), step.Diameter, step.Diameter),
        StampAnnotation stamp => new Rect(stamp.Center.X - (stamp.Size / 2), stamp.Center.Y - (stamp.Size / 2), stamp.Size, stamp.Size * 1.06), // + shadow
        ObscureAnnotation obscure => ToRect(obscure.Bounds),
        SpotlightAnnotation spotlight => ToRect(spotlight.Bounds),
        _ => Rect.Empty,
    };

    public static bool HitTest(Annotation annotation, Point point, double tolerance) => annotation switch
    {
        StrokeAnnotation stroke => DistanceToPolyline(stroke.Points, point) <= (stroke.Thickness / 2) + tolerance,
        LineAnnotation line => DistanceToSegment(point, ToPoint(line.Start), ToPoint(line.End)) <= (line.Thickness / 2) + tolerance
            || (line.Kind == LineKind.Arrow && (point - ToPoint(line.End)).Length <= AnnotationPainter.ArrowHeadLength(line) * 0.6)
            || (line.Kind == LineKind.Arrow && line.DoubleHeaded && (point - ToPoint(line.Start)).Length <= AnnotationPainter.ArrowHeadLength(line) * 0.6),
        ShapeAnnotation shape => shape.Filled ? Inflate(ToRect(shape.Bounds), tolerance).Contains(point) : NearOutline(shape.Bounds, shape.Kind, shape.Thickness, point, tolerance),
        // A spotlight is picked by its edge, so whatever is shown inside it stays clickable.
        SpotlightAnnotation spotlight => NearOutline(spotlight.Bounds, spotlight.Shape, SpotlightEdge, point, tolerance),
        _ => Inflate(Bounds(annotation), tolerance).Contains(point),
    };

    /// <summary>The topmost annotation under the point, optionally ignoring some.</summary>
    public static Annotation? HitTopmost(EditorDocument document, Point point, double tolerance, IReadOnlySet<Guid>? skip = null)
    {
        for (int i = document.Annotations.Count - 1; i >= 0; i--)
        {
            var annotation = document.Annotations[i];
            if (skip?.Contains(annotation.Id) != true && HitTest(annotation, point, tolerance))
            {
                return annotation;
            }
        }

        return null;
    }

    public static IEnumerable<(HandleKind Kind, Point Position)> Handles(Annotation annotation)
    {
        if (annotation is LineAnnotation line)
        {
            yield return (HandleKind.Start, ToPoint(line.Start));
            yield return (HandleKind.End, ToPoint(line.End));
            yield break;
        }

        RectD? box = annotation switch
        {
            ShapeAnnotation shape => shape.Bounds,
            ObscureAnnotation obscure => obscure.Bounds,
            SpotlightAnnotation spotlight => spotlight.Bounds,
            _ => null,
        };
        if (box is not { } bounds)
        {
            yield break;
        }

        var r = ToRect(bounds);
        double cx = r.X + (r.Width / 2);
        double cy = r.Y + (r.Height / 2);
        yield return (HandleKind.TopLeft, r.TopLeft);
        yield return (HandleKind.Top, new Point(cx, r.Top));
        yield return (HandleKind.TopRight, r.TopRight);
        yield return (HandleKind.Right, new Point(r.Right, cy));
        yield return (HandleKind.BottomRight, r.BottomRight);
        yield return (HandleKind.Bottom, new Point(cx, r.Bottom));
        yield return (HandleKind.BottomLeft, r.BottomLeft);
        yield return (HandleKind.Left, new Point(r.Left, cy));
    }

    public static HandleKind HitHandle(Annotation annotation, Point point, double radius) =>
        Handles(annotation).FirstOrDefault(h => (h.Position - point).Length <= radius).Kind;

    /// <summary>Returns a moved or resized copy of the annotation.</summary>
    public static Annotation Apply(Annotation original, HandleKind handle, double dx, double dy) => handle switch
    {
        HandleKind.Move => original.Offset(dx, dy),
        HandleKind.Start when original is LineAnnotation line => line with { Start = line.Start.Offset(dx, dy) },
        HandleKind.End when original is LineAnnotation line => line with { End = line.End.Offset(dx, dy) },
        _ when original is ShapeAnnotation shape => shape with { Bounds = Resize(shape.Bounds, handle, dx, dy) },
        _ when original is ObscureAnnotation obscure => obscure with { Bounds = Resize(obscure.Bounds, handle, dx, dy) },
        _ when original is SpotlightAnnotation spotlight => spotlight with { Bounds = Resize(spotlight.Bounds, handle, dx, dy) },
        _ => original,
    };

    public static RectD Resize(RectD rect, HandleKind handle, double dx, double dy)
    {
        double left = rect.X, top = rect.Y, right = rect.Right, bottom = rect.Bottom;
        if (handle is HandleKind.TopLeft or HandleKind.Left or HandleKind.BottomLeft)
        {
            left += dx;
        }

        if (handle is HandleKind.TopRight or HandleKind.Right or HandleKind.BottomRight)
        {
            right += dx;
        }

        if (handle is HandleKind.TopLeft or HandleKind.Top or HandleKind.TopRight)
        {
            top += dy;
        }

        if (handle is HandleKind.BottomLeft or HandleKind.Bottom or HandleKind.BottomRight)
        {
            bottom += dy;
        }

        return RectD.FromPoints(new PointD(left, top), new PointD(right, bottom));
    }

    public static Rect ToRect(RectD rect) => new(rect.X, rect.Y, Math.Max(0, rect.Width), Math.Max(0, rect.Height));

    public static Point ToPoint(PointD point) => new(point.X, point.Y);

    /// <summary>Grows (or, with a negative amount, shrinks) a rectangle; shrinking past nothing gives an empty rectangle.</summary>
    public static Rect Inflate(Rect rect, double amount)
    {
        if (rect.IsEmpty)
        {
            return rect;
        }

        double width = rect.Width + (2 * amount);
        double height = rect.Height + (2 * amount);
        return width < 0 || height < 0 ? Rect.Empty : new Rect(rect.X - amount, rect.Y - amount, width, height);
    }

    private static Rect PointBounds(ImmutableArray<PointD> points)
    {
        if (points.IsDefaultOrEmpty)
        {
            return Rect.Empty;
        }

        double minX = points.Min(p => p.X), minY = points.Min(p => p.Y);
        double maxX = points.Max(p => p.X), maxY = points.Max(p => p.Y);
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    private static bool NearOutline(RectD bounds, ShapeKind kind, double thickness, Point point, double tolerance)
    {
        var r = ToRect(bounds);
        double reach = (thickness / 2) + tolerance;
        if (kind == ShapeKind.Rectangle)
        {
            return Inflate(r, reach).Contains(point) && !Inflate(r, -reach).Contains(point);
        }

        double rx = Math.Max(1, r.Width / 2), ry = Math.Max(1, r.Height / 2);
        double nx = (point.X - (r.X + rx)) / rx, ny = (point.Y - (r.Y + ry)) / ry;
        double distance = Math.Abs(Math.Sqrt((nx * nx) + (ny * ny)) - 1) * Math.Min(rx, ry);
        return distance <= reach;
    }

    private static double DistanceToPolyline(ImmutableArray<PointD> points, Point point)
    {
        if (points.IsDefaultOrEmpty)
        {
            return double.MaxValue;
        }

        if (points.Length == 1)
        {
            return (ToPoint(points[0]) - point).Length;
        }

        double best = double.MaxValue;
        for (int i = 1; i < points.Length; i++)
        {
            best = Math.Min(best, DistanceToSegment(point, ToPoint(points[i - 1]), ToPoint(points[i])));
        }

        return best;
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        Vector ab = b - a;
        double lengthSquared = ab.LengthSquared;
        if (lengthSquared < 1e-9)
        {
            return (p - a).Length;
        }

        double t = Math.Clamp(Vector.Multiply(p - a, ab) / lengthSquared, 0, 1);
        return (p - (a + (ab * t))).Length;
    }
}
