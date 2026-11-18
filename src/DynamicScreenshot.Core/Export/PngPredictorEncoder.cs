using System.IO.Compression;

namespace DynamicScreenshot.Core.Export;

/// <summary>
/// Compresses RGB rows with per-row PNG filters (None/Sub/Up/Paeth) and zlib, matching
/// the PDF <c>/FlateDecode</c> filter with <c>/Predictor 15</c>. Screenshots compress far better this way.
/// </summary>
internal static class PngPredictorEncoder
{
    private const int BytesPerPixel = 3;
    private static readonly byte[] FilterTypes = [0, 1, 2, 4];

    public static byte[] Compress(PdfRgbImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        int rowLength = image.Width * BytesPerPixel;
        var previous = new byte[rowLength];
        var candidates = new byte[FilterTypes.Length][];
        for (int i = 0; i < candidates.Length; i++)
        {
            candidates[i] = new byte[rowLength];
        }

        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int y = 0; y < image.Height; y++)
            {
                var current = new ReadOnlySpan<byte>(image.Rgb, y * rowLength, rowLength);
                int best = FilterRow(current, previous, candidates);
                zlib.WriteByte(FilterTypes[best]);
                zlib.Write(candidates[best]);
                current.CopyTo(previous);
            }
        }

        return output.ToArray();
    }

    /// <summary>Applies every filter and returns the index of the one with the smallest absolute sum.</summary>
    private static int FilterRow(ReadOnlySpan<byte> current, byte[] previous, byte[][] outputs)
    {
        long[] scores = new long[FilterTypes.Length];
        for (int i = 0; i < current.Length; i++)
        {
            byte left = i >= BytesPerPixel ? current[i - BytesPerPixel] : (byte)0;
            byte up = previous[i];
            byte upLeft = i >= BytesPerPixel ? previous[i - BytesPerPixel] : (byte)0;
            byte value = current[i];

            byte none = value;
            byte sub = unchecked((byte)(value - left));
            byte upFiltered = unchecked((byte)(value - up));
            byte paeth = unchecked((byte)(value - Paeth(left, up, upLeft)));

            outputs[0][i] = none;
            outputs[1][i] = sub;
            outputs[2][i] = upFiltered;
            outputs[3][i] = paeth;
            scores[0] += Magnitude(none);
            scores[1] += Magnitude(sub);
            scores[2] += Magnitude(upFiltered);
            scores[3] += Magnitude(paeth);
        }

        int best = 0;
        for (int f = 1; f < scores.Length; f++)
        {
            if (scores[f] < scores[best])
            {
                best = f;
            }
        }

        return best;
    }

    /// <summary>|value| when read as a signed byte; widened to int so 0x80 (-128) cannot overflow.</summary>
    private static int Magnitude(byte value) => Math.Abs((int)(sbyte)value);

    internal static byte Paeth(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
        {
            return a;
        }

        return pb <= pc ? b : c;
    }
}
