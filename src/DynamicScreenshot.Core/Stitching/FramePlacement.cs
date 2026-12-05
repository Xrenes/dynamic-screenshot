namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Where the first frame of a scrolling capture (the area as it looked when scrolling started) ended up in the
/// composed screenshot. Content rows moved by <see cref="BodyShift"/> (rows added above them when scrolling up or
/// left); a sticky header stays at the top and a sticky footer goes to the bottom; trimmed scrollbar columns shift
/// everything across the scroll axis by <see cref="CrossShift"/>.
/// </summary>
/// <param name="FrameLength">The first frame's size along the scroll axis.</param>
/// <param name="HeaderLines">Rows (columns, sideways) at the start of the first frame that stayed put while scrolling.</param>
/// <param name="FooterLines">Rows at the end of the first frame that stayed put while scrolling.</param>
public sealed record FramePlacement(StitchAxis Axis, int FrameLength, int HeaderLines, int FooterLines, int BodyShift, int FooterShift, int CrossShift)
{
    public static FramePlacement Identity(StitchAxis axis, int frameLength) => new(axis, frameLength, 0, 0, 0, 0, 0);

    /// <summary>
    /// The move (in pixels) that takes a point of the first frame onto the composed screenshot.
    /// <paramref name="along"/> is the point's position along the scroll axis (y for vertical captures, x sideways).
    /// </summary>
    public (int Dx, int Dy) OffsetAt(double along)
    {
        // Only points inside the sticky strips belong to them; a mark that scrolled out past the frame's edge (drawn
        // further up or down the page) is content.
        int shift = HeaderLines > 0 && along >= 0 && along < HeaderLines
            ? 0
            : FooterLines > 0 && along >= FrameLength - FooterLines && along < FrameLength
                ? FooterShift
                : BodyShift;
        return Axis == StitchAxis.Vertical ? (CrossShift, shift) : (shift, CrossShift);
    }
}
