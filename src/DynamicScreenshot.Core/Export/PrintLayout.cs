using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Export;

/// <summary>Where a screenshot goes on a printed page: centered within the margins, scaled down to fit, never enlarged.</summary>
public static class PrintLayout
{
    /// <param name="margin">Kept free on every side, in the page's units.</param>
    public static RectD Fit(double imageWidth, double imageHeight, double pageWidth, double pageHeight, double margin)
    {
        if (imageWidth <= 0 || imageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(imageWidth), $"A {imageWidth}x{imageHeight} picture can't be printed.");
        }

        double availableWidth = Math.Max(1, pageWidth - (2 * margin));
        double availableHeight = Math.Max(1, pageHeight - (2 * margin));
        double scale = Math.Min(1, Math.Min(availableWidth / imageWidth, availableHeight / imageHeight));
        double width = imageWidth * scale;
        double height = imageHeight * scale;
        return new RectD((pageWidth - width) / 2, (pageHeight - height) / 2, width, height);
    }
}
