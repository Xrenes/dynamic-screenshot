using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Controls;
using DynamicScreenshot.App.Services;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>
/// The share icons draw from their logo shapes (none falls back to a lettered badge), at the overlay's size on its
/// dark panel and at the Settings size on a light card. Saves share-icons.png to look at. No mouse or keyboard input.
/// </summary>
internal static class ShareIconChecks
{
    public static (bool Passed, string Details) Run(string folder)
    {
        var missing = new List<string>();
        var sheet = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(0x23, 0x25, 0x2B)) };
        foreach (double size in new[] { 44.0, 26.0 })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12) };
            if (size < 30)
            {
                row.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
            }

            foreach (var target in ShareTargets.All)
            {
                var icon = ShareIcon.Create(target, size);
                if (icon is not Border { Child: Viewbox })
                {
                    missing.Add(target.Name);
                }

                icon.Margin = new Thickness(8);
                row.Children.Add(icon);
            }

            sheet.Children.Add(row);
        }

        sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        sheet.Arrange(new Rect(sheet.DesiredSize));
        const double Scale = 2;
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(sheet.DesiredSize.Width * Scale), (int)Math.Ceiling(sheet.DesiredSize.Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(sheet);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(folder, "share-icons.png");
        using (var stream = File.Create(path))
        {
            encoder.Save(stream);
        }

        int distinct = DistinctColors(bitmap);
        bool passed = missing.Count == 0 && distinct > 50;
        return (passed, missing.Count == 0
            ? $"All {ShareTargets.All.Count} share icons draw from their logos ({distinct} colors). Saved share-icons.png."
            : $"No logo for: {string.Join(", ", missing)}. Saved share-icons.png.");
    }

    private static int DistinctColors(BitmapSource bitmap)
    {
        int stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        var colors = new HashSet<int>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            colors.Add(BitConverter.ToInt32(pixels, i));
        }

        return colors.Count;
    }
}
