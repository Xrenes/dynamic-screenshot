using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Text;

namespace DynamicScreenshot.Core.Tests.Export;

public sealed class RecognizedTextTests
{
    [Fact]
    public void Lines_JoinWords_AndPlainTextJoinsLines()
    {
        var text = Text(Line(("Hello", 10, 20, 50, 16), ("world", 70, 22, 50, 14)), Line(("Second", 10, 60, 60, 16)));

        Assert.Equal("Hello world", text.Lines[0].Text);
        Assert.Equal(new RectD(10, 20, 110, 16), text.Lines[0].Bounds);
        Assert.Equal($"Hello world{Environment.NewLine}Second", text.ToPlainText());
        Assert.Equal(3, text.WordCount);
        Assert.False(text.IsEmpty);
        Assert.True(RecognizedText.Empty.IsEmpty);
    }

    [Fact]
    public void Scaled_ScalesEveryWordBox()
    {
        var text = Text(Line(("Hi", 10, 20, 40, 16)));

        var half = text.Scaled(0.5);

        Assert.Equal(new RectD(5, 10, 20, 8), half.Lines[0].Words[0].Bounds);
        Assert.Same(text, text.Scaled(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.Scaled(0));
    }

    internal static RecognizedText Text(params RecognizedLine[] lines) => new(lines.ToImmutableArray());

    internal static RecognizedLine Line(params (string Text, double X, double Y, double Width, double Height)[] words) =>
        new(words.Select(w => new RecognizedWord(w.Text, new RectD(w.X, w.Y, w.Width, w.Height))).ToImmutableArray());
}

public sealed class PdfTextLayerTests
{
    private static readonly PdfDocumentInfo Info = new("Text", "Dynamic Screenshot", new DateTimeOffset(2026, 11, 21, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Build_PlacesEachWordOverItsPicture_OnAContinuousPage()
    {
        // 96 px per inch on a continuous page: 1 px = 0.75 pt, and PDF y runs upward from the bottom.
        var plans = PdfLayoutPlanner.Plan(400, 200, new PdfExportOptions());
        var text = RecognizedTextTests.Text(RecognizedTextTests.Line(("Hello", 40, 100, 80, 20), ("world", 140, 100, 60, 20)));

        var layer = PdfTextLayer.Build(text, plans);
        var runs = Runs(layer, 0);

        Assert.Equal(["Hello ", "world"], runs.Select(r => r.Text));
        Assert.Equal(30, runs[0].X, 2);         // 40 px * 0.75
        Assert.Equal(105, runs[1].X, 2);        // 140 px * 0.75
        Assert.Equal(15, runs[0].Size, 2);      // line height 20 px * 0.75
        Assert.Equal(63, runs[0].Baseline, 2);  // line top is 150 - 75 = 75 pt; baseline = top - 0.8 * size
        // "Hello " (6 characters) spans from Hello to world: 100 px = 75 pt, at 15 pt per character = 83.33%.
        Assert.Equal(83.33, runs[0].Stretch, 2);
        Assert.Contains("BT 3 Tr", layer.PageContent(0), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_PutsWordsOnThePageThatShowsThem()
    {
        var options = new PdfExportOptions { Layout = PdfLayoutMode.Multipage, Paper = PaperSize.A4 };
        var plans = PdfLayoutPlanner.Plan(800, 4000, options);
        Assert.True(plans.Count > 2);
        int secondPageRow = plans[1].Source.Y + 10;
        var text = RecognizedTextTests.Text(
            RecognizedTextTests.Line(("first", 10, 10, 50, 16)),
            RecognizedTextTests.Line(("second", 10, secondPageRow, 60, 16)));

        var layer = PdfTextLayer.Build(text, plans);

        Assert.Equal(["first"], Runs(layer, 0).Select(r => r.Text));
        Assert.Equal(["second"], Runs(layer, 1).Select(r => r.Text));
        Assert.All(Enumerable.Range(2, plans.Count - 2), page => Assert.Empty(layer.PageContent(page)));
    }

    [Fact]
    public void Build_StartsANewFont_AfterEvery256DistinctCharacters()
    {
        var words = Enumerable.Range(0, 300).Select(i => (char.ConvertFromUtf32(0x4E00 + i), 10.0 + i, 10.0, 8.0, 12.0)).ToArray();
        var text = RecognizedTextTests.Text(RecognizedTextTests.Line(words));
        var plans = PdfLayoutPlanner.Plan(4000, 100, new PdfExportOptions());

        var layer = PdfTextLayer.Build(text, plans);

        Assert.Equal(3, layer.FontCount); // Helvetica for the spaces, then 256 + 44 characters in two Type 3 fonts
        Assert.Equal(PdfTextLayer.CodesPerFont, layer.FontCharacters(1).Count);
        string decoded = string.Concat(Runs(layer, 0).Select(r => r.Text));
        Assert.Equal(string.Join(' ', words.Select(w => w.Item1)), decoded);
    }

    [Fact]
    public void ToUnicodeCMap_MapsCodesToTheirText_IncludingCharactersOutsideTheBasicPlane()
    {
        var text = RecognizedTextTests.Text(RecognizedTextTests.Line(("A😀", 10, 10, 30, 14)));
        var layer = PdfTextLayer.Build(text, PdfLayoutPlanner.Plan(100, 50, new PdfExportOptions()));

        string latin = layer.ToUnicodeCMap(0);
        string other = layer.ToUnicodeCMap(1);

        Assert.Contains("<41> <0041>", latin, StringComparison.Ordinal); // WinAnsi code = the character
        Assert.Contains("<00> <D83DDE00>", other, StringComparison.Ordinal);
        Assert.Contains("/Ordering (UCS)", other, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_WritesNothing_ForEmptyText()
    {
        var layer = PdfTextLayer.Build(RecognizedText.Empty, PdfLayoutPlanner.Plan(100, 50, new PdfExportOptions()));

        Assert.Equal(0, layer.FontCount);
        Assert.Empty(layer.PageContent(0));
    }

    [Fact]
    public void WriteImage_WithText_AddsFontsAndKeepsEveryObjectInTheCrossReference()
    {
        var image = PixelBuffer.Solid(300, 120, unchecked((int)0xFFFFFFFF));
        var text = RecognizedTextTests.Text(RecognizedTextTests.Line(("Selectable", 10, 10, 120, 18), ("text", 140, 10, 50, 18)));
        using var stream = new MemoryStream();

        int pages = PdfWriter.WriteImage(stream, image, new PdfExportOptions(), Info, text);
        string pdf = Encoding.Latin1.GetString(stream.ToArray());

        Assert.Equal(1, pages);
        Assert.Contains("/BaseFont /Helvetica /Encoding /WinAnsiEncoding", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("/Subtype /Type3", pdf, StringComparison.Ordinal); // plain Latin text needs no Type 3 font
        Assert.Contains("/ToUnicode", pdf, StringComparison.Ordinal);
        Assert.Contains("BT 3 Tr", pdf, StringComparison.Ordinal);
        Assert.Contains("/Font << /F0 ", pdf, StringComparison.Ordinal);
        int size = int.Parse(Regex.Match(pdf, @"/Size (\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.Equal(size - 1, Regex.Matches(pdf, @"(?m)^\d+ 0 obj").Count);
        Assert.All(Enumerable.Range(1, size - 1), n => Assert.Contains($"\n{n} 0 obj", pdf, StringComparison.Ordinal));
        AssertCrossReferenceOffsetsPointAtObjects(stream.ToArray(), size);
    }

    [Fact]
    public void WriteImage_WithoutText_IsUnchanged()
    {
        var image = PixelBuffer.Solid(50, 40, unchecked((int)0xFF336699));
        using var plain = new MemoryStream();
        using var empty = new MemoryStream();

        PdfWriter.WriteImage(plain, image, new PdfExportOptions(), Info);
        PdfWriter.WriteImage(empty, image, new PdfExportOptions(), Info, RecognizedText.Empty);

        Assert.Equal(plain.ToArray(), empty.ToArray());
        Assert.DoesNotContain("/Font", Encoding.Latin1.GetString(plain.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_RejectsATextLayerBuiltForOtherPages()
    {
        var plans = PdfLayoutPlanner.Plan(100, 50, new PdfExportOptions());
        var layer = PdfTextLayer.Build(RecognizedTextTests.Text(RecognizedTextTests.Line(("x", 1, 1, 5, 5))), [plans[0], plans[0]]);
        var pages = plans.Select(plan => new PdfImagePage(plan, () => PdfRgbImage.FromPixels(PixelBuffer.Solid(100, 50, 0)))).ToList();

        Assert.Throws<ArgumentException>(() => PdfWriter.Write(new MemoryStream(), pages, Info, layer));
    }

    /// <summary>Reads back the text runs of a page: position, size, stretch and the decoded characters.</summary>
    private static List<(string Text, double X, double Baseline, double Size, double Stretch)> Runs(PdfTextLayer layer, int page)
    {
        var runs = new List<(string, double, double, double, double)>();
        var tokens = Regex.Matches(layer.PageContent(page), @"(?<stretch>[\d.]+) Tz 1 0 0 1 (?<x>-?[\d.]+) (?<y>-?[\d.]+) Tm|/F(?<font>\d+) (?<size>[\d.]+) Tf|<(?<hex>[0-9A-F]*)> Tj");
        string? text = null;
        double x = 0, y = 0, size = 0, stretch = 0;
        int font = 0;
        foreach (Match token in tokens)
        {
            if (token.Groups["stretch"].Success)
            {
                if (text is not null)
                {
                    runs.Add((text, x, y, size, stretch));
                }

                text = string.Empty;
                stretch = Parse(token.Groups["stretch"].Value);
                x = Parse(token.Groups["x"].Value);
                y = Parse(token.Groups["y"].Value);
            }
            else if (token.Groups["font"].Success)
            {
                font = int.Parse(token.Groups["font"].Value, CultureInfo.InvariantCulture);
                size = Parse(token.Groups["size"].Value);
            }
            else
            {
                string hex = token.Groups["hex"].Value;
                for (int i = 0; i < hex.Length; i += 2)
                {
                    text += layer.FontCharacters(font)[Convert.ToByte(hex.Substring(i, 2), 16)].ToString();
                }
            }
        }

        if (text is not null)
        {
            runs.Add((text, x, y, size, stretch));
        }

        return runs;
    }

    private static double Parse(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    private static void AssertCrossReferenceOffsetsPointAtObjects(byte[] pdf, int size)
    {
        string text = Encoding.Latin1.GetString(pdf);
        int xref = text.LastIndexOf("\nxref\n", StringComparison.Ordinal); // not "startxref"
        var entries = Regex.Matches(text[xref..], @"(\d{10}) 00000 n");
        Assert.Equal(size - 1, entries.Count);
        for (int n = 1; n < size; n++)
        {
            int offset = int.Parse(entries[n - 1].Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.StartsWith($"{n} 0 obj", text[offset..], StringComparison.Ordinal);
        }
    }
}
