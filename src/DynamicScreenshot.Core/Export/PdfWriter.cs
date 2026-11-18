using System.Globalization;
using System.Text;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Export;

/// <summary>Raw 8-bit RGB pixels for one PDF image.</summary>
public sealed class PdfRgbImage
{
    public PdfRgbImage(int width, int height, byte[] rgb)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(rgb);
        if (rgb.LongLength != (long)width * height * 3)
        {
            throw new ArgumentException("RGB data length does not match the image size.", nameof(rgb));
        }

        Width = width;
        Height = height;
        Rgb = rgb;
    }

    public int Width { get; }

    public int Height { get; }

    public byte[] Rgb { get; }

    public static PdfRgbImage FromPixels(PixelBuffer pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        var rgb = new byte[pixels.Width * pixels.Height * 3];
        int i = 0;
        foreach (int p in pixels.Pixels)
        {
            rgb[i++] = (byte)(p >> 16);
            rgb[i++] = (byte)(p >> 8);
            rgb[i++] = (byte)p;
        }

        return new PdfRgbImage(pixels.Width, pixels.Height, rgb);
    }
}

/// <summary>A page plan plus a lazy image loader, so only one page's pixels are in memory at a time.</summary>
public sealed record PdfImagePage(PdfPagePlan Plan, Func<PdfRgbImage> LoadImage);

public sealed record PdfDocumentInfo(string Title, string Producer, DateTimeOffset Created);

/// <summary>Minimal, dependency-free PDF 1.7 writer for image-only documents (lossless Flate + PNG predictors).</summary>
public static class PdfWriter
{
    /// <summary>Plans the layout for a screenshot and writes the PDF.</summary>
    public static int WriteImage(Stream output, PixelBuffer image, PdfExportOptions options, PdfDocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(image);
        var plans = PdfLayoutPlanner.Plan(image.Width, image.Height, options);
        var pages = plans
            .Select(plan => new PdfImagePage(plan, () => PdfRgbImage.FromPixels(image.Crop(plan.Source))))
            .ToList();
        Write(output, pages, info);
        return pages.Count;
    }

    public static void Write(Stream output, IReadOnlyList<PdfImagePage> pages, PdfDocumentInfo info)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(info);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        if (pages.Count == 0)
        {
            throw new ArgumentException("At least one page is required.", nameof(pages));
        }

        var writer = new CountingWriter(output);
        int objectCount = 3 + (pages.Count * 3);
        var offsets = new long[objectCount + 1];

        writer.Ascii("%PDF-1.7\n");
        writer.Bytes([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        offsets[1] = writer.Position;
        writer.Ascii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        offsets[2] = writer.Position;
        string kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => Invariant($"{PageObject(i)} 0 R")));
        writer.Ascii(Invariant($"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>\nendobj\n"));

        offsets[3] = writer.Position;
        writer.Ascii(Invariant($"3 0 obj\n<< /Title {TextString(info.Title)} /Producer {TextString(info.Producer)} /CreationDate ({PdfDate(info.Created)}) >>\nendobj\n"));

        for (int i = 0; i < pages.Count; i++)
        {
            WritePage(writer, pages[i], PageObject(i), offsets);
        }

        long xrefPosition = writer.Position;
        var xref = new StringBuilder();
        xref.Append(Invariant($"xref\n0 {objectCount + 1}\n"));
        xref.Append("0000000000 65535 f\r\n");
        for (int i = 1; i <= objectCount; i++)
        {
            xref.Append(Invariant($"{offsets[i]:D10} 00000 n\r\n"));
        }

        xref.Append(Invariant($"trailer\n<< /Size {objectCount + 1} /Root 1 0 R /Info 3 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n"));
        writer.Ascii(xref.ToString());
        output.Flush();
    }

    private static void WritePage(CountingWriter writer, PdfImagePage page, int pageObject, long[] offsets)
    {
        var plan = page.Plan;
        int imageObject = pageObject + 1;
        int contentObject = pageObject + 2;

        offsets[pageObject] = writer.Position;
        writer.Ascii(
            Invariant($"{pageObject} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(plan.PageWidth)} {Num(plan.PageHeight)}] ") +
            Invariant($"/Resources << /XObject << /Im0 {imageObject} 0 R >> >> /Contents {contentObject} 0 R >>\nendobj\n"));

        var image = page.LoadImage() ?? throw new InvalidOperationException("A page image loader returned null.");
        if (image.Width != plan.Source.Width || image.Height != plan.Source.Height)
        {
            throw new InvalidOperationException("A page image does not match its planned size.");
        }

        byte[] data = PngPredictorEncoder.Compress(image);
        offsets[imageObject] = writer.Position;
        writer.Ascii(
            Invariant($"{imageObject} 0 obj\n<< /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} ") +
            "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode " +
            Invariant($"/DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns {image.Width} >> /Length {data.Length} >>\nstream\n"));
        writer.Bytes(data);
        writer.Ascii("\nendstream\nendobj\n");

        string content = Invariant($"q {Num(plan.ImageWidth)} 0 0 {Num(plan.ImageHeight)} {Num(plan.ImageX)} {Num(plan.ImageY)} cm /Im0 Do Q");
        offsets[contentObject] = writer.Position;
        writer.Ascii(Invariant($"{contentObject} 0 obj\n<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n"));
    }

    private static int PageObject(int index) => 4 + (index * 3);

    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>Encodes any text as a UTF-16BE hex string, which every PDF reader accepts.</summary>
    private static string TextString(string? text) =>
        "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text ?? string.Empty)) + ">";

    private static string PdfDate(DateTimeOffset value)
    {
        var offset = value.Offset;
        char sign = offset < TimeSpan.Zero ? '-' : '+';
        var magnitude = offset.Duration();
        return Invariant($"D:{value:yyyyMMddHHmmss}{sign}{magnitude.Hours:D2}'{magnitude.Minutes:D2}'");
    }

    private sealed class CountingWriter(Stream stream)
    {
        public long Position { get; private set; }

        public void Ascii(string text) => Bytes(Encoding.ASCII.GetBytes(text));

        public void Bytes(ReadOnlySpan<byte> bytes)
        {
            stream.Write(bytes);
            Position += bytes.Length;
        }
    }
}
