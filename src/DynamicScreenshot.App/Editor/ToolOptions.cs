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

/// <summary>How a new editor starts: the options and the tool carried over from the capture overlay.</summary>
internal sealed record EditorStart(ToolOptions Options, EditorTool Tool);

/// <summary>The range a thickness or size slider covers, and how much one mouse-wheel notch changes it.</summary>
internal readonly record struct SizeRange(double Minimum, double Maximum, double Step)
{
    public double Clamp(double value) => Math.Clamp(Math.Round(value), Minimum, Maximum);
}

/// <summary>The thickness and size ranges shared by the option panels and the mouse wheel.</summary>
internal static class ToolSizes
{
    public static readonly SizeRange Pen = new(1, 24, 1);
    public static readonly SizeRange Highlighter = new(6, 48, 2);
    public static readonly SizeRange Arrow = new(1, 24, 1);
    public static readonly SizeRange Shape = new(1, 24, 1);
    public static readonly SizeRange Text = new(10, 96, 2);
    public static readonly SizeRange Step = new(18, 72, 2);
    public static readonly SizeRange Stamp = new(20, 120, 4);
    public static readonly SizeRange Blur = new(2, 40, 2);

    /// <summary>One wheel notch (or several) up or down from <paramref name="value"/>, within the range.</summary>
    public static double Grow(SizeRange range, double value, int notches) => range.Clamp(value + (range.Step * notches));

    /// <summary>
    /// A drawn mark made thicker or bigger (positive notches) or the opposite, within its tool's range; null for marks
    /// without a size (redaction, spotlights).
    /// </summary>
    public static Annotation? Resize(Annotation mark, int notches) => mark switch
    {
        StrokeAnnotation stroke => stroke with { Thickness = Grow(stroke.Kind == StrokeKind.Pen ? Pen : Highlighter, stroke.Thickness, notches) },
        LineAnnotation line => line with { Thickness = Grow(line.Kind == LineKind.Arrow ? Arrow : Shape, line.Thickness, notches) },
        ShapeAnnotation shape => shape with { Thickness = Grow(Shape, shape.Thickness, notches) },
        TextAnnotation text => text with { FontSize = Grow(Text, text.FontSize, notches) },
        StepAnnotation step => step with { Diameter = Grow(Step, step.Diameter, notches) },
        StampAnnotation stamp => stamp with { Size = Grow(Stamp, stamp.Size, notches) },
        ObscureAnnotation { Mode: not ObscureMode.Redact } obscure => obscure with { Strength = (int)Grow(Blur, obscure.Strength, notches) },
        _ => null,
    };

    /// <summary>The thickness or size <see cref="Resize"/> changes, or null for marks without one.</summary>
    public static double? SizeOf(Annotation mark) => mark switch
    {
        StrokeAnnotation stroke => stroke.Thickness,
        LineAnnotation line => line.Thickness,
        ShapeAnnotation shape => shape.Thickness,
        TextAnnotation text => text.FontSize,
        StepAnnotation step => step.Diameter,
        StampAnnotation stamp => stamp.Size,
        ObscureAnnotation { Mode: not ObscureMode.Redact } obscure => obscure.Strength,
        _ => null,
    };

    /// <summary>What a mark is called next to its size ("Arrow · 6 px").</summary>
    public static string NameOf(Annotation mark) => mark switch
    {
        StrokeAnnotation { Kind: StrokeKind.Highlighter } => "Marker",
        StrokeAnnotation => "Pen",
        LineAnnotation { Kind: LineKind.Arrow } => "Arrow",
        LineAnnotation => "Line",
        ShapeAnnotation { Kind: ShapeKind.Ellipse } => "Ellipse",
        ShapeAnnotation => "Rectangle",
        TextAnnotation => "Text",
        StepAnnotation => "Step",
        StampAnnotation => "Sticker",
        ObscureAnnotation { Mode: ObscureMode.Redact } => "Redaction",
        ObscureAnnotation => "Blur",
        _ => "Mark",
    };

    /// <summary>A size as shown next to the mouse: blur strength is a plain number, everything else is in pixels.</summary>
    public static string Describe(string name, double size, bool isBlur) =>
        isBlur ? $"{name} · {size:0}" : $"{name} · {size:0} px";
}

/// <summary>Per-tool styling used for new annotations. Immutable; the editor swaps in updated copies.</summary>
internal sealed record ToolOptions
{
    public ArgbColor PenColor { get; init; } = Palette.Red;

    public double PenThickness { get; init; } = 6;

    public ArgbColor HighlighterColor { get; init; } = Palette.Yellow;

    public double HighlighterThickness { get; init; } = 20;

    public ArgbColor ArrowColor { get; init; } = Palette.Red;

    public double ArrowThickness { get; init; } = 6;

    public bool ArrowDoubleHeaded { get; init; }

    public bool ArrowDashed { get; init; }

    public ArgbColor ShapeColor { get; init; } = Palette.Red;

    public double ShapeThickness { get; init; } = 5;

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

    /// <summary>One color for the pen, line and shapes, arrow, text and steps (Lightshot's single color).</summary>
    public ToolOptions WithColor(ArgbColor color) => this with
    {
        PenColor = color,
        ArrowColor = color,
        ShapeColor = color,
        TextColor = color,
        StepColor = color,
    };

    /// <summary>The color the tool draws with (the pen's for tools without a color of their own).</summary>
    public ArgbColor ColorFor(EditorTool tool) => tool switch
    {
        EditorTool.Highlighter => HighlighterColor,
        EditorTool.Arrow => ArrowColor,
        EditorTool.Shape => ShapeColor,
        EditorTool.Text => TextColor,
        EditorTool.Step => StepColor,
        EditorTool.Stamp => StampColor,
        EditorTool.Redact => RedactColor,
        _ => PenColor,
    };

    /// <summary>
    /// Makes the tool's line thicker or its size bigger (positive notches) or the opposite, within the ranges the
    /// option panels use. Tools without a size are returned unchanged.
    /// </summary>
    public ToolOptions Resized(EditorTool tool, int notches) => tool switch
    {
        EditorTool.Pen => this with { PenThickness = Grow(ToolSizes.Pen, PenThickness, notches) },
        EditorTool.Highlighter => this with { HighlighterThickness = Grow(ToolSizes.Highlighter, HighlighterThickness, notches) },
        EditorTool.Arrow => this with { ArrowThickness = Grow(ToolSizes.Arrow, ArrowThickness, notches) },
        EditorTool.Shape => this with { ShapeThickness = Grow(ToolSizes.Shape, ShapeThickness, notches) },
        EditorTool.Text => this with { FontSize = Grow(ToolSizes.Text, FontSize, notches) },
        EditorTool.Step => this with { StepSize = Grow(ToolSizes.Step, StepSize, notches) },
        EditorTool.Stamp => this with { StampSize = Grow(ToolSizes.Stamp, StampSize, notches) },
        EditorTool.Blur => this with { BlurStrength = (int)Grow(ToolSizes.Blur, BlurStrength, notches) },
        _ => this,
    };

    /// <summary>The thickness or size <see cref="Resized"/> changes, or null for tools without one.</summary>
    public double? SizeOf(EditorTool tool) => tool switch
    {
        EditorTool.Pen => PenThickness,
        EditorTool.Highlighter => HighlighterThickness,
        EditorTool.Arrow => ArrowThickness,
        EditorTool.Shape => ShapeThickness,
        EditorTool.Text => FontSize,
        EditorTool.Step => StepSize,
        EditorTool.Stamp => StampSize,
        EditorTool.Blur => BlurStrength,
        _ => null,
    };

    private static double Grow(SizeRange range, double value, int notches) => ToolSizes.Grow(range, value, notches);
}
