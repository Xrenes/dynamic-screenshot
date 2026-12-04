using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Measures how far content moved vertically between two equally sized frames.
/// Each frame is split into bands and every (row, band) cell is hashed; cells of the new frame
/// vote for the displacement at which an identical cell appears in the previous frame.
/// Static header/footer rows (sticky toolbars) and static bands (sidebars) are excluded,
/// and the winner must be unambiguous, so questionable frames are rejected instead of corrupting output.
/// Horizontal scrolling is handled by transposing frames before alignment.
/// </summary>
public static class FrameAligner
{
    public static AlignmentResult Align(PixelBuffer previous, PixelBuffer current, AlignmentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        options ??= AlignmentOptions.Default;

        if (previous.Width != current.Width || previous.Height != current.Height)
        {
            return AlignmentResult.Failure("The capture area changed size.");
        }

        if (previous.Pixels.SequenceEqual(current.Pixels))
        {
            return AlignmentResult.Still(0, 0);
        }

        int height = previous.Height;
        var layout = BandLayout.Create(previous.Width, options.TargetBandWidth, options.MaxBands);
        var before = CellSignatures.Compute(previous, layout);
        var after = CellSignatures.Compute(current, layout);

        bool[] moving = FindMovingBands(before, after, options.StaticBandFraction);
        if (!moving.Contains(true))
        {
            return AlignmentResult.Still(0, 0);
        }

        var (header, footer) = FindStaticEdges(before, after, moving);
        if (height - header - footer < options.MinOverlapLines)
        {
            return AlignmentResult.Still(header, footer);
        }

        var candidates = Vote(before, after, moving, header, footer, options);
        if (candidates.Count == 0)
        {
            return AlignmentResult.Failure("No matching content was found between the frames.");
        }

        // Candidates are ordered by how completely they explain their overlap, not by raw votes: a wrong offset
        // next to repeated text can collect more votes simply because its overlap is larger.
        var best = candidates[0];
        int minSupport = Math.Min(options.MinSupport, Math.Max(3, best.Expected / 2));
        if (best.OverlapLines < options.MinOverlapLines)
        {
            return AlignmentResult.Failure("The content moved too far to line up with the previous frame.", best.Ratio);
        }

        int displacement = best.Displacement;
        double confidence = best.Ratio;
        if (best.Votes < minSupport || best.Ratio < options.MinMatchRatio)
        {
            // Content scrolling over a still, patterned background (a chat wallpaper) leaves many cells that mix
            // both, and those never match. Re-check the candidates pixel by pixel, ignoring pixels that stayed put.
            if (!TryAcceptOverStillBackground(candidates, options, out displacement, out confidence))
            {
                return AlignmentResult.Failure("Not enough matching detail to line up the frames reliably.", best.Ratio);
            }
        }
        else if (candidates.Count > 1 && best.Ratio - candidates[1].Ratio < options.AmbiguityGap)
        {
            // Truly periodic content fits several offsets equally completely: refuse rather than guess.
            return AlignmentResult.Failure("The content is too repetitive to line up the frames reliably.", best.Ratio);
        }

        var (leading, trailing) = UnstableEdgeDetector.Detect(previous, current, displacement, header, footer, options.MaxEdgeStrip);
        return new AlignmentResult(AlignmentOutcome.Moved, displacement, confidence, header, footer, leading, trailing, null);
    }

    /// <summary>
    /// Fallback for content scrolling over a still, patterned background (a chat wallpaper): cells that only match
    /// in place (still wallpaper) or match nothing at all (wallpaper uncovered by a moving bubble) carry no evidence
    /// about the offset, so the winner is judged only against cells that match the previous frame at some offset.
    /// Accepts only a clear, well-supported winner.
    /// </summary>
    private static bool TryAcceptOverStillBackground(
        List<Candidate> candidates, AlignmentOptions options, out int displacement, out double confidence)
    {
        const double MinShareOfMatches = 0.8;
        displacement = 0;
        confidence = 0;
        var ranked = candidates
            .Where(c => c.OverlapLines >= options.MinOverlapLines)
            .OrderByDescending(c => c.MatchShare)
            .ToList();
        if (ranked.Count == 0)
        {
            return false;
        }

        var best = ranked[0];
        if (best.Votes < options.MinSupport * 3 || best.MatchShare < MinShareOfMatches)
        {
            return false;
        }

        if (ranked.Count > 1 && best.MatchShare - ranked[1].MatchShare < 0.3)
        {
            return false; // several offsets explain the matches: refuse rather than guess
        }

        displacement = best.Displacement;
        confidence = best.MatchShare;
        return true;
    }

    private static bool[] FindMovingBands(CellSignatures before, CellSignatures after, double staticFraction)
    {
        var moving = new bool[before.Bands];
        int threshold = (int)Math.Ceiling(before.Rows * staticFraction);
        for (int k = 0; k < before.Bands; k++)
        {
            int unchanged = 0;
            for (int r = 0; r < before.Rows; r++)
            {
                if (before.Hash(r, k) == after.Hash(r, k))
                {
                    unchanged++;
                }
            }

            moving[k] = unchanged < threshold;
        }

        return moving;
    }

    private static (int Header, int Footer) FindStaticEdges(CellSignatures before, CellSignatures after, bool[] moving)
    {
        int rows = before.Rows;
        int header = 0;
        while (header < rows && RowUnchanged(before, after, moving, header))
        {
            header++;
        }

        int footer = 0;
        while (footer < rows - header && RowUnchanged(before, after, moving, rows - 1 - footer))
        {
            footer++;
        }

        return (header, footer);
    }

    private static bool RowUnchanged(CellSignatures before, CellSignatures after, bool[] moving, int row)
    {
        for (int k = 0; k < before.Bands; k++)
        {
            if (moving[k] && before.Hash(row, k) != after.Hash(row, k))
            {
                return false;
            }
        }

        return true;
    }

    private static List<Candidate> Vote(
        CellSignatures before, CellSignatures after, bool[] moving, int header, int footer, AlignmentOptions options)
    {
        int rows = before.Rows;
        int end = rows - footer;
        var votes = new int[(2 * rows) + 1];
        var eligible = new bool[rows * before.Bands];
        var matchedAny = new bool[rows * before.Bands];
        var rowsByHash = new Dictionary<ulong, List<int>>();

        for (int k = 0; k < before.Bands; k++)
        {
            if (!moving[k])
            {
                continue;
            }

            rowsByHash.Clear();
            for (int q = header; q < end; q++)
            {
                if (before.IsUniform(q, k))
                {
                    continue;
                }

                ulong hash = before.Hash(q, k);
                if (!rowsByHash.TryGetValue(hash, out var list))
                {
                    list = new List<int>(2);
                    rowsByHash[hash] = list;
                }

                list.Add(q);
            }

            for (int r = header; r < end; r++)
            {
                if (after.IsUniform(r, k))
                {
                    continue;
                }

                if (rowsByHash.TryGetValue(after.Hash(r, k), out var matches))
                {
                    if (matches.Count > options.MaxHashOccurrences)
                    {
                        continue; // Repetitive content (rules, table borders) carries no position information.
                    }

                    foreach (int q in matches)
                    {
                        int d = q - r;
                        if (d != 0)
                        {
                            votes[d + rows]++;
                            matchedAny[(r * before.Bands) + k] = true;
                        }
                    }
                }

                eligible[(r * before.Bands) + k] = true;
            }
        }

        return Summarize(votes, eligible, matchedAny, moving, before.Bands, rows, header, end);
    }

    /// <summary>The top-voted distinct offsets with their match completeness, most complete first.</summary>
    private static List<Candidate> Summarize(int[] votes, bool[] eligible, bool[] matchedAny, bool[] moving, int bands, int rows, int header, int end)
    {
        const int MaxCandidates = 4;
        const int MinSeparation = 2;
        var picked = new List<int>(MaxCandidates);
        var candidates = new List<Candidate>(MaxCandidates);
        int topVotes = 0;
        for (int n = 0; n < MaxCandidates; n++)
        {
            int index = -1;
            int count = 0;
            for (int i = 0; i < votes.Length; i++)
            {
                if (votes[i] > count && !picked.Exists(p => Math.Abs(p - i) <= MinSeparation))
                {
                    count = votes[i];
                    index = i;
                }
            }

            // Ignore stray offsets that only a few coincidental cells agree on.
            if (index < 0 || count < Math.Max(3, topVotes / 8))
            {
                break;
            }

            topVotes = Math.Max(topVotes, count);
            picked.Add(index);
            int displacement = index - rows;
            var (expected, overlap) = CountExpected(eligible, moving, bands, header, end, displacement);
            var (matched, _) = CountExpected(matchedAny, moving, bands, header, end, displacement);
            candidates.Add(new Candidate(displacement, count, expected, overlap, matched));
        }

        candidates.Sort((x, y) => x.Ratio != y.Ratio ? y.Ratio.CompareTo(x.Ratio) : y.Votes.CompareTo(x.Votes));
        return candidates;
    }

    /// <summary>Informative cells of the new frame that overlap the previous frame at a displacement.</summary>
    private static (int Expected, int Overlap) CountExpected(bool[] eligible, bool[] moving, int bands, int header, int end, int displacement)
    {
        int expected = 0;
        int overlap = 0;
        for (int r = header; r < end; r++)
        {
            int q = r + displacement;
            if (q < header || q >= end)
            {
                continue;
            }

            overlap++;
            for (int k = 0; k < bands; k++)
            {
                if (moving[k] && eligible[(r * bands) + k])
                {
                    expected++;
                }
            }
        }

        return (expected, overlap);
    }

    private readonly record struct Candidate(int Displacement, int Votes, int Expected, int OverlapLines, int MatchedAnywhere)
    {
        /// <summary>Share of the overlapping cells that match the previous frame somewhere which match at this offset.</summary>
        public double MatchShare => MatchedAnywhere == 0 ? 0 : (double)Votes / MatchedAnywhere;

        /// <summary>Share of the informative overlapping cells that match exactly at this offset.</summary>
        public double Ratio => Expected == 0 ? 0 : (double)Votes / Expected;
    }
}
