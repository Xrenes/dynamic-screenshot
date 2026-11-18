using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Services;

/// <summary>Conversions between Core <see cref="PixelBuffer"/> and WPF bitmaps. Results are frozen (thread-safe).</summary>
internal static class BitmapInterop
{
    private const double Dpi = 96;

    public static unsafe BitmapSource ToBitmapSource(PixelBuffer buffer, bool opaque = true)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var format = opaque ? PixelFormats.Bgr32 : PixelFormats.Bgra32;
        int stride = buffer.Width * 4;
        fixed (int* pixels = buffer.Pixels)
        {
            var bitmap = BitmapSource.Create(
                buffer.Width, buffer.Height, Dpi, Dpi, format, null, (IntPtr)pixels, stride * buffer.Height, stride);
            bitmap.Freeze();
            return bitmap;
        }
    }

    public static PixelBuffer FromBitmapSource(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        BitmapSource converted = source.Format == PixelFormats.Bgra32 || source.Format == PixelFormats.Pbgra32 || source.Format == PixelFormats.Bgr32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        int width = converted.PixelWidth;
        int height = converted.PixelHeight;
        var pixels = new int[width * height];
        converted.CopyPixels(pixels, width * 4, 0);
        if (converted.Format == PixelFormats.Bgr32)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] |= unchecked((int)0xFF000000);
            }
        }

        return PixelBuffer.Wrap(width, height, pixels);
    }
}
