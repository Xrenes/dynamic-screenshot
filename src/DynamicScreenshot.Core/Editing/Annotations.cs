using System.Collections.Immutable;

namespace DynamicScreenshot.Core.Editing;

/// <summary>
/// Base type of every editor annotation. Annotations are immutable and stored in image pixel coordinates;
/// they stay separate from the screenshot pixels until export flattens them.
/// </summary>
public abstract record Annotation
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public abstract Annotation Offset(double dx, double dy);
}

public enum StrokeKind
{
    Pen,
    Highlighter,
}

public sealed record StrokeAnnotation(ImmutableArray<PointD> Points, ArgbColor Color, double Thickness, StrokeKind Kind) : Annotation
{
    public override StrokeAnnotation Offset(double dx, double dy) =>
        this with { Points = Points.Select(p => p.Offset(dx, dy)).ToImmutableArray() };
}

public enum LineKind
{
    Line,
    Arrow,
}

public sealed record LineAnnotation(PointD Start, PointD End, ArgbColor Color, double Thickness, LineKind Kind) : Annotation
{
    public bool Dashed { get; init; }

    /// <summary>Arrows only: draw a head at the start as well as the end.</summary>
    public bool DoubleHeaded { get; init; }

    public override LineAnnotation Offset(double dx, double dy) =>
        this with { Start = Start.Offset(dx, dy), End = End.Offset(dx, dy) };
}

public enum ShapeKind
{
    Rectangle,
    Ellipse,
}

public sealed record ShapeAnnotation(RectD Bounds, ArgbColor Color, double Thickness, ShapeKind Kind, bool Filled) : Annotation
{
    public bool Dashed { get; init; }

    public override ShapeAnnotation Offset(double dx, double dy) => this with { Bounds = Bounds.Offset(dx, dy) };
}

/// <summary>How text stands out from the screenshot behind it.</summary>
public enum TextStyle
{
    /// <summary>Colored text with a soft contrasting halo.</summary>
    Plain,

    /// <summary>Contrasting text on a rounded label in the chosen color.</summary>
    Label,

    /// <summary>Colored text with a bold contrasting outline.</summary>
    Outline,

    /// <summary>Colored text with a soft drop shadow.</summary>
    Shadow,
}

/// <summary>New text placed over the screenshot (not recognition of existing text).</summary>
public sealed record TextAnnotation(PointD Origin, string Text, ArgbColor Color, double FontSize, bool Bold, TextStyle Style) : Annotation
{
    public const string DefaultFont = "Segoe UI";

    public string FontFamily { get; init; } = DefaultFont;

    public bool Italic { get; init; }

    public bool HasBackground => Style == TextStyle.Label;

    public override TextAnnotation Offset(double dx, double dy) => this with { Origin = Origin.Offset(dx, dy) };
}

/// <summary>A numbered step marker (1, 2, 3…).</summary>
public sealed record StepAnnotation(PointD Center, int Number, ArgbColor Color, double Diameter) : Annotation
{
    public override StepAnnotation Offset(double dx, double dy) => this with { Center = Center.Offset(dx, dy) };
}

/// <summary>The symbols available as stickers.</summary>
public enum StampSymbol
{
    Check,
    Cross,
    Exclamation,
    Question,
    Star,
    Heart,
    ThumbsUp,
    ThumbsDown,
    Idea,
    Flag,
    Pin,
    Smile,
}

/// <summary>A round sticker with a symbol (check, cross, star, …).</summary>
public sealed record StampAnnotation(PointD Center, StampSymbol Symbol, ArgbColor Color, double Size) : Annotation
{
    public override StampAnnotation Offset(double dx, double dy) => this with { Center = Center.Offset(dx, dy) };
}

/// <summary>
/// Keeps an area bright and dims everything else. Several spotlights combine into one dimmed layer
/// with several bright areas; <see cref="Dim"/> is the darkening (0..1) outside them.
/// </summary>
public sealed record SpotlightAnnotation(RectD Bounds, ShapeKind Shape, double Dim) : Annotation
{
    public const double MinDim = 0.15;
    public const double MaxDim = 0.9;

    public override SpotlightAnnotation Offset(double dx, double dy) => this with { Bounds = Bounds.Offset(dx, dy) };
}

public enum ObscureMode
{
    Blur,
    Pixelate,
    Redact,
}

/// <summary>Blur, pixelate or solid redaction of an area. On export the original pixels are replaced.</summary>
public sealed record ObscureAnnotation(RectD Bounds, ObscureMode Mode, int Strength, ArgbColor FillColor) : Annotation
{
    public override ObscureAnnotation Offset(double dx, double dy) => this with { Bounds = Bounds.Offset(dx, dy) };
}
