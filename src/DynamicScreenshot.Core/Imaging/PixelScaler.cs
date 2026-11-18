namespace DynamicScreenshot.Core.Imaging;

/// <summary>High-quality area-averaging downscaler (used by the export "Size" option).</summary>
public static class PixelScaler
{
    public static PixelBuffer Downscale(PixelBuffer source, double factor)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (double.IsNaN(factor) || factor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), "Scale factor must be positive.");
        }

        if (factor >= 1)
        {
            return source;
        }

        int width = Math.Max(1, (int)Math.Round(source.Width * factor));
        int height = Math.Max(1, (int)Math.Round(source.Height * factor));
        return Resize(source, width, height);
    }

    /// <summary>Resizes to a smaller (or equal) size using exact area coverage weights.</summary>
    public static PixelBuffer Resize(PixelBuffer source, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (width <= 0 || height <= 0 || width > source.Width || height > source.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Target size must be positive and not larger than the source.");
        }

        if (width == source.Width && height == source.Height)
        {
            return source;
        }

        var horizontal = BuildKernel(source.Width, width);
        var vertical = BuildKernel(source.Height, height);

        // Pass 1: horizontal, into a float buffer of width x sourceHeight x 4 channels.
        var intermediate = new float[width * source.Height * 4];
        for (int y = 0; y < source.Height; y++)
        {
            var row = source.GetRow(y);
            for (int x = 0; x < width; x++)
            {
                var (start, weights) = horizontal[x];
                float b = 0, g = 0, r = 0, a = 0;
                for (int i = 0; i < weights.Length; i++)
                {
                    int p = row[start + i];
                    float w = weights[i];
                    b += (p & 0xFF) * w;
                    g += ((p >> 8) & 0xFF) * w;
                    r += ((p >> 16) & 0xFF) * w;
                    a += ((p >> 24) & 0xFF) * w;
                }

                int index = ((y * width) + x) * 4;
                intermediate[index] = b;
                intermediate[index + 1] = g;
                intermediate[index + 2] = r;
                intermediate[index + 3] = a;
            }
        }

        // Pass 2: vertical, into packed pixels.
        var result = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            var (start, weights) = vertical[y];
            for (int x = 0; x < width; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int i = 0; i < weights.Length; i++)
                {
                    int index = (((start + i) * width) + x) * 4;
                    float w = weights[i];
                    b += intermediate[index] * w;
                    g += intermediate[index + 1] * w;
                    r += intermediate[index + 2] * w;
                    a += intermediate[index + 3] * w;
                }

                result[(y * width) + x] = ImageEffects.Pack(ToByte(a), ToByte(r), ToByte(g), ToByte(b));
            }
        }

        return PixelBuffer.Wrap(width, height, result);
    }

    private static int ToByte(float value) => Math.Clamp((int)MathF.Round(value), 0, 255);

    private static (int Start, float[] Weights)[] BuildKernel(int sourceLength, int targetLength)
    {
        var kernel = new (int, float[])[targetLength];
        double scale = (double)sourceLength / targetLength;
        for (int i = 0; i < targetLength; i++)
        {
            double start = i * scale;
            double end = (i + 1) * scale;
            int first = (int)Math.Floor(start);
            int last = Math.Min(sourceLength - 1, (int)Math.Ceiling(end) - 1);
            var weights = new float[last - first + 1];
            for (int s = first; s <= last; s++)
            {
                double coverage = Math.Min(end, s + 1) - Math.Max(start, s);
                weights[s - first] = (float)(coverage / scale);
            }

            kernel[i] = (first, weights);
        }

        return kernel;
    }
}
