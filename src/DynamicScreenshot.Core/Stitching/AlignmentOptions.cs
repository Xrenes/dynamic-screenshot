namespace DynamicScreenshot.Core.Stitching;

/// <summary>Tuning knobs for <see cref="FrameAligner"/>. Defaults are tuned for screen content.</summary>
public sealed record AlignmentOptions
{
    public static AlignmentOptions Default { get; } = new();

    /// <summary>Approximate width of each vertical band whose rows are hashed independently.</summary>
    public int TargetBandWidth { get; init; } = 48;

    public int MaxBands { get; init; } = 16;

    /// <summary>Minimum number of matching cells that must agree on the winning displacement.</summary>
    public int MinSupport { get; init; } = 10;

    /// <summary>Minimum share of informative overlapping cells that must match at the winning displacement.</summary>
    public double MinMatchRatio { get; init; } = 0.6;

    /// <summary>
    /// Alignment is refused as ambiguous when another candidate offset matches its overlap within this
    /// share of the winner's completeness (truly periodic content), so a guess is never stitched in.
    /// </summary>
    public double AmbiguityGap { get; init; } = 0.03;

    /// <summary>Cells whose content repeats more often than this are ignored as uninformative.</summary>
    public int MaxHashOccurrences { get; init; } = 4;

    /// <summary>A band is considered static (not scrolling) when this share of its rows is unchanged.</summary>
    public double StaticBandFraction { get; init; } = 0.97;

    public int MinOverlapLines { get; init; } = 12;

    /// <summary>Widest edge strip (e.g. a scrollbar) that may be trimmed from the output.</summary>
    public int MaxEdgeStrip { get; init; } = 32;
}
