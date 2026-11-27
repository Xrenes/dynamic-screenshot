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
                await CopyCaptureAsync(result.Document, notify: true);
                break;
            case CaptureAction.Save:
                await SaveCaptureAsync(result.Document, result.SavePath);
                break;
            case CaptureAction.Print:
                await PrintCaptureAsync(result.Document);
                break;
            case CaptureAction.CopyText:
                await CopyCaptureTextAsync(result.Document);
                break;
        }
    }

    private static async Task<PixelBuffer> FlattenAsync(EditorDocument document) =>
        document.Annotations.IsEmpty ? document.Image : await DocumentFlattener.FlattenAsync(document);

    private async Task CopyCaptureAsync(EditorDocument document, bool notify)
    {
        var image = await FlattenAsync(document);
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

    private async Task SaveCaptureAsync(EditorDocument document, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var settings = Settings;
        var format = ExportFileNames.FormatFromPath(path, settings.DefaultFormat);
        try
        {
            var image = await FlattenAsync(document);
            var text = format == ExportFormat.Pdf && settings.PdfSelectableText && TextRecognizer.IsAvailable
                ? await TryRecognizeAsync(image)
                : null;
            var pdf = new PdfExportOptions { Layout = settings.PdfLayout, Paper = settings.PdfPaper, Orientation = settings.PdfOrientation };
            await ExportService.ExportAsync(image, new ExportRequest(path, format, settings.JpegQuality, pdf, 1, text));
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
