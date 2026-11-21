using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Services;

/// <summary>Copies images to the Windows clipboard as both a bitmap and PNG (for apps that prefer PNG).</summary>
internal static class ClipboardService
{
    private const int MaxAttempts = 6;
    private const int RetryDelayMs = 60;

    public static void CopyImage(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var bitmap = BitmapInterop.ToBitmapSource(image, opaque: true);
        var data = new DataObject();
        data.SetImage(bitmap);

        using var png = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(png);
        data.SetData("PNG", png, autoConvert: false);
        Put(data);
    }

    /// <summary>Copies plain text (e.g. the text recognized in a screenshot).</summary>
    public static void CopyText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        Put(data);
    }

    private static void Put(DataObject data)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(data, copy: true);
                return;
            }
            catch (ExternalException ex) when (attempt < MaxAttempts)
            {
                // Another app holds the clipboard open; it usually lets go within a few milliseconds.
                Log.Warn($"Clipboard busy (attempt {attempt}): {ex.Message}");
                Thread.Sleep(RetryDelayMs);
            }
        }
    }
}
