using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicScreenshot.App.Dialogs;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;

namespace DynamicScreenshot.App.Editor;

/// <summary>Copy, export (PNG/JPEG/PDF), the unsaved-changes prompt and toast messages.</summary>
internal partial class EditorWindow
{
    private bool _savedSinceChange;
    private bool _closeConfirmed;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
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

    private void OnCopy(object sender, RoutedEventArgs e) => CopyToClipboard();

    private void OnExport(object sender, RoutedEventArgs e) => OpenExportPanel();

    private void CopyToClipboard()
    {
        CommitTextEditing();
        try
        {
            ClipboardService.CopyImage(DocumentFlattener.Flatten(Document, Surface.Effects));
            _savedSinceChange = true;
            ShowToast("Copied to clipboard");
        }
        catch (ExternalException ex)
        {
            Log.Warn("Copy to clipboard failed.", ex);
            ShowToast("The clipboard is busy — try again", warning: true);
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
        string folder = SettingsStore.ResolveSaveFolder(_host.Settings);
        string? path = choice.QuickSave
            ? ExportFileNames.MakeUnique(folder, ExportFileNames.Suggest(DateTime.Now, choice.Format), File.Exists)
            : AskForPath(folder, choice.Format);
        if (path is null)
        {
            return;
        }

        ExportSheet.SetBusy(true);
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Background); // let the busy state paint first
            var flattened = DocumentFlattener.Flatten(Document, Surface.Effects);
            var request = new ExportRequest(path, choice.Format, choice.JpegQuality, choice.PdfOptions, choice.Scale);
            int pages = await ExportService.ExportAsync(flattened, request);
            _savedSinceChange = true;
            _host.RememberExportChoice(_host.Settings with
            {
                DefaultFormat = choice.Format,
                JpegQuality = choice.JpegQuality,
                PdfLayout = choice.PdfOptions.Layout,
                PdfPaper = choice.PdfOptions.Paper,
                PdfOrientation = choice.PdfOptions.Orientation,
            });
            CloseExportPanel();
            ShowToast($"Saved {Path.GetFileName(path)}" + (pages > 1 ? $"  ·  {pages} pages" : string.Empty));
            _host.Notify("Screenshot saved", path, () => _host.RevealFile(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfLayoutException or ArgumentException or NotSupportedException or OutOfMemoryException)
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
