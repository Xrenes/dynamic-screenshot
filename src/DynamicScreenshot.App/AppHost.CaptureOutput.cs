using System.Printing;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Text;

namespace DynamicScreenshot.App;

/// <summary>
/// The capture overlay's quick actions, carried out once the overlay has closed: copy, save, print and copy the text.
/// What was drawn on the area is burned into the picture first, exactly as the editor exports it.
/// </summary>
internal sealed partial class AppHost
{
    private async Task RunQuickActionAsync(CaptureResult result)
    {
        switch (result.Action)
        {
            case CaptureAction.Copy:
                await CopyCaptureAsync(result.Document, notify: true, result.Export?.Scale ?? 1);
                break;
            case CaptureAction.Save:
                await SaveCaptureAsync(result.Document, result.SavePath, result.Export);
                break;
            case CaptureAction.Print:
                await PrintCaptureAsync(result.Document);
                break;
            case CaptureAction.CopyText:
                await CopyCaptureTextAsync(result.Document);
                break;
            case CaptureAction.Share:
                await ShareCaptureAsync(result.Document, ShareTargets.Find(result.SavePath));
                break;
        }
    }

    /// <summary>
    /// Shares the screenshot. With the app installed, it goes straight into that app's own share flow, attached:
    /// Telegram's send dialog, a new email, or the Windows share panel (pick the app there). Without the app, its
    /// website opens with the screenshot copied, to paste with Ctrl + V (websites can't be handed a file).
    /// </summary>
    private async Task ShareCaptureAsync(EditorDocument document, ShareTarget? target)
    {
        if (target is null)
        {
            return;
        }

        await CopyCaptureAsync(document, notify: false); // also the fallback: it can always be pasted
        if (ShareTargets.HasApp(target) && await SaveForSharingAsync(document) is { } file)
        {
            bool handed = target.Id switch
            {
                "telegram" => ShareHandoff.SendWithTelegram(file),
                "mail" => await ShareHandoff.EmailAsync(file),
                _ => false,
            };
            if (handed)
            {
                Log.Info($"Shared with {target.Name}: handed to the app with the screenshot attached.");
                return;
            }

            if (await ShareHandoff.ShowShareSheetAsync(file, "Screenshot"))
            {
                Notify($"Share with {target.Name}", $"Pick {target.Name} in the Share panel: the screenshot is attached.");
                return;
            }
        }

        try
        {
            bool app = ShareTargets.Open(target);
            Notify($"Ready to share on {target.Name}", $"The screenshot is copied. Paste it in the {(app ? "app" : "website")} with Ctrl + V.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn($"Opening {target.Name} failed.", ex);
            Warn($"{target.Name} couldn't be opened", "The screenshot is copied: paste it wherever you like.");
        }
    }

    /// <summary>The screenshot (with its marks) as a PNG in a temporary folder, for an app to pick up.</summary>
    private static async Task<string?> SaveForSharingAsync(EditorDocument document)
    {
        try
        {
            string folder = Path.Combine(Path.GetTempPath(), "DynamicScreenshot", "share");
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.EnumerateFiles(folder, "*.png").Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1)))
            {
                File.Delete(old); // yesterday's shared pictures are no longer needed
            }

            string path = Path.Combine(folder, ExportFileNames.Suggest(DateTime.Now, ExportFormat.Png));
            var image = await FlattenAsync(document);
            await ExportService.ExportAsync(image, new ExportRequest(path, ExportFormat.Png, 90, new PdfExportOptions(), 1));
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException or COMException)
        {
            Log.Warn("The screenshot couldn't be saved for sharing.", ex);
            return null;
        }
    }

    private static async Task<PixelBuffer> FlattenAsync(EditorDocument document) =>
        document.Annotations.IsEmpty ? document.Image : await DocumentFlattener.FlattenAsync(document);

    private async Task CopyCaptureAsync(EditorDocument document, bool notify, double scale = 1)
    {
        var image = await FlattenAsync(document);
        if (scale < 0.999)
        {
            image = PixelScaler.Downscale(image, scale); // "Copy at half size" from the copy options
        }
        try
        {
            ClipboardService.CopyImage(image);
        }
        catch (OutOfMemoryException ex)
        {
            Log.Error("The screenshot is too large for the clipboard.", ex);
            Warn("Too large to copy", "Save it as a file instead.");
            return;
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copy to clipboard failed.", ex);
            Warn("The clipboard is busy", "The screenshot wasn't copied. Try again.");
            return;
        }

        if (notify)
        {
            Notify("Copied to clipboard", $"{image.Width:N0} × {image.Height:N0} px");
        }
    }

    private async Task SaveCaptureAsync(EditorDocument document, string? path, CaptureExport? export = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var settings = Settings;
        var format = ExportFileNames.FormatFromPath(path, export?.Format ?? settings.DefaultFormat);
        try
        {
            var image = await FlattenAsync(document);
            bool selectable = export?.SelectableText ?? settings.PdfSelectableText;
            var text = format == ExportFormat.Pdf && selectable && TextRecognizer.IsAvailable
                ? await TryRecognizeAsync(image)
                : null;
            var pdf = export?.Pdf ?? new PdfExportOptions { Layout = settings.PdfLayout, Paper = settings.PdfPaper, Orientation = settings.PdfOrientation };
            int quality = export?.JpegQuality ?? settings.JpegQuality;
            await ExportService.ExportAsync(image, new ExportRequest(path, format, quality, pdf, export?.Scale ?? 1, text));
            Notify("Screenshot saved", path, () => RevealFile(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfLayoutException or ArgumentException or NotSupportedException or OutOfMemoryException or COMException or InvalidOperationException)
        {
            Log.Error($"Saving the capture to {path} failed.", ex);
            Warn("The screenshot couldn't be saved", ex is UnauthorizedAccessException ? "Windows denied access to that folder." : ex.Message);
        }
    }

    private async Task PrintCaptureAsync(EditorDocument document)
    {
        var image = await FlattenAsync(document);
        try
        {
            if (PrintService.Print(image, AppPaths.ProductName))
            {
                Notify("Sent to the printer", $"{image.Width:N0} × {image.Height:N0} px");
            }
        }
        catch (Exception ex) when (ex is PrintDialogException or PrintSystemException or InvalidOperationException or COMException or OutOfMemoryException)
        {
            Log.Error("Printing the capture failed.", ex);
            Warn("The screenshot couldn't be printed", "Check the printer, then try again.");
        }
    }

    /// <summary>Reads the text in the area (with the drawings burned in, so redacted text stays unreadable) and copies it.</summary>
    private async Task CopyCaptureTextAsync(EditorDocument document)
    {
        if (!TextRecognizer.IsAvailable)
        {
            Warn("Text recognition isn't available", "It isn't installed for your Windows language.");
            return;
        }

        RecognizedText? text;
        try
        {
            text = await TextRecognizer.RecognizeAsync(await FlattenAsync(document));
        }
        catch (Exception ex) when (IsRecognitionFailure(ex))
        {
            Log.Error("Text recognition failed.", ex);
            Warn("The text couldn't be read", "Details were written to the log.");
            return;
        }

        if (text is null || text.IsEmpty)
        {
            Notify("No text found", "There was no text to copy in the area.");
            return;
        }

        try
        {
            ClipboardService.CopyText(text.ToPlainText());
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copying the recognized text failed.", ex);
            Warn("The clipboard is busy", "The text wasn't copied. Try again.");
            return;
        }

        int lines = text.Lines.Length;
        Notify("Copied the text", $"{lines} {(lines == 1 ? "line" : "lines")} of text");
    }

    /// <summary>Reads the text for a PDF; if that fails the PDF is still saved, just without selectable text.</summary>
    private static async Task<RecognizedText?> TryRecognizeAsync(PixelBuffer image)
    {
        try
        {
            return await TextRecognizer.RecognizeAsync(image);
        }
        catch (Exception ex) when (IsRecognitionFailure(ex))
        {
            Log.Error("Text recognition failed; saving the PDF without selectable text.", ex);
            return null;
        }
    }

    /// <summary>Failures from Windows text recognition and imaging (WinRT reports most of them as COM errors).</summary>
    private static bool IsRecognitionFailure(Exception ex) =>
        ex is COMException or InvalidOperationException or ArgumentException or OutOfMemoryException or ObjectDisposedException;

    /// <summary>Problems are always shown, even with notifications turned off.</summary>
    private void Warn(string title, string message) => _tray.Notify(title, message, isWarning: true);
}
