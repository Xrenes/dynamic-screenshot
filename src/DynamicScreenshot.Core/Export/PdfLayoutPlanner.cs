using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Export;

public enum PdfLayoutMode
{
    /// <summary>One page exactly the size of the screenshot (limited to 200 inches per side).</summary>
    Continuous,

    /// <summary>Printable pages; long screenshots are split across pages without gaps or overlaps.</summary>
    Multipage,
}

public enum PaperSize
{
    A4,
    Letter,
    Legal,
}

public enum PageOrientation
{
    Auto,
    Portrait,
    Landscape,
}

public sealed record PdfExportOptions
{
    public const double DefaultMarginPoints = 28.35; // 10 mm

    public PdfLayoutMode Layout { get; init; } = PdfLayoutMode.Continuous;

    public PaperSize Paper { get; init; } = PaperSize.A4;

    public PageOrientation Orientation { get; init; } = PageOrientation.Auto;

    public double MarginPoints { get; init; } = DefaultMarginPoints;

    /// <summary>Pixel density used to convert screenshot pixels to physical size (96 = Windows 100%).</summary>
    public double PixelsPerInch { get; init; } = 96;
}

/// <summary>One PDF page: the pixel area it shows and where it is drawn (PDF points, origin bottom-left).</summary>
public sealed record PdfPagePlan(
    PixelRect Source,
    double PageWidth,
    double PageHeight,
    double ImageX,
    double ImageY,
    double ImageWidth,
    double ImageHeight);

public sealed class PdfLayoutException : Exception
{
    public PdfLayoutException(string message)
        : base(message)
    {
    }
}

public static class PdfLayoutPlanner
{
    /// <summary>The PDF page size limit (200 inches) that viewers such as Acrobat enforce.</summary>
    public const double MaxPageSidePoints = 14_400;

    private const double PointsPerInch = 72;

    public static (double Width, double Height) PaperPoints(PaperSize paper) => paper switch
    {
        PaperSize.A4 => (595.276, 841.890),
        PaperSize.Letter => (612, 792),
        PaperSize.Legal => (612, 1008),
        _ => throw new ArgumentOutOfRangeException(nameof(paper), paper, "Unknown paper size."),
    };

    /// <summary>Largest pixel length that still fits one continuous page at native size.</summary>
    public static int MaxContinuousPixels(PdfExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return (int)Math.Floor(MaxPageSidePoints * options.PixelsPerInch / PointsPerInch);
    }

    public static bool FitsOnContinuousPage(int width, int height, PdfExportOptions options)
    {
        int max = MaxContinuousPixels(options);
        return width <= max && height <= max;
    }

    public static IReadOnlyList<PdfPagePlan> Plan(int width, int height, PdfExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Image size must be positive.");
        }

        if (!(options.PixelsPerInch > 0) || double.IsInfinity(options.PixelsPerInch))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Pixels per inch must be a positive number.");
        }

        return options.Layout == PdfLayoutMode.Continuous
            ? PlanContinuous(width, height, options)
            : PlanMultipage(width, height, options);
    }

    private static IReadOnlyList<PdfPagePlan> PlanContinuous(int width, int height, PdfExportOptions options)
    {
        if (!FitsOnContinuousPage(width, height, options))
        {
            throw new PdfLayoutException(
                $"A {width}x{height} px screenshot is larger than the 200-inch PDF page limit " +
                $"({MaxContinuousPixels(options)} px). Use multipage layout instead.");
        }

        double scale = PointsPerInch / options.PixelsPerInch;
        double pageWidth = width * scale;
        double pageHeight = height * scale;
        return [new PdfPagePlan(new PixelRect(0, 0, width, height), pageWidth, pageHeight, 0, 0, pageWidth, pageHeight)];
    }

    private static IReadOnlyList<PdfPagePlan> PlanMultipage(int width, int height, PdfExportOptions options)
    {
        var (pageWidth, pageHeight) = PaperPoints(options.Paper);
        bool landscape = options.Orientation == PageOrientation.Landscape
            || (options.Orientation == PageOrientation.Auto && width > height);
        if (landscape)
        {
            (pageWidth, pageHeight) = (pageHeight, pageWidth);
        }

        double margin = Math.Clamp(double.IsFinite(options.MarginPoints) ? options.MarginPoints : 0, 0, Math.Min(pageWidth, pageHeight) / 4);
        double contentWidth = pageWidth - (2 * margin);
        double contentHeight = pageHeight - (2 * margin);
        double nativeScale = PointsPerInch / options.PixelsPerInch;

        // Fit the width and flow down the pages, unless the image is so wide that it would become tiny;
        // then fit the height and flow across the pages instead.
        double fitWidthScale = Math.Min(nativeScale, contentWidth / width);
        double fitHeightScale = Math.Min(nativeScale, contentHeight / height);
        bool flowAcross = fitWidthScale < 0.5 * fitHeightScale;

        var pages = new List<PdfPagePlan>();
        if (!flowAcross)
        {
            int linesPerPage = Math.Max(1, (int)Math.Floor((contentHeight / fitWidthScale) + 1e-9));
            double drawWidth = width * fitWidthScale;
            double x = margin + ((contentWidth - drawWidth) / 2);
            for (int y = 0; y < height; y += linesPerPage)
            {
                int count = Math.Min(linesPerPage, height - y);
                double drawHeight = count * fitWidthScale;
                pages.Add(new PdfPagePlan(new PixelRect(0, y, width, count), pageWidth, pageHeight, x, pageHeight - margin - drawHeight, drawWidth, drawHeight));
            }
        }
        else
        {
            int columnsPerPage = Math.Max(1, (int)Math.Floor((contentWidth / fitHeightScale) + 1e-9));
            double drawHeight = height * fitHeightScale;
            for (int x0 = 0; x0 < width; x0 += columnsPerPage)
            {
                int count = Math.Min(columnsPerPage, width - x0);
                double drawWidth = count * fitHeightScale;
                pages.Add(new PdfPagePlan(new PixelRect(x0, 0, count, height), pageWidth, pageHeight, margin, pageHeight - margin - drawHeight, drawWidth, drawHeight));
            }
        }

        return pages;
    }
}
