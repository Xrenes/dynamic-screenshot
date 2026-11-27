using System.Collections.Immutable;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.Core.Tests.Editing;

/// <summary>Marks drawn on the screen before a scrolling capture move onto the stitched screenshot with their content.</summary>
public sealed class AnnotationTransferTests
{
    private static readonly ArgbColor Red = ArgbColor.FromRgb(255, 0, 0);
    private static readonly PixelRect Area = new(300, 200, 400, 500);

    [Fact]
    public void Marks_MoveFromScreenToTheStitchedImage()
    {
        var arrow = new LineAnnotation(new PointD(320, 260), new PointD(420, 360), Red, 4, LineKind.Arrow);
        var overlay = EditorDocument.Create(PixelBuffer.Solid(1920, 1080, TestImages.White)).Add(arrow);
        var stitched = PixelBuffer.Solid(400, 1700, TestImages.White);
        var placement = new FramePlacement(StitchAxis.Vertical, 500, HeaderLines: 0, FooterLines: 0, BodyShift: 600, FooterShift: 1200, CrossShift: 0);

        var result = AnnotationTransfer.OntoStitched(overlay, Area, stitched, placement);

        Assert.Same(stitched, result.Image);
        var moved = Assert.IsType<LineAnnotation>(Assert.Single(result.Annotations));
        Assert.Equal(new PointD(20, 660), moved.Start);
        Assert.Equal(new PointD(120, 760), moved.End);
        Assert.Equal(arrow.Id, moved.Id);
    }

    [Fact]
    public void Marks_InTheStickyFooter_StayInTheFooter()
    {
        var label = new TextAnnotation(new PointD(310, 690), "Total", Red, 20, Bold: true, TextStyle.Plain);
        var step = new StepAnnotation(new PointD(400, 300), 1, Red, 30);
        var overlay = EditorDocument.Create(PixelBuffer.Solid(1920, 1080, TestImages.White)).Add(label).Add(step);
        var placement = new FramePlacement(StitchAxis.Vertical, 500, HeaderLines: 40, FooterLines: 60, BodyShift: 0, FooterShift: 900, CrossShift: -12);

        var result = AnnotationTransfer.OntoStitched(overlay, Area, PixelBuffer.Solid(388, 1400, 0), placement);

        Assert.Equal(new PointD(-2, 1390), ((TextAnnotation)result.Annotations[0]).Origin);
        Assert.Equal(new PointD(88, 100), ((StepAnnotation)result.Annotations[1]).Center);
    }

    [Fact]
    public void SidewaysCaptures_UseTheHorizontalPosition()
    {
        var box = new ShapeAnnotation(new RectD(500, 250, 40, 40), Red, 3, ShapeKind.Rectangle, Filled: false);
        var overlay = new EditorDocument(PixelBuffer.Solid(1920, 1080, 0), ImmutableList.Create<Annotation>(box));
        var placement = new FramePlacement(StitchAxis.Horizontal, 400, HeaderLines: 0, FooterLines: 0, BodyShift: 250, FooterShift: 0, CrossShift: 0);

        var result = AnnotationTransfer.OntoStitched(overlay, Area, PixelBuffer.Solid(900, 500, 0), placement);

        Assert.Equal(new RectD(450, 50, 40, 40), ((ShapeAnnotation)result.Annotations[0]).Bounds);
    }

    [Fact]
    public void Anchor_IsTheMiddleOfAStroke()
    {
        var stroke = new StrokeAnnotation([new PointD(0, 0), new PointD(10, 40), new PointD(20, 10)], Red, 3, StrokeKind.Pen);

        Assert.Equal(new PointD(10, 20), AnnotationTransfer.AnchorOf(stroke));
    }
}
