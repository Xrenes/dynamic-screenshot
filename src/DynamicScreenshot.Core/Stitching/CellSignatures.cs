using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Stitching;

/// <summary>Splits a frame's width into vertical bands so each row can be compared band by band.</summary>
internal sealed class BandLayout
{
    private BandLayout(int[] boundaries) => Boundaries = boundaries;

    /// <summary>Band edges; band <c>k</c> covers columns <c>[Boundaries[k], Boundaries[k + 1])</c>.</summary>
    public int[] Boundaries { get; }

    public int Count => Boundaries.Length - 1;

    public static BandLayout Create(int width, int targetBandWidth, int maxBands)
    {
        int count = Math.Clamp(width / Math.Max(8, targetBandWidth), 1, Math.Max(1, maxBands));
        var boundaries = new int[count + 1];
        for (int i = 0; i <= count; i++)
        {
            boundaries[i] = (int)((long)width * i / count);
        }

        return new BandLayout(boundaries);
    }
}

/// <summary>
/// A 64-bit hash for every (row, band) cell of a frame, plus a flag for cells of a single flat color.
/// Hashing cells instead of whole rows tolerates local changes such as a moving scrollbar thumb.
/// </summary>
internal sealed class CellSignatures
{
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private readonly ulong[] _hashes;
    private readonly bool[] _uniform;

    private CellSignatures(ulong[] hashes, bool[] uniform, int rows, int bands)
    {
        _hashes = hashes;
        _uniform = uniform;
        Rows = rows;
        Bands = bands;
    }

    public int Rows { get; }

    public int Bands { get; }

    public ulong Hash(int row, int band) => _hashes[(row * Bands) + band];

    public bool IsUniform(int row, int band) => _uniform[(row * Bands) + band];

    public static CellSignatures Compute(PixelBuffer frame, BandLayout layout)
    {
        int bands = layout.Count;
        var hashes = new ulong[frame.Height * bands];
        var uniform = new bool[frame.Height * bands];
        int[] boundaries = layout.Boundaries;

        for (int y = 0; y < frame.Height; y++)
        {
            var row = frame.GetRow(y);
            for (int k = 0; k < bands; k++)
            {
                int start = boundaries[k];
                int end = boundaries[k + 1];
                int first = row[start];
                bool same = true;
                ulong hash = FnvOffset;
                for (int x = start; x < end; x++)
                {
                    int pixel = row[x];
                    same &= pixel == first;
                    hash = (hash ^ (uint)pixel) * FnvPrime;
                }

                hash ^= hash >> 29;
                hash *= 0xBF58476D1CE4E5B9UL;
                hash ^= hash >> 32;

                int index = (y * bands) + k;
                hashes[index] = hash;
                uniform[index] = same;
            }
        }

        return new CellSignatures(hashes, uniform, frame.Height, bands);
    }
}
