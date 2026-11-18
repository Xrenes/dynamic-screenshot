using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Tests;

/// <summary>Deterministic synthetic screen content for imaging and stitching tests.</summary>
internal static class TestImages
{
    public const int White = unchecked((int)0xFFFFFFFF);
    public const int Opaque = unchecked((int)0xFF000000);

    /// <summary>A "web page": text-like lines, paragraph gaps and textured picture blocks.</summary>
    public static PixelBuffer Document(int width, int height, int seed = 7)
    {
        var random = new Random(seed);
        var pixels = new int[width * height];
        Array.Fill(pixels, White);
        int y = 8;
        int line = 0;
        while (y < height - 8)
        {
            int kind = random.Next(10);
            if (kind == 0)
            {
                y += 14 + random.Next(20);
            }
            else if (kind == 1)
            {
                y = DrawPicture(pixels, width, height, y, random);
            }
            else
            {
                y = DrawTextLine(pixels, width, height, y, line++, seed, random);
            }
        }

        return PixelBuffer.Wrap(width, height, pixels);
    }

    /// <summary>A sticky bar (navigation header or footer) with a non-uniform pattern.</summary>
    public static PixelBuffer Bar(int width, int height, int color = 0x203A5F)
    {
        var pixels = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixels[(y * width) + x] = ((x / 8) + (y / 5)) % 7 == 0 ? White : Opaque | color;
            }
        }

        return PixelBuffer.Wrap(width, height, pixels);
    }

    /// <summary>Paints a scrollbar (track + thumb positioned for <paramref name="offset"/>) over the right edge.</summary>
    public static PixelBuffer WithScrollbar(PixelBuffer frame, int offset, int documentLength, int barWidth = 12)
    {
        var pixels = frame.ToArray();
        int width = frame.Width;
        int height = frame.Height;
        int thumbLength = Math.Max(20, height * height / documentLength);
        int maxOffset = Math.Max(1, documentLength - height);
        int thumbTop = (int)((long)offset * (height - thumbLength) / maxOffset);
        for (int y = 0; y < height; y++)
        {
            bool thumb = y >= thumbTop && y < thumbTop + thumbLength;
            for (int x = width - barWidth; x < width; x++)
            {
                pixels[(y * width) + x] = Opaque | (thumb ? 0x808080 : 0xE6E6E6);
            }
        }

        return PixelBuffer.Wrap(width, height, pixels);
    }

    public static PixelBuffer SideBySide(PixelBuffer left, PixelBuffer right) =>
        PixelBuffer.StackVertically([left.Transpose(), right.Transpose()]).Transpose();

    public static string Describe(PixelBuffer actual, PixelBuffer expected)
    {
        if (actual.Width != expected.Width || actual.Height != expected.Height)
        {
            return $"size {actual.Width}x{actual.Height}, expected {expected.Width}x{expected.Height}";
        }

        for (int y = 0; y < actual.Height; y++)
        {
            if (!actual.GetRow(y).SequenceEqual(expected.GetRow(y)))
            {
                return $"first differing row: {y}";
            }
        }

        return "identical";
    }

    private static int DrawPicture(int[] pixels, int width, int height, int y, Random random)
    {
        int blockHeight = 30 + random.Next(60);
        int x0 = 16 + random.Next(Math.Max(1, width / 4));
        int x1 = Math.Min(width - 16, x0 + (width / 3) + random.Next(Math.Max(1, width / 3)));
        int color = Opaque | random.Next(0x1000000);
        for (int yy = y; yy < Math.Min(height, y + blockHeight); yy++)
        {
            for (int xx = x0; xx < x1; xx++)
            {
                pixels[(yy * width) + xx] = color ^ (((xx * 7) + (yy * 3)) & 0x1F);
            }
        }

        return y + blockHeight + 10;
    }

    private static int DrawTextLine(int[] pixels, int width, int height, int y, int line, int seed, Random random)
    {
        const int LineHeight = 12;
        int x = 16;
        while (x < width - 40)
        {
            int wordWidth = 12 + random.Next(60);
            if (x + wordWidth > width - 16)
            {
                break;
            }

            for (int yy = y; yy < Math.Min(height, y + LineHeight); yy++)
            {
                for (int xx = x; xx < x + wordWidth; xx++)
                {
                    if (Hash(line, xx, yy, seed) % 3 == 0)
                    {
                        int g = 0x20 + (Hash(xx, yy, line, seed) & 0x3F);
                        pixels[(yy * width) + xx] = Opaque | (g << 16) | (g << 8) | g;
                    }
                }
            }

            x += wordWidth + 6 + random.Next(6);
        }

        return y + LineHeight + 8;
    }

    private static int Hash(int a, int b, int c, int d)
    {
        unchecked
        {
            uint h = ((uint)a * 73856093u) ^ ((uint)b * 19349663u) ^ ((uint)c * 83492791u) ^ ((uint)d * 2654435761u);
            h ^= h >> 13;
            h *= 0x5BD1E995u;
            h ^= h >> 15;
            return (int)(h & 0x7FFFFFFF);
        }
    }
}
