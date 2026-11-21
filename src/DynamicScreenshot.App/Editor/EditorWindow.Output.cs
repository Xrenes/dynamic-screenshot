using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicScreenshot.App.Dialogs;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Text;

namespace DynamicScreenshot.App.Editor;

/// <summary>Copy, copy text, export (PNG/JPEG/PDF with selectable text), the unsaved-changes prompt and toasts.</summary>
internal partial class EditorWindow
{
    private bool _savedSinceChange;
    private bool _closeConfirmed;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (IsBusy && !_closeConfirmed)
        {
            e.Cancel = true; // a save or copy is still running; closing now could leave a half-written file
            return;
        }

        CommitTextEditing();
        if (_closeConfirmed || _savedSinceChange)
        {
            return;
        }

        e.Cancel = true;
        Dispatcher.InvokeAsync(() =>
        {
            bool discard = MessageDialog.Show(
                this,
                "Close without saving?",
                "This screenshot hasn't been saved or copied yet. If you close the editor now, it will be lost.",
                primary: "Close",
                secondary: "Keep editing",
                danger: true);
            if (discard)
            {
                _closeConfirmed = true;
                Close();
            }
        });
    }

    private void OnCopy(object sender, RoutedEventArgs e) => _ = CopyToClipboardAsync();

    private void OnExport(object sender, RoutedEventArgs e) => OpenExportPanel();

    private void OnCopyText(object sender, RoutedEventArgs e) => _ = CopyTextAsync();

    private async Task CopyToClipboardAsync()
    {
        if (IsBusy)
        {
            return;
        }

        Core.Imaging.PixelBuffer image;
        try
        {
            image = await RunBusyAsync("Copying the screenshot…", busy =>
                DocumentFlattener.FlattenAsync(Document, Surface.Effects, Stage(busy, "Preparing the image")));
        }
        catch (Exception ex) when (ex is OutOfMemoryException or COMException or InvalidOperationException or ArgumentException)
        {
            Log.Error("Preparing the screenshot for the clipboard failed.", ex);
            ShowToast("The screenshot couldn't be copied", warning: true);
            return;
        }

        try
        {
            ClipboardService.CopyImage(image);
        }
        catch (OutOfMemoryException ex)
        {
            Log.Error("The screenshot is too large for the clipboard.", ex);
            ShowToast("Too large to copy — save it as a file instead", warning: true);
            return;
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copy to clipboard failed.", ex);
            ShowToast("The clipboard is busy — try again", warning: true);
            return;
        }

        _savedSinceChange = true;
        ShowToast("Copied to clipboard");
    }

    /// <summary>Reads the text in the screenshot (Windows text recognition, on this PC) and copies it.</summary>
    private async Task CopyTextAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (!TextRecognizer.IsAvailable)
        {
            ShowToast("Text recognition isn't installed for your Windows language", warning: true);
            return;
        }

        RecognizedText? text;
        try
        {
            text = await RunBusyAsync("Reading the text…", async busy =>
            {
                var image = await DocumentFlattener.FlattenAsync(Document, Surface.Effects, Stage(busy, "Preparing the image"));
                return await TextRecognizer.RecognizeAsync(image, Stage(busy, "Recognizing text"));
            });
        }
        catch (Exception ex) when (IsRecognitionFailure(ex))
        {
            Log.Error("Text recognition failed.", ex);
            ShowToast("The text couldn't be read", warning: true);
            return;
        }

        if (text is null || text.IsEmpty)
        {
            ShowToast("No text found in this screenshot", warning: true);
            return;
        }

        try
        {
            ClipboardService.CopyText(text.ToPlainText());
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copying the recognized text failed.", ex);
            ShowToast("The clipboard is busy — try again", warning: true);
            return;
        }

        int lines = text.Lines.Length;
        ShowToast($"Copied the text ({lines} {(lines == 1 ? "line" : "lines")})");
    }

    /// <summary>Failures from Windows text recognition and imaging (WinRT reports most of them as COM errors).</summary>
    private static bool IsRecognitionFailure(Exception ex) =>
        ex is COMException or InvalidOperationException or ArgumentException or OutOfMemoryException or ObjectDisposedException;

    /// <summary>Reads the text for a PDF; if recognition fails the PDF is still saved, just without selectable text.</summary>
    private static async Task<(RecognizedText? Text, bool Failed)> TryRecognizeAsync(Core.Imaging.PixelBuffer image, IProgress<double> progress)
    {
        try
        {
            return (await TextRecognizer.RecognizeAsync(image, progress), false);
        }
        catch (Exception ex) when (IsRecognitionFailure(ex))
        {
            Log.Error("Text recognition failed; saving the PDF without selectable text.", ex);
            return (null, true);
        }
    }

    private void OpenExportPanel()
    {
        CommitTextEditing();
        CloseFlyout();
        ExportSheet.Configure(Document.Width, Document.Height, _host.Settings);
        ExportOverlay.Visibility = Visibility.Visible;
    }

    private void CloseExportPanel() => ExportOverlay.Visibility = Visibility.Collapsed;

    private async void OnExportRequested(object? sender, ExportChoice choice)
    {
        if (IsBusy)
        {
            return;
        }

        string folder = SettingsStore.ResolveSaveFolder(_host.Settings);
        string? path = choice.QuickSave
            ? ExportFileNames.MakeUnique(folder, ExportFileNames.Suggest(DateTime.Now, choice.Format), File.Exists)
            : AskForPath(folder, choice.Format);
        if (path is null)
        {
            return;
        }

        bool readText = choice.Format == ExportFormat.Pdf && choice.SelectableText && TextRecognizer.IsAvailable;
        string title = choice.Format switch
        {
            ExportFormat.Pdf => readText ? "Saving the PDF with selectable text…" : "Saving the PDF…",
            ExportFormat.Jpeg => "Saving the JPEG…",
            _ => "Saving the PNG…",
        };

        ExportSheet.SetBusy(true);
        bool textFailed = false;
        try
        {
            int pages = await RunBusyAsync(title, async busy =>
            {
                var flattened = await DocumentFlattener.FlattenAsync(Document, Surface.Effects, Stage(busy, "Preparing the image"));
                RecognizedText? text = null;
                if (readText)
                {
                    (text, textFailed) = await TryRecognizeAsync(flattened, Stage(busy, "Reading the text"));
                }

                busy.Report(new BusyStatus(choice.Format == ExportFormat.Pdf ? "Writing the PDF" : "Writing the file"));
                var request = new ExportRequest(path, choice.Format, choice.JpegQuality, choice.PdfOptions, choice.Scale, text);
                return await ExportService.ExportAsync(flattened, request);
            });
            _savedSinceChange = true;
            _host.RememberExportChoice(_host.Settings with
            {
                DefaultFormat = choice.Format,
                JpegQuality = choice.JpegQuality,
                PdfLayout = choice.PdfOptions.Layout,
                PdfPaper = choice.PdfOptions.Paper,
                PdfOrientation = choice.PdfOptions.Orientation,
                PdfSelectableText = choice.Format == ExportFormat.Pdf ? choice.SelectableText : _host.Settings.PdfSelectableText,
            });
            CloseExportPanel();
            ShowToast(textFailed
                ? $"Saved {Path.GetFileName(path)} — the text couldn't be read, so it isn't selectable"
                : $"Saved {Path.GetFileName(path)}" + (pages > 1 ? $"  ·  {pages} pages" : string.Empty), warning: textFailed);
            _host.Notify("Screenshot saved", path, () => _host.RevealFile(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfLayoutException or ArgumentException or NotSupportedException or OutOfMemoryException or COMException or InvalidOperationException)
        {
            Log.Error($"Export to {path} failed.", ex);
            ExportSheet.ShowError(ex is UnauthorizedAccessException
                ? "Windows denied access to that folder. Choose another location."
                : $"The file couldn't be saved: {ex.Message}");
        }
        finally
        {
            ExportSheet.SetBusy(false);
        }
    }

    private string? AskForPath(string folder, ExportFormat format)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not create {folder}.", ex);
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save screenshot",
            InitialDirectory = folder,
            FileName = ExportFileNames.Suggest(DateTime.Now, format),
            Filter = format.FileFilter(),
            DefaultExt = format.FileExtension(),
            AddExtension = true,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void ShowToast(string message, bool warning = false)
    {
        ToastText.Text = message;
        ToastIcon.Data = (Geometry)FindResource(warning ? "Icon.Warning" : "Icon.Check");
        ToastIcon.Foreground = (Brush)FindResource(warning ? "Brush.Warning" : "Brush.Success");
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2000))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2400))));
        Toast.BeginAnimation(OpacityProperty, fade);
    }
}
