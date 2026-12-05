using System.Collections.Immutable;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// The mouse wheel sizes things live (up is bigger), as in Lightshot. With a drawing tool picked, a turn makes its line
/// thicker or its text, steps or stickers bigger, and a sample of the new size shows at the mouse, drawn the way the
/// mark will be, with the size above it; it fades a moment after the last turn. While typing, a turn sizes the text
/// being typed. With Select, it sizes the picked mark, and a run of turns on one mark is a single undo step.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private static readonly TimeSpan SizePreviewHold = TimeSpan.FromMilliseconds(900);
    private static readonly Duration SizePreviewFade = new(TimeSpan.FromMilliseconds(350));
    private static readonly Guid SizeSampleId = Guid.NewGuid();

    private readonly EffectCache _sampleEffects = new();
    private DispatcherTimer? _sizePreviewTimer;
    private int _sizePreviewRun;
    private bool _sizeSampleShown;
    private (Guid Mark, EditorDocument Result)? _lastWheelResize;

    /// <summary>Whether the size shows at the mouse after a wheel turn (for the UI tests).</summary>
    internal bool IsSizePreviewShown => SizePreview.Visibility == Visibility.Visible;

    /// <summary>Whether a sample of the tool's new size shows at the mouse (for the UI tests).</summary>
    internal bool IsSizeSampleShown => IsSizePreviewShown && SizeSample.Visibility == Visibility.Visible;

    /// <summary>A wheel turn while an area is selected, or while a mark is being drawn: sizes what is in use.</summary>
    private void ResizeWithWheel(int notches, Point mouse)
    {
        if (_textEditor is not null && _textTemplate is not null)
        {
            ResizeTypedText(notches, mouse);
        }
        else if (_tool?.Kind == EditorTool.Select)
        {
            if (_mode == OverlayMode.Selected)
            {
                ResizePickedMark(notches, mouse); // not while the mark is being dragged
            }
        }
        else if (_toolInfo is { } info && _options.SizeOf(info.Tool) is not null)
        {
            ResizeTool(info, notches, mouse);
        }
        else if (_mode == OverlayMode.Selected)
        {
            ShowNote(_toolInfo is { } other ? $"{other.Name} has no size" : "Scrolling is locked: click the lock to scroll", NoteDuration);
        }
    }

    /// <summary>The wheel over the text being typed sizes it (instead of scrolling the text box).</summary>
    private void OnTextEditorWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        (int notch, _wheel) = _wheel.Add(e.Delta);
        if (notch != 0)
        {
            ResizeTypedText(notch, e.GetPosition(this));
        }
    }

    private void ResizeTool(OverlayToolInfo info, int notches, Point mouse)
    {
        _options = _options.Resized(info.Tool, notches);
        RefreshOptions(info.Tool);
        double size = _options.SizeOf(info.Tool) ?? 0;

        // While a mark is being drawn it shows the new size itself; otherwise a sample at the mouse does.
        ShowSizePreview(mouse, ToolSizes.Describe(info.Name, size, info.Tool == EditorTool.Blur), withSample: _mode == OverlayMode.Selected);
    }

    private void ResizeTypedText(int notches, Point mouse)
    {
        if (_textEditor is not { } box || _textTemplate is not { } template)
        {
            return;
        }

        double size = ToolSizes.Grow(ToolSizes.Text, template.FontSize, notches);
        _textTemplate = template with { FontSize = size };
        CanvasTextEditor.Resize(box, _textTemplate);
        _options = _options with { FontSize = size }; // the next text starts at this size too
        RefreshOptions(EditorTool.Text);
        ShowSizePreview(mouse, ToolSizes.Describe("Text", size, isBlur: false), withSample: false);
    }

    private void ResizePickedMark(int notches, Point mouse)
    {
        if (SelectedId is not { } id || Document.Find(id) is not { } mark)
        {
            ShowNote("Click a mark to pick it, then turn the wheel to size it", NoteDuration);
            return;
        }

        if (ToolSizes.Resize(mark, notches) is not { } resized)
        {
            ShowNote($"{ToolSizes.NameOf(mark)} has no size", NoteDuration);
            return;
        }

        if (!resized.Equals(mark))
        {
            var next = Document.Replace(resized);
            if (_lastWheelResize is { } last && last.Mark == id && ReferenceEquals(last.Result, Document) && _history.CanUndo)
            {
                _history = _history.ReplacePresent(next); // more turns on the same mark: still one undo step
                OnDocumentChanged();
            }
            else
            {
                Commit(next);
            }

            _lastWheelResize = (id, Document);
        }

        // The mark itself shows the new size; the number shows at the mouse.
        string size = ToolSizes.Describe(ToolSizes.NameOf(resized), ToolSizes.SizeOf(resized) ?? 0, resized is ObscureAnnotation);
        ShowSizePreview(mouse, size, withSample: false);
    }

    // ---- the preview at the mouse ----

    private void ShowSizePreview(Point mouse, string size, bool withSample)
    {
        _sizePreviewRun++;
        _sizeSampleShown = withSample;
        SizeTagText.Text = size;
        SizePreview.BeginAnimation(OpacityProperty, null);
        SizePreview.Opacity = 1;
        SizePreview.Visibility = Visibility.Visible;
        PlaceSizePreview(mouse);
        if (_sizePreviewTimer is null)
        {
            _sizePreviewTimer = new DispatcherTimer { Interval = SizePreviewHold };
            _sizePreviewTimer.Tick += (_, _) => FadeSizePreview();
        }

        _sizePreviewTimer.Stop();
        _sizePreviewTimer.Start();
    }

    private void FadeSizePreview()
    {
        _sizePreviewTimer?.Stop();
        int run = _sizePreviewRun;
        var fade = new DoubleAnimation(0, SizePreviewFade);
        fade.Completed += (_, _) =>
        {
            if (run == _sizePreviewRun)
            {
                HideSizePreview(); // unless another turn came meanwhile
            }
        };
        SizePreview.BeginAnimation(OpacityProperty, fade);
    }

    private void HideSizePreview()
    {
        if (SizePreview.Visibility != Visibility.Visible)
        {
            return;
        }

        _sizePreviewTimer?.Stop();
        _sizePreviewRun++;
        SizePreview.BeginAnimation(OpacityProperty, null);
        SizePreview.Visibility = Visibility.Collapsed;
        SizeSample.Source = null;
        _sizeSampleShown = false;
    }

    /// <summary>Until it fades, the preview stays with the mouse.</summary>
    private void FollowWithSizePreview(Point mouse)
    {
        if (SizePreview.Visibility == Visibility.Visible)
        {
            PlaceSizePreview(mouse);
        }
    }

    private void PlaceSizePreview(Point mouse)
    {
        var anchor = new Rect(mouse, mouse); // in window units: the sample, or just the mouse
        if (_sizeSampleShown && SampleDrawing(mouse) is { } sample)
        {
            var bounds = sample.Bounds; // in screen pixels, like the marks
            anchor = new Rect(bounds.X / _scale, bounds.Y / _scale, bounds.Width / _scale, bounds.Height / _scale);
            SizeSample.Source = new DrawingImage(sample);
            PlaceRect(SizeSample, anchor);
            SizeSample.Visibility = Visibility.Visible;
        }
        else
        {
            SizeSample.Source = null;
            SizeSample.Visibility = Visibility.Collapsed;
        }

        // The size just above the sample; under the mouse pointer near the top of the screen.
        SizeTag.Measure(Unbounded);
        var tag = SizeTag.DesiredSize;
        double width = _snapshot.Width / _scale;
        double x = Math.Clamp(anchor.X + (anchor.Width / 2) - (tag.Width / 2), EdgeMargin, Math.Max(EdgeMargin, width - tag.Width - EdgeMargin));
        double y = anchor.Top - tag.Height - 10;
        if (y < EdgeMargin)
        {
            y = Math.Max(anchor.Bottom, mouse.Y + 22) + 6;
        }

        PlaceAt(SizeTag, x, y);
    }

    /// <summary>The picked tool's sample at the mouse, drawn by the same painter as the real mark (in screen pixels).</summary>
    private DrawingGroup? SampleDrawing(Point mouse)
    {
        if (_toolInfo is not { } info || SampleMark(info.Tool, new PointD(mouse.X * _scale, mouse.Y * _scale)) is not { } mark)
        {
            return null;
        }

        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            AnnotationPainter.Paint(dc, mark, _sampleEffects, Document.Image, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (mark is ObscureAnnotation obscure)
            {
                // Blur over a plain background can look like nothing at all: outline the patch.
                var outline = new Pen((Brush)FindResource("Brush.Accent"), 1.5 * _scale) { DashStyle = new DashStyle([3, 2], 0) };
                dc.DrawRectangle(null, outline, AnnotationGeometry.ToRect(obscure.Bounds));
            }
        }

        drawing.Freeze();
        return drawing.Bounds.IsEmpty ? null : drawing;
    }

    /// <summary>A sample mark for the tool around <paramref name="center"/> (screen pixels), in the current options.</summary>
    private Annotation? SampleMark(EditorTool tool, PointD center)
    {
        var o = _options;
        double unit = _scale; // one window unit, in screen pixels
        switch (tool)
        {
            case EditorTool.Pen:
            {
                var wave = Wave(center, Math.Max(24 * unit, o.PenThickness * 3), Math.Max(6 * unit, o.PenThickness * 0.8));
                return new StrokeAnnotation(wave, o.PenColor, o.PenThickness, StrokeKind.Pen) { Id = SizeSampleId };
            }

            case EditorTool.Highlighter:
            {
                var wave = Wave(center, Math.Max(26 * unit, o.HighlighterThickness * 2), Math.Max(5 * unit, o.HighlighterThickness * 0.4));
                return new StrokeAnnotation(wave, o.HighlighterColor, o.HighlighterThickness, StrokeKind.Highlighter) { Id = SizeSampleId };
            }
            case EditorTool.Arrow:
            {
                var arrow = new LineAnnotation(center, center, o.ArrowColor, o.ArrowThickness, LineKind.Arrow);
                double half = Math.Max(28 * unit, AnnotationPainter.ArrowHeadLength(arrow) + (10 * unit));
                return arrow with
                {
                    Start = center.Offset(-half, 0),
                    End = center.Offset(half, 0),
                    Dashed = o.ArrowDashed,
                    DoubleHeaded = o.ArrowDoubleHeaded,
                    Id = SizeSampleId,
                };
            }

            case EditorTool.Shape when o.Shape == ShapeChoice.Line:
                return new LineAnnotation(center.Offset(-28 * unit, 0), center.Offset(28 * unit, 0), o.ShapeColor, o.ShapeThickness, LineKind.Line)
                {
                    Dashed = o.ShapeDashed,
                    Id = SizeSampleId,
                };
            case EditorTool.Shape:
            {
                double width = Math.Max(52 * unit, o.ShapeThickness * 6);
                double height = width * 0.68;
                var kind = o.Shape == ShapeChoice.Ellipse ? ShapeKind.Ellipse : ShapeKind.Rectangle;
                var bounds = new RectD(center.X - (width / 2), center.Y - (height / 2), width, height);
                return new ShapeAnnotation(bounds, o.ShapeColor, o.ShapeThickness, kind, o.ShapeFilled) { Dashed = o.ShapeDashed, Id = SizeSampleId };
            }

            case EditorTool.Text:
            {
                var text = CanvasTextEditor.NewMark(o, center) with { Text = "Aa", Id = SizeSampleId };
                var bounds = AnnotationPainter.TextBounds(text);
                return text.Offset(center.X - (bounds.X + (bounds.Width / 2)), center.Y - (bounds.Y + (bounds.Height / 2))); // centered on the mouse
            }

            case EditorTool.Step:
                return new StepAnnotation(center, Document.NextStepNumber, o.StepColor, o.StepSize) { Id = SizeSampleId };
            case EditorTool.Stamp:
                return new StampAnnotation(center, o.StampSymbol, o.StampColor, o.StampSize) { Id = SizeSampleId };
            case EditorTool.Blur:
            {
                double width = 76 * unit;
                double height = 50 * unit;
                var bounds = new RectD(center.X - (width / 2), center.Y - (height / 2), width, height);
                return new ObscureAnnotation(bounds, o.BlurMode, o.BlurStrength, o.RedactColor) { Id = SizeSampleId };
            }

            default:
                return null;
        }
    }

    /// <summary>A short S-shaped stroke through <paramref name="center"/>, for the pen and marker samples.</summary>
    private static ImmutableArray<PointD> Wave(PointD center, double halfLength, double height)
    {
        const int Steps = 16;
        var points = ImmutableArray.CreateBuilder<PointD>(Steps + 1);
        for (int i = 0; i <= Steps; i++)
        {
            double t = (2.0 * i / Steps) - 1; // -1 … 1
            points.Add(center.Offset(t * halfLength, -Math.Sin(Math.PI * t) * height));
        }

        return points.MoveToImmutable();
    }
}
