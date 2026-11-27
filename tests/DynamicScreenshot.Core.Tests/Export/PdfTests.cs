using System.Globalization;
using System.IO.Compression;
using System.Text;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Tests.Export;

public sealed class PdfLayoutPlannerTests
{
    [Fact]
    public void Continuous_UsesNativeSizeOnOnePage()
    {
        var pages = PdfLayoutPlanner.Plan(800, 600, new PdfExportOptions());

        var page = Assert.Single(pages);
        Assert.Equal(600, page.PageWidth, 3);
        Assert.Equal(450, page.PageHeight, 3);
        Assert.Equal(new PixelRect(0, 0, 800, 600), page.Source);
    }

    [Fact]
    public void Continuous_RejectsImagesTallerThan200Inches()
    {
        var options = new PdfExportOptions();

        Assert.Equal(19_200, PdfLayoutPlanner.MaxContinuousPixels(options));
        Assert.True(PdfLayoutPlanner.FitsOnContinuousPage(900, 19_200, options));
        Assert.False(PdfLayoutPlanner.FitsOnContinuousPage(900, 19_201, options));
        Assert.Throws<PdfLayoutException>(() => PdfLayoutPlanner.Plan(900, 19_201, options));
    }

    [Theory]
    [InlineData(PaperSize.A4, 595.276, 841.89)]
    [InlineData(PaperSize.Letter, 612, 792)]
    [InlineData(PaperSize.Legal, 612, 1008)]
    public void Multipage_SplitsTallImagesWithoutGapsOrOverlaps(PaperSize paper, double width, double height)
    {
        var options = new PdfExportOptions { Layout = PdfLayoutMode.Multipage, Paper = paper };

        var pages = PdfLayoutPlanner.Plan(900, 5000, options);

        Assert.True(pages.Count > 1);
        int expectedTop = 0;
        foreach (var page in pages)
        {
            Assert.Equal(width, page.PageWidth, 2);
            Assert.Equal(height, page.PageHeight, 2);
            Assert.Equal(expectedTop, page.Source.Y);
            Assert.Equal(900, page.Source.Width);
            Assert.True(page.ImageX >= options.MarginPoints - 0.01);
            Assert.True(page.ImageY >= options.MarginPoints - 0.01);
            Assert.True(page.ImageX + page.ImageWidth <= page.PageWidth - options.MarginPoints + 0.01);
            expectedTop = page.Source.Bottom;
        }

        Assert.Equal(5000, expectedTop);
    }

    [Fact]
    public void Multipage_AutoOrientation_UsesLandscapeForWideImages()
    {
        var options = new PdfExportOptions { Layout = PdfLayoutMode.Multipage };

        var page = PdfLayoutPlanner.Plan(1920, 1080, options)[0];

        Assert.True(page.PageWidth > page.PageHeight);
    }

    [Fact]
    public void Multipage_FlowsAcrossPages_ForVeryWideImages()
    {
        var options = new PdfExportOptions { Layout = PdfLayoutMode.Multipage };

        var pages = PdfLayoutPlanner.Plan(8000, 600, options);

        Assert.True(pages.Count > 1);
        int expectedLeft = 0;
        foreach (var page in pages)
        {
            Assert.Equal(expectedLeft, page.Source.X);
            Assert.Equal(600, page.Source.Height);
            expectedLeft = page.Source.Right;
        }

        Assert.Equal(8000, expectedLeft);
    }

    [Fact]
    public void Plan_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfLayoutPlanner.Plan(0, 10, new PdfExportOptions()));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfLayoutPlanner.Plan(10, 10, new PdfExportOptions { PixelsPerInch = 0 }));
    }
}

public sealed class PdfWriterTests
{
    private static readonly PdfDocumentInfo Info = new("Test (shot) ✓", "Dynamic Screenshot", new DateTimeOffset(2026, 11, 18, 14, 30, 5, TimeSpan.FromHours(6)));

    [Fact]
    public void WriteImage_ProducesAConsistentCrossReferenceTable()
    {
        var pdf = Write(TestImages.Document(300, 200), new PdfExportOptions());
        string text = Encoding.Latin1.GetString(pdf);

        Assert.StartsWith("%PDF-1.7", text);
        Assert.EndsWith("%%EOF\n", text);
        int startxref = text.LastIndexOf("startxref\n", StringComparison.Ordinal);
        int xref = int.Parse(text[(startxref + 10)..].Split('\n')[0], CultureInfo.InvariantCulture);
        Assert.StartsWith("xref", text[xref..]);

        var lines = text[xref..].Split('\n');
        int count = int.Parse(lines[1].Split(' ')[1], CultureInfo.InvariantCulture);
        for (int i = 1; i < count; i++)
        {
            int offset = int.Parse(lines[2 + i][..10], CultureInfo.InvariantCulture);
            Assert.StartsWith($"{i} 0 obj", text[offset..]);
        }

        Assert.Contains("/CreationDate (D:20261118143005+06'00')", text);
    }

    [Fact]
    public void WriteImage_EmbedsTheImageLosslessly()
    {
        var image = TestImages.Document(123, 77, seed: 5);

        var pdf = Write(image, new PdfExportOptions());
        var rgb = DecodeFirstImage(pdf, image.Width, image.Height);

        Assert.Equal(PdfRgbImage.FromPixels(image).Rgb, rgb);
    }

    [Fact]
    public void WriteImage_WritesOnePagePerPlannedSlice()
    {
        var options = new PdfExportOptions { Layout = PdfLayoutMode.Multipage };
        var image = TestImages.Document(400, 3000);
        int planned = PdfLayoutPlanner.Plan(image.Width, image.Height, options).Count;

        string text = Encoding.Latin1.GetString(Write(image, options));

        Assert.Contains($"/Count {planned}", text);
        Assert.Equal(planned, CountOccurrences(text, "/Type /Page /Parent"));
    }

    [Fact]
    public void Write_RejectsEmptyDocumentsAndBadImages()
    {
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentException>(() => PdfWriter.Write(stream, [], Info));
        Assert.Throws<ArgumentException>(() => new PdfRgbImage(2, 2, new byte[5]));
    }

    private static byte[] Write(PixelBuffer image, PdfExportOptions options)
    {
        using var stream = new MemoryStream();
        PdfWriter.WriteImage(stream, image, options, Info);
        return stream.ToArray();
    }

    private static byte[] DecodeFirstImage(byte[] pdf, int width, int height)
    {
        string text = Encoding.Latin1.GetString(pdf);
        int image = text.IndexOf("/Subtype /Image", StringComparison.Ordinal);
        int lengthAt = text.IndexOf("/Length ", image, StringComparison.Ordinal) + 8;
        int length = int.Parse(text[lengthAt..].Split(' ', '>')[0], CultureInfo.InvariantCulture);
        int dataStart = text.IndexOf("stream\n", lengthAt, StringComparison.Ordinal) + 7;

        using var input = new MemoryStream(pdf, dataStart, length);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return Unfilter(output.ToArray(), width * 3, height);
    }

    private static byte[] Unfilter(byte[] data, int rowLength, int height)
    {
        var result = new byte[rowLength * height];
        var previous = new byte[rowLength];
        for (int y = 0; y < height; y++)
        {
            int filter = data[y * (rowLength + 1)];
            var row = new byte[rowLength];
            for (int i = 0; i < rowLength; i++)
            {
                byte raw = data[(y * (rowLength + 1)) + 1 + i];
                byte left = i >= 3 ? row[i - 3] : (byte)0;
                byte upLeft = i >= 3 ? previous[i - 3] : (byte)0;
                byte predicted = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => previous[i],
                    4 => Paeth(left, previous[i], upLeft),
                    _ => throw new InvalidDataException($"Unexpected filter {filter}"),
                };
                row[i] = unchecked((byte)(raw + predicted));
            }

            row.CopyTo(result, y * rowLength);
            previous = row;
        }

        return result;
    }

    private static byte Paeth(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}

public sealed class ExportFileNamesTests
{
    [Fact]
    public void Suggest_UsesTimestampAndExtension()
    {
        var name = ExportFileNames.Suggest(new DateTime(2026, 11, 18, 9, 5, 3), ExportFormat.Jpeg);

        Assert.Equal("screenshot-20261118-090503.jpg", name);
    }

    [Fact]
    public void MakeUnique_AddsACounter_WhenTheFileExists()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine("C:\\shots", "a.png"),
            Path.Combine("C:\\shots", "a (2).png"),
        };

        Assert.Equal(Path.Combine("C:\\shots", "b.png"), ExportFileNames.MakeUnique("C:\\shots", "b.png", taken.Contains));
        Assert.Equal(Path.Combine("C:\\shots", "a (3).png"), ExportFileNames.MakeUnique("C:\\shots", "a.png", taken.Contains));
    }

    [Theory]
    [InlineData("C:\\shots\\a.png", ExportFormat.Png)]
    [InlineData("C:\\shots\\a.JPG", ExportFormat.Jpeg)]
    [InlineData("C:\\shots\\a.jpeg", ExportFormat.Jpeg)]
    [InlineData("C:\\shots\\a.Pdf", ExportFormat.Pdf)]
    [InlineData("C:\\shots\\a.bmp", ExportFormat.Pdf)]
    [InlineData("C:\\shots\\a", ExportFormat.Pdf)]
    public void FormatFromPath_FollowsTheExtension_OrFallsBack(string path, ExportFormat expected) =>
        Assert.Equal(expected, ExportFileNames.FormatFromPath(path, ExportFormat.Pdf));

    [Theory]
    [InlineData("C:\\shots\\a.png", ExportFormat.Jpeg, "C:\\shots\\a.png", ExportFormat.Png)]
    [InlineData("C:\\shots\\a.JPEG", ExportFormat.Png, "C:\\shots\\a.JPEG", ExportFormat.Jpeg)]
    [InlineData("C:\\shots\\notes.txt", ExportFormat.Png, "C:\\shots\\notes.txt.png", ExportFormat.Png)]
    [InlineData("C:\\shots\\report", ExportFormat.Pdf, "C:\\shots\\report.pdf", ExportFormat.Pdf)]
    public void WithKnownExtension_NeverWritesOneFormatUnderAnotherName(string path, ExportFormat chosen, string expectedPath, ExportFormat expectedFormat) =>
        Assert.Equal((expectedPath, expectedFormat), ExportFileNames.WithKnownExtension(path, chosen));
}
