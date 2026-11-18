namespace DynamicScreenshot.Core.Imaging;

/// <summary>Pixel effects used for blur/pixelate annotations. All methods return new buffers.</summary>
public static class ImageEffects
{
    public const int MaxRadius = 200;
    private const int BlurPasses = 3;

    /// <summary>Approximates a Gaussian blur of the given area with three box-blur passes.</summary>
    public static PixelBuffer Blur(PixelBuffer source, PixelRect area, int radius)
    {
        ArgumentNullException.ThrowIfNull(source);
        var region = RequireRegion(source, area);
        radius = Math.Clamp(radius, 1, MaxRadius);

        int[] front = source.Crop(region).ToArray();
        int[] back = new int[front.Length];
        for (int pass = 0; pass < BlurPasses; pass++)
        {
            BoxHorizontal(front, back, region.Width, region.Height, radius);
            BoxVertical(back, front, region.Width, region.Height, radius);
        }

        return PixelBuffer.Wrap(region.Width, region.Height, front);
    }

    /// <summary>Replaces each block of the area with its average color.</summary>
    public static PixelBuffer Pixelate(PixelBuffer source, PixelRect area, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(source);
        var region = RequireRegion(source, area);
        blockSize = Math.Clamp(blockSize, 2, 256);

        var patch = source.Crop(region);
        ReadOnlySpan<int> pixels = patch.Pixels;
        int width = region.Width;
        int height = region.Height;
        var result = new int[width * height];

        for (int blockY = 0; blockY < height; blockY += blockSize)
        {
            int blockHeight = Math.Min(blockSize, height - blockY);
            for (int blockX = 0; blockX < width; blockX += blockSize)
            {
                int blockWidth = Math.Min(blockSize, width - blockX);
                int color = AverageBlock(pixels, width, blockX, blockY, blockWidth, blockHeight);
                for (int y = blockY; y < blockY + blockHeight; y++)
                {
                    Array.Fill(result, color, (y * width) + blockX, blockWidth);
                }
            }
        }

        return PixelBuffer.Wrap(width, height, result);
    }

    private static int AverageBlock(ReadOnlySpan<int> pixels, int stride, int x0, int y0, int width, int height)
    {
        long b = 0, g = 0, r = 0, a = 0;
        for (int y = y0; y < y0 + height; y++)
        {
            for (int x = x0; x < x0 + width; x++)
            {
                int p = pixels[(y * stride) + x];
                b += p & 0xFF;
                g += (p >> 8) & 0xFF;
                r += (p >> 16) & 0xFF;
                a += (p >> 24) & 0xFF;
            }
        }

        long n = (long)width * height;
        return Pack((int)(a / n), (int)(r / n), (int)(g / n), (int)(b / n));
    }

    private static PixelRect RequireRegion(PixelBuffer source, PixelRect area)
    {
        var region = area.Intersect(source.Bounds);
        if (region.IsEmpty)
        {
            throw new ArgumentException($"The effect area {area} does not overlap the image.", nameof(area));
        }

        return region;
    }

    private static void BoxHorizontal(int[] source, int[] target, int width, int height, int radius)
    {
        int window = (2 * radius) + 1;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            int sumB = 0, sumG = 0, sumR = 0, sumA = 0;
            for (int i = -radius; i <= radius; i++)
            {
                int p = source[row + Math.Clamp(i, 0, width - 1)];
                sumB += p & 0xFF;
                sumG += (p >> 8) & 0xFF;
                sumR += (p >> 16) & 0xFF;
                sumA += (p >> 24) & 0xFF;
            }

            for (int x = 0; x < width; x++)
            {
                target[row + x] = Pack(sumA / window, sumR / window, sumG / window, sumB / window);
                int outgoing = source[row + Math.Clamp(x - radius, 0, width - 1)];
                int incoming = source[row + Math.Clamp(x + radius + 1, 0, width - 1)];
                sumB += (incoming & 0xFF) - (outgoing & 0xFF);
                sumG += ((incoming >> 8) & 0xFF) - ((outgoing >> 8) & 0xFF);
                sumR += ((incoming >> 16) & 0xFF) - ((outgoing >> 16) & 0xFF);
                sumA += ((incoming >> 24) & 0xFF) - ((outgoing >> 24) & 0xFF);
            }
        }
    }

    private static void BoxVertical(int[] source, int[] target, int width, int height, int radius)
    {
        int window = (2 * radius) + 1;
        for (int x = 0; x < width; x++)
        {
            int sumB = 0, sumG = 0, sumR = 0, sumA = 0;
            for (int i = -radius; i <= radius; i++)
            {
                int p = source[(Math.Clamp(i, 0, height - 1) * width) + x];
                sumB += p & 0xFF;
                sumG += (p >> 8) & 0xFF;
                sumR += (p >> 16) & 0xFF;
                sumA += (p >> 24) & 0xFF;
            }

            for (int y = 0; y < height; y++)
            {
                target[(y * width) + x] = Pack(sumA / window, sumR / window, sumG / window, sumB / window);
                int outgoing = source[(Math.Clamp(y - radius, 0, height - 1) * width) + x];
                int incoming = source[(Math.Clamp(y + radius + 1, 0, height - 1) * width) + x];
                sumB += (incoming & 0xFF) - (outgoing & 0xFF);
                sumG += ((incoming >> 8) & 0xFF) - ((outgoing >> 8) & 0xFF);
                sumR += ((incoming >> 16) & 0xFF) - ((outgoing >> 16) & 0xFF);
                sumA += ((incoming >> 24) & 0xFF) - ((outgoing >> 24) & 0xFF);
            }
        }
    }

    internal static int Pack(int a, int r, int g, int b) => (a << 24) | (r << 16) | (g << 8) | b;
}
