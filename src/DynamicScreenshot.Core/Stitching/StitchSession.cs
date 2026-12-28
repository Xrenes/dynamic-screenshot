using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Stitching;

public enum StitchAxis
{
    Vertical,
    Horizontal,
}

public enum StitchUpdateKind
{
    Appended,
    Prepended,
    NoNewContent,
    NoMovement,
    Failed,
    LimitReached,
}

public sealed record StitchUpdate(
    StitchUpdateKind Kind,
    int Displacement,
    int LinesAdded,
    double Confidence,
    int OutputLength,
    string? Message)
{
    /// <summary>True when the frame was aligned (whether or not it revealed new content).</summary>
    public bool Aligned => Kind is StitchUpdateKind.Appended or StitchUpdateKind.Prepended or StitchUpdateKind.NoNewContent;
}

public sealed record StitchSessionOptions
{
    public static StitchSessionOptions Default { get; } = new();

    public AlignmentOptions Alignment { get; init; } = AlignmentOptions.Default;

    /// <summary>Hard cap on the output length along the scroll axis, to bound memory use.</summary>
    public int MaxOutputLines { get; init; } = 60_000;

    /// <summary>Trim narrow edge strips (scrollbars) that do not scroll with the content.</summary>
    public bool TrimUnstableEdges { get; init; } = true;
}

/// <summary>
/// Accumulates overlapping frames of a scrolling region into one long image.
/// Works in a "canonical" vertical space; horizontal sessions transpose frames on the way in and out.
/// Content is tracked in content coordinates, so the view may scroll forward, backward, or pause,
/// and only rows never seen before are added. Sticky header/footer rows are kept once.
/// Rows revealed a moment ago are taken again from the next frames while they are still in the lower half of the
/// view: pages that fade content in as it scrolls into view show it complete only after it has appeared.
/// </summary>
public sealed class StitchSession
{
    private readonly StitchSessionOptions _options;
    private readonly List<PixelBuffer> _below = [];
    private readonly List<PixelBuffer> _above = [];
    private PixelBuffer _reference;
    private int _referenceOffset;

    // The top-most and bottom-most frames seen, so a quick jump back across already-captured content (up a little,
    // then far down) still lines up when it no longer overlaps the last frame.
    private PixelBuffer _topFrame;
    private int _topOffset;
    private PixelBuffer _bottomFrame;
    private int _bottomOffset;
    private bool _initialized;
    private PixelBuffer? _headerPixels;
    private PixelBuffer? _footerPixels;
    private int _contentStart;
    private int _contentEnd;
    private int _contentLines;
    private int _belowLines;
    private int _leadingTrim;
    private int _trailingTrim;
    private int _firstHeaderLines;
    private int _firstFooterLines;

    public StitchSession(PixelBuffer firstFrame, StitchAxis axis, StitchSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(firstFrame);
        Axis = axis;
        _options = options ?? StitchSessionOptions.Default;

        var canonical = ToCanonical(firstFrame);
        FrameWidth = canonical.Width;
        FrameLength = canonical.Height;
        _reference = canonical;
        _topFrame = canonical;
        _bottomFrame = canonical;
        _below.Add(canonical);
        _contentEnd = canonical.Height;
        _contentLines = canonical.Height;
        LastMovingLength = canonical.Height;
        FramesProcessed = 1;
        FramesAccepted = 1;
    }

    public StitchAxis Axis { get; }

    /// <summary>Frame size across the scroll axis (canonical width).</summary>
    public int FrameWidth { get; }

    /// <summary>Frame size along the scroll axis (canonical height).</summary>
    public int FrameLength { get; }

    public int FramesProcessed { get; private set; }

    public int FramesAccepted { get; private set; }

    public bool HasScrolled => _initialized;

    /// <summary>Length of the part of the frame that actually scrolls (excludes sticky header/footer).</summary>
    public int LastMovingLength { get; private set; }

    /// <summary>The last frame that lined up (canonical: transposed for sideways captures).</summary>
    public PixelBuffer CurrentFrameCanonical => _reference;

    /// <summary>
    /// How far along the scroll axis <see cref="CurrentFrameCanonical"/> is from the first frame (positive: further
    /// down or right). A point drawn on the current view lands this much further along than on the first frame.
    /// </summary>
    public int CurrentOffset => _referenceOffset;

    /// <summary>How far content rows of the first frame moved in the output (rows added above, minus the header move).</summary>
    public int BodyShift => _initialized ? (_headerPixels?.Height ?? 0) - _contentStart : 0;

    /// <summary>Columns trimmed off the leading edge (scrollbar), which shift everything across the scroll axis.</summary>
    public int LeadingTrim => EffectiveTrim().Leading;

    /// <summary>Where the top (left) of the current view is in the output, along the scroll axis.</summary>
    public int CurrentOutputPosition => Math.Clamp(_referenceOffset + BodyShift, 0, Math.Max(0, OutputLength - 1));

    public int OutputLength => (_headerPixels?.Height ?? 0) + _contentLines + (_footerPixels?.Height ?? 0);

    public int OutputCrossLength
    {
        get
        {
            var (leading, trailing) = EffectiveTrim();
            return FrameWidth - leading - trailing;
        }
    }

    public int OutputWidth => Axis == StitchAxis.Vertical ? OutputCrossLength : OutputLength;

    public int OutputHeight => Axis == StitchAxis.Vertical ? OutputLength : OutputCrossLength;

    /// <summary>
    /// Where the first frame's pixels are in <see cref="Compose"/>'s output, so marks drawn on the area before
    /// scrolling can move with their content.
    /// </summary>
    public FramePlacement FirstFramePlacement
    {
        get
        {
            var (leading, _) = EffectiveTrim();
            if (!_initialized)
            {
                return FramePlacement.Identity(Axis, FrameLength) with { CrossShift = -leading };
            }

            int header = _headerPixels?.Height ?? 0;
            return new FramePlacement(
                Axis,
                FrameLength,
                _firstHeaderLines,
                _firstFooterLines,
                BodyShift: header - _contentStart,
                FooterShift: OutputLength - FrameLength,
                CrossShift: -leading);
        }
    }

    public StitchUpdate AddFrame(PixelBuffer frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        FramesProcessed++;

        var canonical = ToCanonical(frame);
        if (canonical.Width != FrameWidth || canonical.Height != FrameLength)
        {
            return Result(StitchUpdateKind.Failed, 0, 0, 0, "The capture area changed size.");
        }

        var alignment = FrameAligner.Align(_reference, canonical, _options.Alignment);
        int baseOffset = _referenceOffset;
        if (alignment.Outcome == AlignmentOutcome.Still)
        {
            return Result(StitchUpdateKind.NoMovement, 0, 0, 1, null);
        }

        if (alignment.Outcome == AlignmentOutcome.Failed && _initialized)
        {
            // Too far from the last frame: try the frames at the two ends of what has been captured.
            foreach (var (edge, edgeOffset) in new[] { (_bottomFrame, _bottomOffset), (_topFrame, _topOffset) })
            {
                if (ReferenceEquals(edge, _reference))
                {
                    continue;
                }

                var retry = FrameAligner.Align(edge, canonical, _options.Alignment);
                if (retry.Outcome == AlignmentOutcome.Still)
                {
                    _reference = canonical;
                    _referenceOffset = edgeOffset;
                    FramesAccepted++;
                    return Result(StitchUpdateKind.NoNewContent, edgeOffset - baseOffset, 0, 1, null);
                }

                if (retry.Outcome == AlignmentOutcome.Moved)
                {
                    alignment = retry;
                    baseOffset = edgeOffset;
                    break;
                }
            }
        }

        if (alignment.Outcome == AlignmentOutcome.Failed)
        {
            return Result(StitchUpdateKind.Failed, 0, 0, alignment.Confidence, alignment.Message);
        }

        int top = alignment.HeaderLines;
        int bottom = FrameLength - alignment.FooterLines;
        if (!_initialized)
        {
            Initialize(alignment.HeaderLines, alignment.FooterLines);
        }

        int offset = baseOffset + alignment.Displacement;
        var (kind, added) = Integrate(canonical, offset, top, bottom, alignment.FooterLines);
        if (kind == StitchUpdateKind.LimitReached)
        {
            return Result(kind, alignment.Displacement, 0, alignment.Confidence, "The screenshot reached its maximum length.");
        }

        _reference = canonical;
        _referenceOffset = offset;
        if (offset <= _topOffset)
        {
            _topFrame = canonical;
            _topOffset = offset;
        }

        if (offset >= _bottomOffset)
        {
            _bottomFrame = canonical;
            _bottomOffset = offset;
        }
        LastMovingLength = bottom - top;
        FramesAccepted++;
        if (_options.TrimUnstableEdges)
        {
            _leadingTrim = Math.Max(_leadingTrim, alignment.LeadingUnstableColumns);
            _trailingTrim = Math.Max(_trailingTrim, alignment.TrailingUnstableColumns);
        }

        return Result(kind, alignment.Displacement, added, alignment.Confidence, null);
    }

    public PixelBuffer Compose() => ComposeRange(0, OutputLength);

    /// <summary>Composes exactly what is between the marks. Also returns where the first frame ended up in it.</summary>
    public (PixelBuffer Image, FramePlacement Placement) ComposeBetween(CaptureMarks marks)
    {
        var whole = FirstFramePlacement;
        var (from, to) = marks.Within(BodyShift, OutputLength);
        if (to <= from || (from == 0 && to == OutputLength))
        {
            return (Compose(), whole);
        }

        var placement = whole with { BodyShift = whole.BodyShift - from, FooterShift = whole.FooterShift - from };
        return (ComposeRange(from, to - from), from == 0 ? placement : placement with { HeaderLines = 0 });
    }

    /// <summary>Composes only the last <paramref name="maxLines"/> lines (the growing edge), for previews.</summary>
    public PixelBuffer ComposeTail(int maxLines)
    {
        int length = Math.Clamp(maxLines, 1, OutputLength);
        return ComposeRange(OutputLength - length, length);
    }

    /// <summary>Composes the first <paramref name="maxLines"/> lines, for previews while scrolling backwards.</summary>
    public PixelBuffer ComposeHead(int maxLines) => ComposeRange(0, Math.Clamp(maxLines, 1, OutputLength));

    public PixelBuffer ComposeRange(int start, int count)
    {
        if (start < 0 || count <= 0 || start + count > OutputLength)
        {
            throw new ArgumentOutOfRangeException(nameof(start), $"Range {start}+{count} is outside the output length {OutputLength}.");
        }

        var slices = new List<PixelBuffer>();
        int position = 0;
        foreach (var part in OrderedParts())
        {
            int partStart = position;
            int partEnd = position + part.Height;
            position = partEnd;
            int from = Math.Max(start, partStart);
            int to = Math.Min(start + count, partEnd);
            if (to > from)
            {
                slices.Add(from == partStart && to == partEnd ? part : part.CropRows(from - partStart, to - from));
            }
        }

        var stacked = PixelBuffer.StackVertically(slices);
        var (leading, trailing) = EffectiveTrim();
        if (leading + trailing > 0)
        {
            stacked = stacked.Crop(new PixelRect(leading, 0, stacked.Width - leading - trailing, stacked.Height));
        }

        return FromCanonical(stacked);
    }

    private (StitchUpdateKind Kind, int Added) Integrate(PixelBuffer frame, int offset, int top, int bottom, int footerLines)
    {
        if (offset + bottom > _contentEnd)
        {
            int from = Math.Clamp(_contentEnd - offset, top, bottom);
            int count = bottom - from;
            if (OutputLength + count > _options.MaxOutputLines)
            {
                return (StitchUpdateKind.LimitReached, 0);
            }

            if (count > 0)
            {
                // The rows captured last were at the edge of the view a moment ago, where content that fades or
                // slides in on scrolling may not have finished appearing: take them again from this newer frame.
                int retake = Math.Min(from - top, Math.Min(FrameLength / 2, _belowLines));
                DropLastRows(retake);
                _below.Add(frame.CropRows(from - retake, count + retake));
                _belowLines += count + retake;
                _contentLines += count + retake;
            }

            _contentEnd = offset + bottom;
            _footerPixels = footerLines > 0 ? frame.CropRows(bottom, footerLines) : null;
            return (count > 0 ? StitchUpdateKind.Appended : StitchUpdateKind.NoNewContent, count);
        }

        if (offset + top < _contentStart)
        {
            int to = Math.Clamp(_contentStart - offset, top, bottom);
            int count = to - top;
            if (OutputLength + count > _options.MaxOutputLines)
            {
                return (StitchUpdateKind.LimitReached, 0);
            }

            if (count > 0)
            {
                _above.Add(frame.CropRows(top, count));
                _contentLines += count;
            }

            // The header band always comes from the top-most frame, mirroring the footer below.
            _contentStart = offset + top;
            _headerPixels = top > 0 ? frame.CropRows(0, top) : null;
            return (count > 0 ? StitchUpdateKind.Prepended : StitchUpdateKind.NoNewContent, count);
        }

        return (StitchUpdateKind.NoNewContent, 0);
    }

    /// <summary>On the first real movement, split the first frame into sticky header, content and footer.</summary>
    private void Initialize(int header, int footer)
    {
        var first = _reference;
        _below.Clear();
        _headerPixels = header > 0 ? first.CropRows(0, header) : null;
        _footerPixels = footer > 0 ? first.CropRows(FrameLength - footer, footer) : null;
        int body = FrameLength - header - footer;
        _below.Add(first.CropRows(header, body));
        _contentStart = header;
        _contentEnd = FrameLength - footer;
        _contentLines = body;
        _belowLines = body;
        _firstHeaderLines = header;
        _firstFooterLines = footer;
        _initialized = true;
    }

    /// <summary>Removes the last <paramref name="rows"/> captured rows below the first frame's start (to take them again).</summary>
    private void DropLastRows(int rows)
    {
        while (rows > 0 && _below.Count > 0)
        {
            var last = _below[^1];
            int drop = Math.Min(rows, last.Height);
            if (drop == last.Height)
            {
                _below.RemoveAt(_below.Count - 1);
            }
            else
            {
                _below[^1] = last.CropRows(0, last.Height - drop);
            }

            rows -= drop;
            _belowLines -= drop;
            _contentLines -= drop;
        }
    }

    private IEnumerable<PixelBuffer> OrderedParts()
    {
        if (_headerPixels is not null)
        {
            yield return _headerPixels;
        }

        for (int i = _above.Count - 1; i >= 0; i--)
        {
            yield return _above[i];
        }

        foreach (var part in _below)
        {
            yield return part;
        }

        if (_footerPixels is not null)
        {
            yield return _footerPixels;
        }
    }

    private (int Leading, int Trailing) EffectiveTrim()
    {
        const int MinimumRemaining = 16;
        if (!_options.TrimUnstableEdges || FrameWidth - _leadingTrim - _trailingTrim < MinimumRemaining)
        {
            return (0, 0);
        }

        return (_leadingTrim, _trailingTrim);
    }

    private StitchUpdate Result(StitchUpdateKind kind, int displacement, int added, double confidence, string? message) =>
        new(kind, displacement, added, confidence, OutputLength, message);

    private PixelBuffer ToCanonical(PixelBuffer frame) => Axis == StitchAxis.Vertical ? frame : frame.Transpose();

    private PixelBuffer FromCanonical(PixelBuffer canonical) => Axis == StitchAxis.Vertical ? canonical : canonical.Transpose();
}
