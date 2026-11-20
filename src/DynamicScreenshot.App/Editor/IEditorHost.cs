using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Editor;

/// <summary>What an editor window needs from the running app.</summary>
internal interface IEditorHost
{
    AppSettings Settings { get; }

    /// <summary>Raised after settings change (toolbar, default style, taskbar visibility, export choices).</summary>
    event EventHandler<AppSettings>? SettingsChanged;

    void StartCapture();

    void OpenSettings();

    void Notify(string title, string message, Action? onClick = null);

    void RevealFile(string path);

    /// <summary>Persists the export choices the user just made, so they become the next defaults.</summary>
    void RememberExportChoice(AppSettings updated);
}
