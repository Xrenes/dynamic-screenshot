namespace DynamicScreenshot.Core.Stitching;

public enum AlignmentOutcome
{
    /// <summary>The content moved and the new frame was aligned with confidence.</summary>
    Moved,

    /// <summary>The content did not move between the two frames.</summary>
    Still,

    /// <summary>The frames differ but could not be aligned reliably.</summary>
    Failed,
}

/// <summary>
/// Result of comparing two consecutive frames along the scroll axis.
/// <see cref="Displacement"/> is positive when content moved up (i.e. the view scrolled further down):
/// row <c>r</c> of the current frame shows what row <c>r + Displacement</c> showed in the previous frame.
/// </summary>
public sealed record AlignmentResult(
    AlignmentOutcome Outcome,
    int Displacement,
    double Confidence,
    int HeaderLines,
    int FooterLines,
    int LeadingUnstableColumns,
    int TrailingUnstableColumns,
    string? Message)
{
    public static AlignmentResult Still(int headerLines, int footerLines) =>
        new(AlignmentOutcome.Still, 0, 1, headerLines, footerLines, 0, 0, null);

    public static AlignmentResult Failure(string message, double confidence = 0) =>
        new(AlignmentOutcome.Failed, 0, confidence, 0, 0, 0, 0, message);
}
