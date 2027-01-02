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

    /// <summary>
    /// The span from <paramref name="start"/> to <paramref name="end"/> along the scroll axis, cut where a sticky strip
    /// begins or ends, each piece with the move of its own rows (<see cref="OffsetAt"/>). A blur or a blacked-out box
    /// that reaches across a header's or footer's edge then still covers every row it covered; pieces that move alike
    /// stay one piece.
    /// </summary>
    public IReadOnlyList<PlacedSpan> Split(double start, double end)
    {
        if (end < start)
        {
            (start, end) = (end, start);
        }

        var cuts = new List<double> { start };
        foreach (double edge in StripEdges())
        {
            if (edge > start && edge < end && !cuts.Contains(edge))
            {
                cuts.Add(edge);
            }
        }

        cuts.Add(end);
        cuts.Sort();
        var pieces = new List<PlacedSpan>();
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            var (dx, dy) = OffsetAt((cuts[i] + cuts[i + 1]) / 2);
            if (pieces.Count > 0 && pieces[^1].Dx == dx && pieces[^1].Dy == dy)
            {
                pieces[^1] = pieces[^1] with { End = cuts[i + 1] };
            }
            else
            {
                pieces.Add(new PlacedSpan(cuts[i], cuts[i + 1], dx, dy));
            }
        }

        return pieces;
    }

    private IEnumerable<double> StripEdges()
    {
        if (HeaderLines > 0)
        {
            yield return 0;
            yield return HeaderLines;
        }

        if (FooterLines > 0)
        {
            yield return FrameLength - FooterLines;
            yield return FrameLength;
        }
    }
}

/// <summary>A piece of a span along the scroll axis of the first frame, and the move that takes it onto the composed screenshot.</summary>
public readonly record struct PlacedSpan(double Start, double End, int Dx, int Dy);
