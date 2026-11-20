using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// Flattens the decorative annotations (spotlight, every sticker, the four text styles with different fonts,
/// a dashed double-headed arrow and a dashed rectangle) the way an export does, checks key pixels and
/// saves <c>decorations.png</c> for a visual check.
/// </summary>
internal static class DecorationChecks
{
    private const int Width = 900;
    private const int Height = 420;
    private const double Dim = 0.5;
    private const double StickerSize = 44;
    private static readonly int Background = unchecked((int)0xFFE8ECF2);

    public static (bool Passed, string Details) Run(string folder)
    {
        var document = EditorDocument.Create(PixelBuffer.Solid(Width, Height, Background))
            .Add(new SpotlightAnnotation(new RectD(20, 20, 260, 160), ShapeKind.Rectangle, Dim))
            .Add(new LineAnnotation(new PointD(330, 60), new PointD(620, 60), Palette.Blue, 5, LineKind.Arrow) { Dashed = true, DoubleHeaded = true })
            .Add(new ShapeAnnotation(new RectD(330, 100, 270, 70), Palette.Purple, 3, ShapeKind.Rectangle, Filled: false) { Dashed = true })
            .Add(Text(40, 205, "Plain", TextStyle.Plain, "Segoe UI"))
            .Add(Text(230, 205, "Label", TextStyle.Label, "Georgia"))
            .Add(Text(420, 205, "Outline", TextStyle.Outline, "Impact"))
            .Add(Text(640, 205, "Shadow", TextStyle.Shadow, "Comic Sans MS") with { Italic = true });
        for (int i = 0; i < StampCatalog.All.Count; i++)
        {
            var info = StampCatalog.All[i];
            document = document.Add(new StampAnnotation(new PointD(50 + (i * 68), 330), info.Symbol, info.Color, StickerSize));
        }

        var flat = DocumentFlattener.Flatten(document, new EffectCache());
        ExportService.Export(flat, new ExportRequest(Path.Combine(folder, "decorations.png"), ExportFormat.Png, 90, new PdfExportOptions(), 1));

        var problems = new List<string>();
        int dimmed = flat.GetPixel(880, 12);
        if (!Near(dimmed, Scale(Background, 1 - Dim), 3))
        {
            problems.Add($"outside the spotlight is #{dimmed & 0xFFFFFF:X6}, expected about #{Scale(Background, 1 - Dim) & 0xFFFFFF:X6}");
        }

        if (flat.GetPixel(150, 100) != Background)
        {
            problems.Add("inside the spotlight changed");
        }

        // The badge fill between the symbol and the white rim keeps its full color: stickers sit above the dimming.
        var first = StampCatalog.All[0];
        int badge = flat.GetPixel(50 + (int)(StickerSize / 2 * 0.8), 330);
        if (!Near(badge, first.Color.ToPixel(), 3))
        {
            problems.Add($"sticker fill is #{badge & 0xFFFFFF:X6}, expected #{first.Color.ToPixel() & 0xFFFFFF:X6}");
        }

        int glyphs = StampCatalog.All.Count(info => HasContrastingCenter(flat, document, info));
        if (glyphs != StampCatalog.All.Count)
        {
            problems.Add($"{StampCatalog.All.Count - glyphs} sticker symbols are missing");
        }

        var (inks, gaps) = CountDash(flat, 360, 600, 60, Palette.Blue.ToPixel());
        if (inks == 0 || gaps == 0)
        {
            problems.Add($"the dashed arrow has {inks} drawn and {gaps} gap pixels along its shaft");
        }

        int changedTexts = new[] { 40, 230, 420, 640 }.Count(x => !flat.Crop(new PixelRect(x, 205, 60, 30)).ContentEquals(PixelBuffer.Solid(60, 30, Scale(Background, 1 - Dim))));
        if (changedTexts != 4)
        {
            problems.Add($"only {changedTexts} of 4 text styles were drawn");
        }

        return problems.Count == 0
            ? (true, $"Spotlight dims the rest to {(1 - Dim):P0} and keeps its area untouched; all {StampCatalog.All.Count} stickers show their symbol above the dimming; plain, label, outline and shadow text (4 fonts) and dashed arrow/rectangle render. Saved decorations.png.")
            : (false, string.Join("; ", problems) + ".");
    }

    private static TextAnnotation Text(double x, double y, string text, TextStyle style, string font) =>
        new(new PointD(x, y), text, Palette.Red, 30, Bold: true, style) { FontFamily = font };

    /// <summary>The symbol at a sticker's center is drawn in the contrasting color (white, or black on light badges).</summary>
    private static bool HasContrastingCenter(PixelBuffer flat, EditorDocument document, StampInfo info)
    {
        var stamp = document.Annotations.OfType<StampAnnotation>().First(s => s.Symbol == info.Symbol);
        int expected = (info.Color.IsLight ? Palette.Black : ArgbColor.White).ToPixel();
        int radius = (int)(StickerSize * 0.22);
        int cx = (int)stamp.Center.X, cy = (int)stamp.Center.Y;
        for (int y = cy - radius; y <= cy + radius; y++)
        {
            for (int x = cx - radius; x <= cx + radius; x++)
            {
                if (Near(flat.GetPixel(x, y), expected, 40))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (int Inks, int Gaps) CountDash(PixelBuffer flat, int fromX, int toX, int y, int ink)
    {
        int inks = 0, gaps = 0;
        for (int x = fromX; x < toX; x++)
        {
            int pixel = flat.GetPixel(x, y);
            if (Near(pixel, ink, 40))
            {
                inks++;
            }
            else if (Near(pixel, Scale(Background, 1 - Dim), 6)) // the dimmed background shows between dashes
            {
                gaps++;
            }
        }

        return (inks, gaps);
    }

    private static int Scale(int argb, double factor)
    {
        int r = (int)Math.Round(((argb >> 16) & 0xFF) * factor);
        int g = (int)Math.Round(((argb >> 8) & 0xFF) * factor);
        int b = (int)Math.Round((argb & 0xFF) * factor);
        return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
    }

    private static bool Near(int a, int b, int tolerance) =>
        Math.Abs(((a >> 16) & 0xFF) - ((b >> 16) & 0xFF)) <= tolerance
        && Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)) <= tolerance
        && Math.Abs((a & 0xFF) - (b & 0xFF)) <= tolerance;
}
