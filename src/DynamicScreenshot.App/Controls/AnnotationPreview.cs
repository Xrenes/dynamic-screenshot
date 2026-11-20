using System.Windows;
using System.Windows.Media;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Controls;

/// <summary>
/// Shows one annotation exactly as the editor and exports draw it (sticker choices, the text style preview).
/// It sizes itself to the annotation's bounds.
/// </summary>
internal sealed class AnnotationPreview : FrameworkElement
{
    private Annotation? _annotation;

    public Annotation? Annotation
    {
        get => _annotation;
        set
        {
            _annotation = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var bounds = CurrentBounds();
        return bounds.IsEmpty ? new Size(0, 0) : new Size(Math.Ceiling(bounds.Width), Math.Ceiling(bounds.Height));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var bounds = CurrentBounds();
        if (_annotation is null || bounds.IsEmpty)
        {
            return;
        }

        // Center in the space given, in case the layout gives more room than measured.
        double x = ((ActualWidth - bounds.Width) / 2) - bounds.X;
        double y = ((ActualHeight - bounds.Height) / 2) - bounds.Y;
        drawingContext.PushTransform(new TranslateTransform(Math.Round(x), Math.Round(y)));
        AnnotationPainter.Paint(drawingContext, _annotation, null, null, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawingContext.Pop();
    }

    private Rect CurrentBounds() => _annotation is null ? Rect.Empty : AnnotationGeometry.Bounds(_annotation);
}
