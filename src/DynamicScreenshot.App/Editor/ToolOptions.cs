using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Editor;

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
    public static readonly ArgbColor Teal = ArgbColor.FromRgb(64, 200, 224);
    public static readonly ArgbColor Blue = ArgbColor.FromRgb(10, 132, 255);
    public static readonly ArgbColor Purple = ArgbColor.FromRgb(191, 90, 242);
    public static readonly ArgbColor Pink = ArgbColor.FromRgb(255, 105, 180);
    public static readonly ArgbColor White = ArgbColor.White;
    public static readonly ArgbColor Black = ArgbColor.FromRgb(20, 20, 22);
    public static readonly ArgbColor Gray = ArgbColor.FromRgb(142, 142, 147);

    public static IReadOnlyList<ArgbColor> Markup { get; } = [Red, Orange, Yellow, Green, Blue, Purple, White, Black];

    public static IReadOnlyList<ArgbColor> Stickers { get; } = [Red, Orange, Yellow, Green, Teal, Blue, Purple, Pink, Black];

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

    public bool ArrowDoubleHeaded { get; init; }

    public bool ArrowDashed { get; init; }

    public ArgbColor ShapeColor { get; init; } = Palette.Red;

    public double ShapeThickness { get; init; } = 3;

    public ShapeChoice Shape { get; init; } = ShapeChoice.Rectangle;

    public bool ShapeFilled { get; init; }

    public bool ShapeDashed { get; init; }

    public ArgbColor TextColor { get; init; } = Palette.Red;

    public double FontSize { get; init; } = 22;

    public string TextFont { get; init; } = TextAnnotation.DefaultFont;

    public bool TextBold { get; init; } = true;

    public bool TextItalic { get; init; }

    public TextStyle TextStyle { get; init; } = TextStyle.Plain;

    public ArgbColor StepColor { get; init; } = Palette.Red;

    public double StepSize { get; init; } = 30;

    public StampSymbol StampSymbol { get; init; } = StampSymbol.Check;

    public ArgbColor StampColor { get; init; } = Palette.Green;

    public double StampSize { get; init; } = 40;

    public ShapeKind SpotlightShape { get; init; } = ShapeKind.Rectangle;

    public double SpotlightDim { get; init; } = 0.55;

    public ObscureMode BlurMode { get; init; } = ObscureMode.Blur;

    public int BlurStrength { get; init; } = 10;

    public ArgbColor RedactColor { get; init; } = Palette.Black;

    /// <summary>Options for a new editor: the defaults chosen in Settings.</summary>
    public static ToolOptions FromSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new ToolOptions().WithColor(settings.AnnotationColor) with
        {
            TextFont = settings.TextFont,
            FontSize = settings.TextSize,
            TextStyle = settings.TextStyle,
        };
    }

    /// <summary>
    /// Applies only the defaults that changed in Settings, so choices made in this editor's flyouts
    /// for anything else are kept.
    /// </summary>
    public ToolOptions WithChangedDefaults(AppSettings previous, AppSettings current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var options = previous.AnnotationColor != current.AnnotationColor ? WithColor(current.AnnotationColor) : this;
        return options with
        {
            TextFont = previous.TextFont != current.TextFont ? current.TextFont : options.TextFont,
            FontSize = previous.TextSize != current.TextSize ? current.TextSize : options.FontSize,
            TextStyle = previous.TextStyle != current.TextStyle ? current.TextStyle : options.TextStyle,
        };
    }

    private ToolOptions WithColor(ArgbColor color) => this with
    {
        PenColor = color,
        ArrowColor = color,
        ShapeColor = color,
        TextColor = color,
        StepColor = color,
    };
}
