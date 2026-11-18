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
    public override ShapeAnnotation Offset(double dx, double dy) => this with { Bounds = Bounds.Offset(dx, dy) };
}

/// <summary>New text placed over the screenshot (not recognition of existing text).</summary>
public sealed record TextAnnotation(PointD Origin, string Text, ArgbColor Color, double FontSize, bool Bold, bool HasBackground) : Annotation
{
    public override TextAnnotation Offset(double dx, double dy) => this with { Origin = Origin.Offset(dx, dy) };
}

/// <summary>A numbered step marker (1, 2, 3…).</summary>
public sealed record StepAnnotation(PointD Center, int Number, ArgbColor Color, double Diameter) : Annotation
{
    public override StepAnnotation Offset(double dx, double dy) => this with { Center = Center.Offset(dx, dy) };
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
