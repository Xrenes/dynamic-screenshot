using System.Collections.Immutable;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Tests.Editing;

public sealed class EditorDocumentTests
{
    private static readonly ArgbColor Red = ArgbColor.FromRgb(255, 0, 0);

    [Fact]
    public void Add_Replace_Remove_ProduceNewDocuments()
    {
        var original = EditorDocument.Create(PixelBuffer.Solid(100, 80, TestImages.White));
        var shape = new ShapeAnnotation(new RectD(10, 10, 20, 20), Red, 3, ShapeKind.Rectangle, Filled: false);

        var added = original.Add(shape);
        var moved = added.Replace(shape.Offset(5, 5));
        var removed = moved.Remove(shape.Id);

        Assert.Empty(original.Annotations);
        Assert.Single(added.Annotations);
        Assert.Equal(new RectD(15, 15, 20, 20), ((ShapeAnnotation)moved.Annotations[0]).Bounds);
        Assert.Empty(removed.Annotations);
        Assert.Same(removed, removed.Remove(Guid.NewGuid()));
    }

    [Fact]
    public void Add_Throws_ForDuplicateIds_AndReplace_ThrowsForUnknownIds()
    {
        var shape = new ShapeAnnotation(new RectD(0, 0, 5, 5), Red, 1, ShapeKind.Ellipse, Filled: true);
        var document = EditorDocument.Create(PixelBuffer.Solid(10, 10, 0)).Add(shape);

        Assert.Throws<InvalidOperationException>(() => document.Add(shape));
        Assert.Throws<InvalidOperationException>(() => document.Replace(shape with { Id = Guid.NewGuid() }));
    }

    [Fact]
    public void Crop_CropsPixelsAndShiftsAnnotations()
    {
        var image = TestImages.Document(200, 150);
        var arrow = new LineAnnotation(new PointD(50, 60), new PointD(90, 100), Red, 4, LineKind.Arrow);
        var document = EditorDocument.Create(image).Add(arrow);

        var cropped = document.Crop(new PixelRect(40, 50, 100, 80));

        Assert.Equal(100, cropped.Width);
        Assert.Equal(80, cropped.Height);
        Assert.Equal(image.GetPixel(40, 50), cropped.Image.GetPixel(0, 0));
        var shifted = (LineAnnotation)cropped.Annotations[0];
        Assert.Equal(new PointD(10, 10), shifted.Start);
        Assert.Equal(arrow.Id, shifted.Id);
        Assert.Throws<ArgumentException>(() => document.Crop(new PixelRect(500, 500, 10, 10)));
    }

    [Fact]
    public void NextStepNumber_ContinuesTheSequence()
    {
        var document = EditorDocument.Create(PixelBuffer.Solid(10, 10, 0));
        Assert.Equal(1, document.NextStepNumber);

        document = document.Add(new StepAnnotation(new PointD(1, 1), 1, Red, 24))
            .Add(new StepAnnotation(new PointD(2, 2), 4, Red, 24));

        Assert.Equal(5, document.NextStepNumber);
    }

    [Fact]
    public void Offset_MovesEveryAnnotationKind()
    {
        Annotation[] annotations =
        [
            new StrokeAnnotation([new PointD(0, 0), new PointD(1, 1)], Red, 2, StrokeKind.Pen),
            new TextAnnotation(new PointD(3, 4), "hi", Red, 16, Bold: true, TextStyle.Plain),
            new StepAnnotation(new PointD(5, 5), 1, Red, 20),
            new ObscureAnnotation(new RectD(1, 1, 2, 2), ObscureMode.Blur, 8, ArgbColor.Black),
            new StampAnnotation(new PointD(7, 8), StampSymbol.Star, Red, 40),
            new SpotlightAnnotation(new RectD(2, 3, 50, 40), ShapeKind.Ellipse, 0.5),
        ];

        var moved = annotations.Select(a => a.Offset(10, 20)).ToArray();

        Assert.Equal(new PointD(11, 21), ((StrokeAnnotation)moved[0]).Points[1]);
        Assert.Equal(new PointD(13, 24), ((TextAnnotation)moved[1]).Origin);
        Assert.Equal(new PointD(15, 25), ((StepAnnotation)moved[2]).Center);
        Assert.Equal(new RectD(11, 21, 2, 2), ((ObscureAnnotation)moved[3]).Bounds);
        Assert.Equal(new PointD(17, 28), ((StampAnnotation)moved[4]).Center);
        Assert.Equal(new RectD(12, 23, 50, 40), ((SpotlightAnnotation)moved[5]).Bounds);
        Assert.All(moved.Zip(annotations), pair => Assert.Equal(pair.Second.Id, pair.First.Id));
    }

    [Fact]
    public void Offset_KeepsTextFontAndLineStyles()
    {
        var text = new TextAnnotation(new PointD(0, 0), "hi", Red, 20, Bold: false, TextStyle.Outline) { FontFamily = "Georgia", Italic = true };
        var arrow = new LineAnnotation(new PointD(0, 0), new PointD(5, 5), Red, 3, LineKind.Arrow) { Dashed = true, DoubleHeaded = true };

        var movedText = text.Offset(1, 1);
        var movedArrow = arrow.Offset(1, 1);

        Assert.Equal("Georgia", movedText.FontFamily);
        Assert.True(movedText.Italic);
        Assert.Equal(TextStyle.Outline, movedText.Style);
        Assert.False(movedText.HasBackground);
        Assert.True(movedArrow.Dashed);
        Assert.True(movedArrow.DoubleHeaded);
        Assert.True((text with { Style = TextStyle.Label }).HasBackground);
    }
}

public sealed class EditorToolSetTests
{
    [Fact]
    public void With_AddsAndRemoves_WithoutChangingTheOriginal()
    {
        var empty = EditorToolSet.Empty;

        var withCrop = empty.With(EditorTool.Crop, true);
        var withoutCrop = withCrop.With(EditorTool.Crop, false);

        Assert.True(empty.IsEmpty);
        Assert.True(withCrop.Contains(EditorTool.Crop));
        Assert.False(withCrop.Contains(EditorTool.Pen));
        Assert.Equal(1, withCrop.Count);
        Assert.Equal(EditorToolSet.Empty, withoutCrop);
    }

    [Fact]
    public void Sets_HaveValueEquality_AndListToolsInToolbarOrder()
    {
        var first = EditorToolSet.Of(EditorTool.Eraser, EditorTool.Pen, EditorTool.Pen);
        var second = EditorToolSet.Of(EditorTool.Pen, EditorTool.Eraser);

        Assert.Equal(first, second);
        Assert.Equal([EditorTool.Pen, EditorTool.Eraser], first.Tools);
        Assert.Equal("Pen, Eraser", first.ToString());
    }

    [Fact]
    public void FromNames_IsCaseInsensitive_AndSkipsUnknownNames()
    {
        var set = EditorToolSet.FromNames(["stamp", "SPOTLIGHT", "Lasso", null, "99"]);

        Assert.Equal(EditorToolSet.Of(EditorTool.Stamp, EditorTool.Spotlight), set);
        Assert.Equal(EditorToolSet.Empty, EditorToolSet.FromNames(null));
    }

    [Fact]
    public void UndefinedTools_AreNeverAdded()
    {
        var set = EditorToolSet.Empty.With((EditorTool)200, true);

        Assert.True(set.IsEmpty);
        Assert.False(set.Contains((EditorTool)200));
    }
}

public sealed class ArgbColorTests
{
    [Theory]
    [InlineData("#FF453A", 255, 255, 69, 58)]
    [InlineData("ff453a", 255, 255, 69, 58)]
    [InlineData("#800A84FF", 128, 10, 132, 255)]
    [InlineData("  #000000  ", 255, 0, 0, 0)]
    public void TryParse_ReadsRgbAndArgbHex(string text, byte a, byte r, byte g, byte b)
    {
        Assert.True(ArgbColor.TryParse(text, out var color));
        Assert.Equal(new ArgbColor(a, r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("#+12345")]
    [InlineData("red")]
    public void TryParse_RejectsAnythingElse(string? text)
    {
        Assert.False(ArgbColor.TryParse(text, out _));
    }

    [Fact]
    public void ToString_RoundTripsThroughTryParse()
    {
        var color = new ArgbColor(200, 1, 2, 3);

        Assert.True(ArgbColor.TryParse(color.ToString(), out var parsed));
        Assert.Equal(color, parsed);
    }
}

public sealed class HistoryTests
{
    [Fact]
    public void UndoAndRedo_WalkThroughStates()
    {
        var history = History<int>.Start(0).Push(1).Push(2);

        var undone = history.Undo().Undo();
        var redone = undone.Redo();

        Assert.Equal(0, undone.Present);
        Assert.False(undone.CanUndo);
        Assert.Equal(1, redone.Present);
        Assert.True(redone.CanRedo);
        Assert.Equal(2, history.Present); // the original history is unchanged
    }

    [Fact]
    public void Push_ClearsRedo()
    {
        var history = History<string>.Start("a").Push("b").Undo().Push("c");

        Assert.False(history.CanRedo);
        Assert.Equal("c", history.Present);
        Assert.Equal("a", history.Undo().Present);
    }

    [Fact]
    public void Push_DropsTheOldestState_BeyondCapacity()
    {
        var history = History<int>.Start(0, capacity: 2).Push(1).Push(2).Push(3);

        Assert.Equal(2, history.UndoCount);
        Assert.Equal(1, history.Undo().Undo().Present);
        Assert.Throws<ArgumentOutOfRangeException>(() => History<int>.Start(0, capacity: 0));
    }

    [Fact]
    public void ReplacePresent_KeepsOneUndoStep_AndClearsRedo()
    {
        var history = History<int>.Start(0).Push(1).ReplacePresent(2).ReplacePresent(3);

        Assert.Equal(3, history.Present);
        Assert.Equal(1, history.UndoCount);
        Assert.Equal(0, history.Undo().Present); // the whole run is undone at once
        Assert.False(History<int>.Start(0).Push(1).Undo().ReplacePresent(4).CanRedo);
    }

    [Fact]
    public void UndoAndRedo_AreNoOps_AtTheEnds()
    {
        var history = History<int>.Start(7);

        Assert.Same(history, history.Undo());
        Assert.Same(history, history.Redo());
    }
}

public sealed class ObscureRendererTests
{
    [Fact]
    public void ApplyAll_RedactsWithSolidColor_AndKeepsTheOriginal()
    {
        var image = TestImages.Document(120, 90);
        var redact = new ObscureAnnotation(new RectD(10.4, 20.6, 30, 15), ObscureMode.Redact, 0, ArgbColor.Black);
        var document = EditorDocument.Create(image).Add(redact);

        var flattened = ObscureRenderer.ApplyAll(document);

        var area = ObscureRenderer.TargetArea(redact, image);
        Assert.Equal(new PixelRect(10, 20, 31, 16), area);
        for (int y = area.Y; y < area.Bottom; y++)
        {
            for (int x = area.X; x < area.Right; x++)
            {
                Assert.Equal(TestImages.Opaque, flattened.GetPixel(x, y));
            }
        }

        Assert.Equal(image.GetPixel(0, 0), flattened.GetPixel(0, 0));
        Assert.NotSame(image, flattened);
        Assert.True(document.Image.ContentEquals(image));
    }

    [Fact]
    public void ApplyAll_BlursAndPixelatesOnlyTheirAreas()
    {
        var image = TestImages.Document(160, 120);
        var document = EditorDocument.Create(image)
            .Add(new ObscureAnnotation(new RectD(0, 0, 60, 60), ObscureMode.Blur, 6, ArgbColor.Black))
            .Add(new ObscureAnnotation(new RectD(80, 40, 60, 60), ObscureMode.Pixelate, 10, ArgbColor.Black));

        var flattened = ObscureRenderer.ApplyAll(document);

        Assert.False(flattened.Crop(new PixelRect(0, 0, 60, 60)).ContentEquals(image.Crop(new PixelRect(0, 0, 60, 60))));
        Assert.True(flattened.Crop(new PixelRect(60, 100, 20, 20)).ContentEquals(image.Crop(new PixelRect(60, 100, 20, 20))));
        Assert.Equal(flattened.GetPixel(80, 40), flattened.GetPixel(89, 49));
    }

    [Fact]
    public void RenderPatch_ReturnsNull_ForAreasOffTheImage()
    {
        var image = PixelBuffer.Solid(10, 10, 0);
        var outside = new ObscureAnnotation(new RectD(50, 50, 5, 5), ObscureMode.Blur, 4, ArgbColor.Black);

        Assert.Null(ObscureRenderer.RenderPatch(outside, image));
        Assert.Same(image, ObscureRenderer.ApplyAll(EditorDocument.Create(image).Add(outside)));
    }
}
