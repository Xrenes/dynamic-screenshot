using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Services;

/// <summary>Prints a screenshot on one page with the Windows print dialog: centered, scaled down to fit, never enlarged.</summary>
internal static class PrintService
{
    private const double PageMargin = 24; // a quarter inch, in WPF's 1/96-inch units

    /// <summary>Asks for the printer and prints; false when the user cancelled the dialog.</summary>
    public static bool Print(PixelBuffer image, string description)
    {
        ArgumentNullException.ThrowIfNull(image);
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        var place = PrintLayout.Fit(image.Width, image.Height, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight, PageMargin);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(BitmapInterop.ToBitmapSource(image, opaque: true), new Rect(place.X, place.Y, place.Width, place.Height));
        }

        dialog.PrintVisual(visual, description);
        return true;
    }
}
