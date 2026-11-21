using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Text;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// Text recognition and selectable PDF text, end to end: Windows OCR reads known sentences at screen-font sizes,
/// a long page is read in tiles without losing or repeating a line, the PDF with its invisible text layer opens in
/// Windows' own PDF engine and looks exactly like the picture.
/// </summary>
internal static class TextChecks
{
    public const string PdfName = "selectable-text.pdf";

    private const int LongPageLines = 60;

    private static readonly (string Text, double Size)[] Sentences =
    [
        ("Dynamic Screenshot reads text on this PC", 28),
        ("Invoice 2026 total amount 1,234.56", 18),
        ("The quick brown fox jumps over the lazy dog", 14),
        ("Settings General Capture Saving Editor and tools", 12),
    ];

    public static async Task<(bool Passed, string Details)> RunAsync(string folder)
    {
        if (!TextRecognizer.IsAvailable)
        {
            return (false, "Windows has no text recognition for this user's languages.");
        }

        var notes = new List<string>();
        bool ok = true;

        var page = TextPage(900, 260, Sentences.Select((s, i) => (s.Text, s.Size, 30.0 + (i * 56))).ToList());
        var text = await TextRecognizer.RecognizeAsync(page) ?? RecognizedText.Empty;
        double recall = Recall(Sentences.Select(s => s.Text), text.ToPlainText());
        ok &= recall >= 0.9;
        notes.Add($"read {recall:P0} of the words at 12–28 px (Windows OCR, {TextRecognizer.LanguageName})");

        string pdf = Path.Combine(folder, PdfName);
        await ExportService.ExportAsync(page, new ExportRequest(pdf, ExportFormat.Pdf, 90, new PdfExportOptions(), 1, text));
        var (renders, difference) = await CompareRenderedPdfAsync(pdf, page);
        ok &= renders && difference < 3;
        notes.Add(renders ? $"the PDF opens in Windows' PDF engine and matches the picture (mean difference {difference:0.0}/255)" : "Windows could not render the PDF");

        var lines = Enumerable.Range(1, LongPageLines).Select(n => ($"Line {n:000} of the long page", 16.0, 30.0 + ((n - 1) * 140))).ToList();
        var longPage = TextPage(820, 30 + (LongPageLines * 140), lines);
        var longText = await TextRecognizer.RecognizeAsync(longPage) ?? RecognizedText.Empty;
        var numbers = Regex.Matches(longText.ToPlainText(), @"Line\s+(\d{3})").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        int found = numbers.Distinct().Count(n => n is >= 1 and <= LongPageLines);
        int repeated = numbers.Count - numbers.Distinct().Count();
        ok &= found >= LongPageLines - 1 && repeated == 0;
        notes.Add($"a {longPage.Height:N0} px page read in tiles: {found}/{LongPageLines} lines, {repeated} repeated");

        return (ok, string.Join("; ", notes) + $". Saved {PdfName}.");
    }

    /// <summary>Black text on white at the given sizes and heights (the kind of text screenshots are full of).</summary>
    internal static PixelBuffer TextPage(int width, int height, IReadOnlyList<(string Text, double Size, double Top)> lines)
    {
        var visual = new DrawingVisual();
        var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            foreach (var (text, size, top) in lines)
            {
                dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Brushes.Black, 1.0), new Point(30, top));
            }
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return BitmapInterop.FromBitmapSource(target);
    }

    /// <summary>The share of the expected words that appear in the text (case and punctuation ignored).</summary>
    internal static double Recall(IEnumerable<string> expected, string actual)
    {
        var found = Words(actual).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wanted = expected.SelectMany(Words).ToList();
        return wanted.Count == 0 ? 0 : wanted.Count(found.Contains) / (double)wanted.Count;
    }

    private static IEnumerable<string> Words(string text) =>
        Regex.Matches(text, @"[\p{L}\p{N}][\p{L}\p{N}.,]*").Select(m => m.Value.TrimEnd('.', ','));

    /// <summary>Renders page 1 with Windows.Data.Pdf at the picture's size and compares the pixels.</summary>
    private static async Task<(bool Renders, double MeanDifference)> CompareRenderedPdfAsync(string path, PixelBuffer expected)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            var document = await PdfDocument.LoadFromFileAsync(file);
            if (document.PageCount != 1)
            {
                return (false, double.NaN);
            }

            using var page = document.GetPage(0);
            using var stream = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, new PdfPageRenderOptions { DestinationWidth = (uint)expected.Width, DestinationHeight = (uint)expected.Height });
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
            var bytes = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyToBuffer(bytes.AsBuffer());
            long total = 0;
            for (int y = 0; y < expected.Height; y++)
            {
                for (int x = 0; x < expected.Width; x++)
                {
                    int pixel = expected.GetPixel(x, y);
                    int i = ((y * bitmap.PixelWidth) + x) * 4;
                    total += Math.Abs(bytes[i] - (pixel & 0xFF)) + Math.Abs(bytes[i + 1] - ((pixel >> 8) & 0xFF)) + Math.Abs(bytes[i + 2] - ((pixel >> 16) & 0xFF));
                }
            }

            return (true, total / (expected.Width * expected.Height * 3.0));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            Log.Warn("Rendering the test PDF failed.", ex);
            return (false, double.NaN);
        }
    }
}
