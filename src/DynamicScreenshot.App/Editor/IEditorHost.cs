using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Editor;

/// <summary>What an editor window needs from the running app.</summary>
internal interface IEditorHost
{
    AppSettings Settings { get; }

    void StartCapture();

    void Notify(string title, string message, Action? onClick = null);

    void RevealFile(string path);

    /// <summary>Persists the export choices the user just made, so they become the next defaults.</summary>
    void RememberExportChoice(AppSettings updated);
}
