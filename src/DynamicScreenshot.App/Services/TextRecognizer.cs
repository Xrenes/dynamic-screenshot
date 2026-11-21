using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Text;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace DynamicScreenshot.App.Services;

/// <summary>
/// Reads the text in a screenshot with the text recognition built into Windows: offline, on this PC, in the
/// user's Windows language. Long captures are read in overlapping tiles; normal-width screenshots are enlarged
/// 2× first, which Windows needs to read small screen fonts reliably.
/// </summary>
internal static class TextRecognizer
{
    private const int TileOverlap = 160;
    private const int MaxTileHeight = 2000;
    private const int EnlargeUpToWidth = 2500;

    private static readonly Lazy<OcrEngine?> Engine = new(CreateEngine);

    /// <summary>False when Windows has no text recognition for any of the user's languages.</summary>
    public static bool IsAvailable => Engine.Value is not null;

    public static string? LanguageName => Engine.Value?.RecognizerLanguage.DisplayName;

    /// <summary>Reads all text in the image, reporting progress from 0 to 1. Null when recognition isn't available.</summary>
    public static async Task<RecognizedText?> RecognizeAsync(PixelBuffer image, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        var engine = Engine.Value;
        if (engine is null)
        {
            return null;
        }

        int scale = image.Width <= EnlargeUpToWidth ? 2 : 1;
        int maxSide = (int)OcrEngine.MaxImageDimension / scale;
        var tiles = OcrTiling.Plan(image.Width, image.Height, Math.Min(image.Width, maxSide), Math.Min(MaxTileHeight, maxSide), TileOverlap);
        var lines = new List<RecognizedLine>();
        for (int i = 0; i < tiles.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tile = tiles[i];
            using var bitmap = await ToSoftwareBitmapAsync(image.Crop(tile.Area), scale);
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken);
            foreach (var line in result.Lines)
            {
                var words = line.Words
                    .Select(word => new RecognizedWord(word.Text, new RectD(
                        tile.Area.X + (word.BoundingRect.X / scale),
                        tile.Area.Y + (word.BoundingRect.Y / scale),
                        word.BoundingRect.Width / scale,
                        word.BoundingRect.Height / scale)))
                    .Where(word => tile.Owns(word.Bounds.Center))
                    .ToImmutableArray();
                if (!words.IsEmpty)
                {
                    lines.Add(new RecognizedLine(words));
                }
            }

            progress?.Report((i + 1) / (double)tiles.Count);
        }

        return new RecognizedText(lines.ToImmutableArray());
    }

    private static OcrEngine? CreateEngine()
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            Log.Info(engine is null
                ? "Text recognition is not available for the user's languages."
                : $"Text recognition ready ({engine.RecognizerLanguage.DisplayName}).");
            return engine;
        }
        catch (Exception ex) when (ex is COMException or TypeLoadException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            Log.Warn("Windows text recognition could not be started.", ex);
            return null;
        }
    }

    /// <summary>Copies the pixels into a Windows bitmap, enlarged with cubic interpolation when <paramref name="scale"/> is 2.</summary>
    private static async Task<SoftwareBitmap> ToSoftwareBitmapAsync(PixelBuffer pixels, int scale)
    {
        var bitmap = SoftwareBitmap.CreateCopyFromBuffer(ToBytes(pixels).AsBuffer(), BitmapPixelFormat.Bgra8, pixels.Width, pixels.Height, BitmapAlphaMode.Premultiplied);
        if (scale == 1)
        {
            return bitmap;
        }

        using (bitmap)
        using (var stream = new InMemoryRandomAccessStream())
        {
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.BmpEncoderId, stream);
            encoder.SetSoftwareBitmap(bitmap);
            encoder.BitmapTransform.ScaledWidth = (uint)(pixels.Width * scale);
            encoder.BitmapTransform.ScaledHeight = (uint)(pixels.Height * scale);
            encoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Cubic;
            await encoder.FlushAsync();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        }
    }

    private static byte[] ToBytes(PixelBuffer pixels) => MemoryMarshal.AsBytes(pixels.Pixels).ToArray();
}
