using System.Windows;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Lightshot's action bar under the area, with Dynamic Screenshot's own actions in place of the online ones: copy the
/// text in the area, open it in the editor, print, copy, save and close. Each action finishes the capture with what
/// was drawn on the area; the app then copies, saves, prints or reads it once the overlay is gone. Save asks where
/// first, and cancelling the question keeps the overlay open.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private static readonly ExportFormat[] SaveFormats = [ExportFormat.Png, ExportFormat.Jpeg, ExportFormat.Pdf];

    private void OnCopyTextClick(object sender, RoutedEventArgs e) => CopyText();

    private void OnEditClick(object sender, RoutedEventArgs e) => OpenInEditor();

    private void OnPrintClick(object sender, RoutedEventArgs e) => Print();

    private void OnCopyClick(object sender, RoutedEventArgs e) => CopyToClipboard();

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveAs();

    private void OnCancelClick(object sender, RoutedEventArgs e) => _coordinator.Cancel();

    private void OpenInEditor() => Finish(CaptureAction.Edit);

    private void CopyToClipboard() => Finish(CaptureAction.Copy);

    private void CopyText() => Finish(CaptureAction.CopyText);

    private void Print() => Finish(CaptureAction.Print);

    /// <summary>Ends the capture with the area and what was drawn on it, and hands it on for the chosen action.</summary>
    private void Finish(CaptureAction action, string? savePath = null)
    {
        if (_mode != OverlayMode.Selected)
        {
            return;
        }

        CommitTextEditing();
        var area = _selection.Intersect(MonitorArea);
        if (area.IsEmpty)
        {
            return;
        }

        var start = new EditorStart(_options, _toolInfo?.Tool ?? EditorTool.Select);
        _coordinator.Complete(new CaptureResult(Document.Crop(area), action, ToScreen(area), start, savePath));
    }

    /// <summary>Asks where to save (PNG, JPEG or PDF, starting with the default format), then finishes.</summary>
    private void SaveAs()
    {
        if (_mode != OverlayMode.Selected)
        {
            return;
        }

        CommitTextEditing();
        CloseOptions();
        string folder = SettingsStore.ResolveSaveFolder(_settings);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not create {folder}.", ex);
        }

        var format = _settings.DefaultFormat;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save screenshot",
            InitialDirectory = folder,
            FileName = ExportFileNames.Suggest(DateTime.Now, format),
            Filter = string.Join("|", SaveFormats.Select(f => f.FileFilter())),
            FilterIndex = Math.Max(0, Array.IndexOf(SaveFormats, format)) + 1,
            DefaultExt = format.FileExtension(),
            AddExtension = true,
            OverwritePrompt = true,
        };

        // Owned by the overlay, the dialog shows above it; cancelling it simply returns to the area.
        if (dialog.ShowDialog(this) != true)
        {
            FocusOverlay();
            return;
        }

        // A typed name like "notes.txt" gets the picked format's extension, so the file is what its name says.
        var picked = SaveFormats[Math.Clamp(dialog.FilterIndex - 1, 0, SaveFormats.Length - 1)];
        var (path, _) = ExportFileNames.WithKnownExtension(dialog.FileName, picked);
        Finish(CaptureAction.Save, path);
    }
}
