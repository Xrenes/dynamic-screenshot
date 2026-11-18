namespace DynamicScreenshot.Core.Imaging;

/// <summary>
/// Immutable 32-bit BGRA image: one <see cref="int"/> per pixel (0xAARRGGBB), row-major, top-down.
/// The backing array is never modified after construction; every operation returns a new buffer.
/// </summary>
public sealed class PixelBuffer
{
    public const int OpaqueWhite = unchecked((int)0xFFFFFFFF);
    public const int OpaqueBlack = unchecked((int)0xFF000000);

    private readonly int[] _pixels;

    private PixelBuffer(int width, int height, int[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    public ReadOnlySpan<int> Pixels => _pixels;

    public PixelRect Bounds => new(0, 0, Width, Height);

    public long ByteSize => (long)_pixels.Length * sizeof(int);

    /// <summary>Wraps an array without copying. The caller hands over ownership and must not modify it.</summary>
    public static PixelBuffer Wrap(int width, int height, int[] pixels)
    {
        ValidateSize(width, height);
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.LongLength != (long)width * height)
        {
            throw new ArgumentException($"Expected {(long)width * height} pixels but received {pixels.LongLength}.", nameof(pixels));
        }

        return new PixelBuffer(width, height, pixels);
    }

    public static PixelBuffer Copy(int width, int height, ReadOnlySpan<int> pixels)
    {
        ValidateSize(width, height);
        if (pixels.Length != (long)width * height)
        {
            throw new ArgumentException($"Expected {(long)width * height} pixels but received {pixels.Length}.", nameof(pixels));
        }

        return new PixelBuffer(width, height, pixels.ToArray());
    }

    public static PixelBuffer Solid(int width, int height, int color)
    {
        ValidateSize(width, height);
        var pixels = new int[width * height];
        Array.Fill(pixels, color);
        return new PixelBuffer(width, height, pixels);
    }

    public int GetPixel(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"Pixel ({x},{y}) is outside the {Width}x{Height} image.");
        }

        return _pixels[(y * Width) + x];
    }

    public ReadOnlySpan<int> GetRow(int y)
    {
        if ((uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y), $"Row {y} is outside the image height {Height}.");
        }

        return _pixels.AsSpan(y * Width, Width);
    }

    public PixelBuffer Crop(PixelRect area)
    {
        if (!Bounds.Contains(area))
        {
            throw new ArgumentOutOfRangeException(nameof(area), $"Crop area {area} is outside the {Width}x{Height} image.");
        }

        var result = new int[area.Width * area.Height];
        for (int row = 0; row < area.Height; row++)
        {
            Array.Copy(_pixels, ((area.Y + row) * Width) + area.X, result, row * area.Width, area.Width);
        }

        return new PixelBuffer(area.Width, area.Height, result);
    }

    public PixelBuffer CropRows(int start, int count) => Crop(new PixelRect(0, start, Width, count));

    /// <summary>Swaps rows and columns, so horizontal content can be processed with vertical algorithms.</summary>
    public PixelBuffer Transpose()
    {
        var result = new int[_pixels.Length];
        for (int y = 0; y < Height; y++)
        {
            int rowStart = y * Width;
            for (int x = 0; x < Width; x++)
            {
                result[(x * Height) + y] = _pixels[rowStart + x];
            }
        }

        return new PixelBuffer(Height, Width, result);
    }

    /// <summary>Returns a copy of this image with each patch drawn (clipped) at its position, in order.</summary>
    public PixelBuffer WithPatches(IEnumerable<(PixelBuffer Patch, int X, int Y)> patches)
    {
        ArgumentNullException.ThrowIfNull(patches);
        var result = (int[])_pixels.Clone();
        foreach (var (patch, x, y) in patches)
        {
            BlitInto(result, patch, x, y);
        }

        return new PixelBuffer(Width, Height, result);
    }

    public PixelBuffer WithPatch(PixelBuffer patch, int x, int y) => WithPatches([(patch, x, y)]);

    public bool ContentEquals(PixelBuffer? other) =>
        other is not null && other.Width == Width && other.Height == Height && Pixels.SequenceEqual(other.Pixels);

    public static PixelBuffer StackVertically(IReadOnlyList<PixelBuffer> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            throw new ArgumentException("At least one part is required.", nameof(parts));
        }

        int width = parts[0].Width;
        long totalHeight = 0;
        foreach (var part in parts)
        {
            if (part.Width != width)
            {
                throw new ArgumentException("All parts must have the same width.", nameof(parts));
            }

            totalHeight += part.Height;
        }

        ValidateSize(width, checked((int)totalHeight));
        var result = new int[width * totalHeight];
        int offset = 0;
        foreach (var part in parts)
        {
            Array.Copy(part._pixels, 0, result, offset, part._pixels.Length);
            offset += part._pixels.Length;
        }

        return new PixelBuffer(width, (int)totalHeight, result);
    }

    public int[] ToArray() => (int[])_pixels.Clone();

    private void BlitInto(int[] target, PixelBuffer patch, int x, int y)
    {
        var area = new PixelRect(x, y, patch.Width, patch.Height).Intersect(Bounds);
        if (area.IsEmpty)
        {
            return;
        }

        for (int row = area.Y; row < area.Bottom; row++)
        {
            int sourceIndex = ((row - y) * patch.Width) + (area.X - x);
            Array.Copy(patch._pixels, sourceIndex, target, (row * Width) + area.X, area.Width);
        }
    }

    private static void ValidateSize(int width, int height)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "Height must be positive.");
        }

        if ((long)width * height > Array.MaxLength)
        {
            throw new ArgumentException($"An image of {width}x{height} pixels is too large.");
        }
    }
}
