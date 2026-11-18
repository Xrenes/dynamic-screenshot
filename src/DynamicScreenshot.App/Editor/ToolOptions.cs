using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

internal enum EditorTool
{
    Select,
    Crop,
    Pen,
    Highlighter,
    Arrow,
    Shape,
    Text,
    Step,
    Blur,
    Redact,
    Eraser,
}

internal enum ShapeChoice
{
    Rectangle,
    Ellipse,
    Line,
}

internal static class Palette
{
    public static readonly ArgbColor Red = ArgbColor.FromRgb(255, 69, 58);
    public static readonly ArgbColor Orange = ArgbColor.FromRgb(255, 159, 10);
    public static readonly ArgbColor Yellow = ArgbColor.FromRgb(255, 214, 10);
    public static readonly ArgbColor Green = ArgbColor.FromRgb(48, 209, 88);
    public static readonly ArgbColor Blue = ArgbColor.FromRgb(10, 132, 255);
    public static readonly ArgbColor Purple = ArgbColor.FromRgb(191, 90, 242);
    public static readonly ArgbColor Pink = ArgbColor.FromRgb(255, 105, 180);
    public static readonly ArgbColor White = ArgbColor.White;
    public static readonly ArgbColor Black = ArgbColor.FromRgb(20, 20, 22);
    public static readonly ArgbColor Gray = ArgbColor.FromRgb(142, 142, 147);

    public static IReadOnlyList<ArgbColor> Markup { get; } = [Red, Orange, Yellow, Green, Blue, Purple, White, Black];

    public static IReadOnlyList<ArgbColor> Highlight { get; } = [Yellow, Green, Blue, Orange, Pink];

    public static IReadOnlyList<ArgbColor> Redaction { get; } = [Black, White, Gray];
}

/// <summary>Per-tool styling used for new annotations. Immutable; the editor swaps in updated copies.</summary>
internal sealed record ToolOptions
{
    public ArgbColor PenColor { get; init; } = Palette.Red;

    public double PenThickness { get; init; } = 4;

    public ArgbColor HighlighterColor { get; init; } = Palette.Yellow;

    public double HighlighterThickness { get; init; } = 20;

    public ArgbColor ArrowColor { get; init; } = Palette.Red;

    public double ArrowThickness { get; init; } = 4;

    public ArgbColor ShapeColor { get; init; } = Palette.Red;

    public double ShapeThickness { get; init; } = 3;

    public ShapeChoice Shape { get; init; } = ShapeChoice.Rectangle;

    public bool ShapeFilled { get; init; }

    public ArgbColor TextColor { get; init; } = Palette.Red;

    public double FontSize { get; init; } = 22;

    public bool TextBold { get; init; } = true;

    public bool TextBackground { get; init; }

    public ArgbColor StepColor { get; init; } = Palette.Red;

    public double StepSize { get; init; } = 30;

    public ObscureMode BlurMode { get; init; } = ObscureMode.Blur;

    public int BlurStrength { get; init; } = 10;

    public ArgbColor RedactColor { get; init; } = Palette.Black;
}
