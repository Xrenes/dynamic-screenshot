using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Finds narrow strips at the left/right edges whose pixels do not follow the scroll (typically a scrollbar).
/// Such strips would leave thumb fragments all over a stitched image, so the session trims them.
/// </summary>
internal static class UnstableEdgeDetector
{
    private const double MinimumMismatch = 0.02;
    private const double MedianMultiplier = 10;

    public static (int Leading, int Trailing) Detect(
        PixelBuffer previous, PixelBuffer current, int displacement, int header, int footer, int maxStrip)
    {
        int width = previous.Width;
        int height = previous.Height;
        int start = Math.Max(header, header - displacement);
        int end = Math.Min(height - footer, height - footer - displacement);
        if (end - start < 4 || maxStrip <= 0 || width < maxStrip * 3)
        {
            return (0, 0);
        }

        var mismatch = new int[width];
        for (int r = start; r < end; r++)
        {
            var before = previous.GetRow(r + displacement);
            var after = current.GetRow(r);
            for (int x = 0; x < width; x++)
            {
                if (before[x] != after[x])
                {
                    mismatch[x]++;
                }
            }
        }

        int rows = end - start;
        var fractions = new double[width];
        for (int x = 0; x < width; x++)
        {
            fractions[x] = (double)mismatch[x] / rows;
        }

        double median = Median(fractions);
        double threshold = Math.Max(MinimumMismatch, (median * MedianMultiplier) + 0.005);
        return (MeasureStrip(fractions, threshold, maxStrip, fromEnd: false), MeasureStrip(fractions, threshold, maxStrip, fromEnd: true));
    }

    private static int MeasureStrip(double[] fractions, double threshold, int maxStrip, bool fromEnd)
    {
        int innermost = -1;
        for (int i = 0; i < maxStrip; i++)
        {
            int x = fromEnd ? fractions.Length - 1 - i : i;
            if (fractions[x] > threshold)
            {
                innermost = i;
            }
        }

        if (innermost < 0)
        {
            return 0;
        }

        // If the instability continues past the allowed strip, it is content, not a scrollbar.
        int beyond = fromEnd ? fractions.Length - 1 - maxStrip : maxStrip;
        return fractions[beyond] > threshold ? 0 : innermost + 1;
    }

    private static double Median(double[] values)
    {
        var sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }
}
