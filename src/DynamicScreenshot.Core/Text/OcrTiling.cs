using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Text;

/// <summary>
/// One piece of a large image for text recognition: the area read, and the part this tile owns. Neighbouring
/// tiles overlap so no line is cut in half unread; a word counts only in the tile that owns its center, so
/// nothing is reported twice.
/// </summary>
public sealed record OcrTile(PixelRect Area, PixelRect Owned)
{
    public bool Owns(PointD point) =>
        point.X >= Owned.X && point.X < Owned.Right && point.Y >= Owned.Y && point.Y < Owned.Bottom;
}

public static class OcrTiling
{
    /// <summary>Splits an image into overlapping tiles of at most <paramref name="maxWidth"/> × <paramref name="maxHeight"/>, row by row.</summary>
    public static IReadOnlyList<OcrTile> Plan(int width, int height, int maxWidth, int maxHeight, int overlap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegative(overlap);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHeight);
        // Overlap only matters along a side that is split; a side that fits in one tile never needs it.
        if ((width > maxWidth && maxWidth <= 2 * overlap) || (height > maxHeight && maxHeight <= 2 * overlap))
        {
            throw new ArgumentOutOfRangeException(nameof(overlap), "Tiles must be more than twice as large as their overlap.");
        }

        var columns = Spans(width, maxWidth, overlap);
        var rows = Spans(height, maxHeight, overlap);
        return rows
            .SelectMany(row => columns.Select(column => new OcrTile(
                new PixelRect(column.Start, row.Start, column.Length, row.Length),
                new PixelRect(column.OwnedStart, row.OwnedStart, column.OwnedEnd - column.OwnedStart, row.OwnedEnd - row.OwnedStart))))
            .ToList();
    }

    /// <summary>
    /// Evenly spaced, overlapping spans along one side (the fewest that keep every overlap at least
    /// <paramref name="overlap"/>); the owned parts split each overlap in the middle and cover the side exactly once.
    /// </summary>
    private static List<(int Start, int Length, int OwnedStart, int OwnedEnd)> Spans(int length, int max, int overlap)
    {
        var starts = new List<int> { 0 };
        if (length > max)
        {
            int count = (int)Math.Ceiling((length - overlap) / (double)(max - overlap));
            starts = Enumerable.Range(0, count).Select(k => (int)Math.Round(k * (length - max) / (double)(count - 1))).ToList();
        }

        var spans = new List<(int, int, int, int)>();
        for (int i = 0; i < starts.Count; i++)
        {
            int start = starts[i];
            int end = Math.Min(length, start + max);
            int ownedStart = i == 0 ? 0 : (start + Math.Min(length, starts[i - 1] + max)) / 2;
            int ownedEnd = i == starts.Count - 1 ? length : (starts[i + 1] + end) / 2;
            spans.Add((start, end - start, ownedStart, ownedEnd));
        }

        return spans;
    }
}
