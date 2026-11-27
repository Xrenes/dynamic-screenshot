using System.Collections.Immutable;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Editing;

/// <summary>
/// Moves the marks drawn on the capture overlay (in screen pixels) onto a stitched scrolling screenshot, so a mark
/// stays on the content it was drawn on: content marks follow the content, marks on a sticky header or footer stay on it.
/// </summary>
public static class AnnotationTransfer
{
    /// <param name="overlay">The overlay's document: the frozen screen plus the marks, in screen pixels.</param>
    /// <param name="area">The selected area (the first frame of the scrolling capture), in the same pixels.</param>
    public static EditorDocument OntoStitched(EditorDocument overlay, PixelRect area, PixelBuffer stitched, FramePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(stitched);
        ArgumentNullException.ThrowIfNull(placement);
        var moved = overlay.Annotations.Select(annotation => Move(annotation, area, placement)).ToImmutableList();
        return new EditorDocument(stitched, moved);
    }

    /// <summary>The point that decides which part of the frame (header, content or footer) a mark belongs to.</summary>
    public static PointD AnchorOf(Annotation annotation) => annotation switch
    {
        StrokeAnnotation stroke => Middle(stroke.Points),
        LineAnnotation line => new PointD((line.Start.X + line.End.X) / 2, (line.Start.Y + line.End.Y) / 2),
        ShapeAnnotation shape => shape.Bounds.Center,
        SpotlightAnnotation spotlight => spotlight.Bounds.Center,
        ObscureAnnotation obscure => obscure.Bounds.Center,
        TextAnnotation text => text.Origin,
        StepAnnotation step => step.Center,
        StampAnnotation stamp => stamp.Center,
        _ => throw new ArgumentException($"Unknown annotation type {annotation?.GetType().Name}.", nameof(annotation)),
    };

    private static Annotation Move(Annotation annotation, PixelRect area, FramePlacement placement)
    {
        var local = annotation.Offset(-area.X, -area.Y);
        var anchor = AnchorOf(local);
        var (dx, dy) = placement.OffsetAt(placement.Axis == StitchAxis.Vertical ? anchor.Y : anchor.X);
        return dx == 0 && dy == 0 ? local : local.Offset(dx, dy);
    }

    private static PointD Middle(ImmutableArray<PointD> points)
    {
        if (points.IsDefaultOrEmpty)
        {
            return new PointD(0, 0);
        }

        double left = points.Min(p => p.X);
        double right = points.Max(p => p.X);
        double top = points.Min(p => p.Y);
        double bottom = points.Max(p => p.Y);
        return new PointD((left + right) / 2, (top + bottom) / 2);
    }
}
