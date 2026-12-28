using System.Globalization;

namespace DynamicScreenshot.Core.Editing;

/// <summary>Reading and changing the color of a mark that is already drawn (Select, then pick a color).</summary>
public static class AnnotationColors
{
    /// <summary>The mark's color, or null for marks without one (blur, pixelate, spotlight).</summary>
    public static ArgbColor? ColorOf(Annotation annotation) => annotation switch
    {
        StrokeAnnotation stroke => stroke.Color,
        LineAnnotation line => line.Color,
        ShapeAnnotation shape => shape.Color,
        TextAnnotation text => text.Color,
        StepAnnotation step => step.Color,
        StampAnnotation stamp => stamp.Color,
        ObscureAnnotation { Mode: ObscureMode.Redact } redact => redact.FillColor,
        _ => null,
    };

    /// <summary>
    /// The same mark (same id, place and size) in another color, or null when it has no color. A highlighter keeps its
    /// see-through strength, so the text under it stays readable.
    /// </summary>
    public static Annotation? WithColor(Annotation annotation, ArgbColor color) => annotation switch
    {
        StrokeAnnotation { Kind: StrokeKind.Highlighter } marker => marker with { Color = color.WithAlpha(marker.Color.A) },
        StrokeAnnotation stroke => stroke with { Color = color },
        LineAnnotation line => line with { Color = color },
        ShapeAnnotation shape => shape with { Color = color },
        TextAnnotation text => text with { Color = color },
        StepAnnotation step => step with { Color = color },
        StampAnnotation stamp => stamp with { Color = color },
        ObscureAnnotation { Mode: ObscureMode.Redact } redact => redact with { FillColor = color.WithAlpha(255) },
        _ => null,
    };
}

/// <summary>
/// The colors the user picked with the color picker, kept after the standard ones. Stored in settings as text
/// ("#1E90FF,#FFAA00"), oldest first; the newest pick goes to the end.
/// </summary>
public static class CustomColors
{
    /// <summary>The most kept; the oldest drops off when one more is picked.</summary>
    public const int Max = 10;

    public static IReadOnlyList<ArgbColor> Parse(string? text)
    {
        var colors = new List<ArgbColor>();
        foreach (string part in (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (ArgbColor.TryParse(part, out var color) && !colors.Contains(color.WithAlpha(255)))
            {
                colors.Add(color.WithAlpha(255));
            }
        }

        return colors.Count > Max ? colors.GetRange(colors.Count - Max, Max) : colors;
    }

    public static string Format(IEnumerable<ArgbColor> colors) =>
        string.Join(',', colors.Select(c => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}")));

    /// <summary>Adds a pick at the end (moving it there if it was already kept).</summary>
    public static string Add(string? text, ArgbColor color)
    {
        var opaque = color.WithAlpha(255);
        var colors = Parse(text).Where(c => c != opaque).Append(opaque).ToList();
        return Format(colors.Count > Max ? colors.GetRange(colors.Count - Max, Max) : colors);
    }

    /// <summary>The same list, cleaned up (for settings files edited by hand).</summary>
    public static string Normalize(string? text) => Format(Parse(text));
}
