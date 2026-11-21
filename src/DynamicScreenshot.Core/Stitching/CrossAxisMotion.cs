using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Notices content that moved along the other axis than the capture: a sideways capture whose page scrolled down
/// (Shift + wheel does that in many apps), or the reverse. Such a frame can't be stitched; the scroll should be undone.
/// </summary>
public static class CrossAxisMotion
{
    /// <summary>The same content shifted lines up almost perfectly; a weaker match (repetitive rows) isn't evidence.</summary>
    public const double MinConfidence = 0.9;

    public static bool Moved(PixelBuffer previous, PixelBuffer current, StitchAxis axis)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        // The aligner measures up-and-down movement; sideways movement shows up as that once the frames are transposed.
        var (before, after) = axis == StitchAxis.Horizontal
            ? (previous, current)
            : (previous.Transpose(), current.Transpose());
        var result = FrameAligner.Align(before, after);
        return result.Outcome == AlignmentOutcome.Moved && result.Displacement != 0 && result.Confidence >= MinConfidence;
    }
}
