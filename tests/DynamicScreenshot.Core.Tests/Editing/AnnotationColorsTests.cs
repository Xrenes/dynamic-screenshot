using System.Collections.Immutable;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Tests.Editing;

public sealed class AnnotationColorsTests
{
    private static readonly ArgbColor Red = ArgbColor.FromRgb(255, 0, 0);
    private static readonly ArgbColor Teal = ArgbColor.FromRgb(0, 128, 128);

    public static TheoryData<Annotation> ColoredMarks() =>
    [
        new StrokeAnnotation([new PointD(1, 1), new PointD(9, 9)], Red, 4, StrokeKind.Pen),
        new LineAnnotation(new PointD(0, 0), new PointD(20, 5), Red, 3, LineKind.Arrow),
        new ShapeAnnotation(new RectD(2, 2, 30, 20), Red, 3, ShapeKind.Ellipse, Filled: false),
        new TextAnnotation(new PointD(5, 5), "Note", Red, 18, Bold: false, TextStyle.Plain),
        new StepAnnotation(new PointD(10, 10), 3, Red, 28),
        new StampAnnotation(new PointD(10, 10), StampSymbol.Check, Red, 32),
        new ObscureAnnotation(new RectD(0, 0, 40, 10), ObscureMode.Redact, 0, Red),
    ];

    [Theory]
    [MemberData(nameof(ColoredMarks))]
    public void WithColor_ChangesOnlyTheColor(Annotation mark)
    {
        var recolored = AnnotationColors.WithColor(mark, Teal);

        Assert.NotNull(recolored);
        Assert.Equal(Teal, AnnotationColors.ColorOf(recolored));
        Assert.Equal(mark.Id, recolored.Id);
        Assert.Equal(mark, AnnotationColors.WithColor(recolored, AnnotationColors.ColorOf(mark)!.Value)); // nothing else changed
    }

    [Fact]
    public void WithColor_KeepsAHighlighterSeeThrough()
    {
        var marker = new StrokeAnnotation([new PointD(0, 0), new PointD(50, 0)], Red.WithAlpha(110), 16, StrokeKind.Highlighter);

        var recolored = (StrokeAnnotation)AnnotationColors.WithColor(marker, Teal)!;

        Assert.Equal(Teal.WithAlpha(110), recolored.Color);
    }

    [Fact]
    public void MarksWithoutAColor_AreLeftAlone()
    {
        var blur = new ObscureAnnotation(new RectD(0, 0, 40, 10), ObscureMode.Blur, 8, ArgbColor.Black);
        var spotlight = new SpotlightAnnotation(new RectD(0, 0, 40, 10), ShapeKind.Rectangle, 0.5);

        Assert.Null(AnnotationColors.ColorOf(blur));
        Assert.Null(AnnotationColors.WithColor(blur, Teal));
        Assert.Null(AnnotationColors.WithColor(spotlight, Teal));
    }

    [Fact]
    public void Recoloring_IsOneUndoStep()
    {
        var pen = new StrokeAnnotation([new PointD(1, 1), new PointD(9, 9)], Red, 4, StrokeKind.Pen);
        var history = History<EditorDocument>.Start(EditorDocument.Create(TestImages.Document(40, 40)).Add(pen));

        history = history.Push(history.Present.Replace(AnnotationColors.WithColor(pen, Teal)!));
        Assert.Equal(Teal, AnnotationColors.ColorOf(history.Present.Find(pen.Id)!));

        history = history.Undo();
        Assert.Equal(Red, AnnotationColors.ColorOf(history.Present.Find(pen.Id)!));
    }

    [Fact]
    public void CustomColors_AddGoesToTheEnd_WithoutDuplicates()
    {
        string list = CustomColors.Add(string.Empty, Teal);
        list = CustomColors.Add(list, Red);
        list = CustomColors.Add(list, Teal.WithAlpha(40)); // picked again: moves to the end, always opaque

        Assert.Equal("#FF0000,#008080", list);
        Assert.Equal([Red, Teal], CustomColors.Parse(list));
    }

    [Fact]
    public void CustomColors_KeepsTheNewest_AndIgnoresJunk()
    {
        string list = string.Empty;
        for (int i = 0; i < CustomColors.Max + 3; i++)
        {
            list = CustomColors.Add(list, ArgbColor.FromRgb((byte)i, 0, 0));
        }

        var kept = CustomColors.Parse(list);
        Assert.Equal(CustomColors.Max, kept.Count);
        Assert.Equal(ArgbColor.FromRgb((byte)(CustomColors.Max + 2), 0, 0), kept[^1]);
        Assert.Equal([Teal], CustomColors.Parse("nonsense, #008080 ,#12"));
    }
}
