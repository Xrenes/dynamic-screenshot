using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>Editor host for UI tests: saves into the test folder and records requests instead of acting on them.</summary>
internal sealed class TestEditorHost(string folder) : IEditorHost
{
    public AppSettings Settings { get; private set; } = new() { SaveFolder = folder, ShowNotifications = false };

    public int CaptureRequests { get; private set; }

    public void StartCapture() => CaptureRequests++;

    public void Notify(string title, string message, Action? onClick = null)
    {
    }

    public void RevealFile(string path)
    {
    }

    public void RememberExportChoice(AppSettings updated) => Settings = updated with { SaveFolder = Settings.SaveFolder };
}

/// <summary>Settings host for UI tests: records what would be applied, never touches the registry or disk.</summary>
internal sealed class TestSettingsHost : ISettingsHost
{
    public AppSettings Settings { get; } = new();

    public bool IsHotkeyRegistered => true;

    public AppSettings? Applied { get; private set; }

    public int Suspensions { get; private set; }

    public bool TryApply(AppSettings updated, out string? hotkeyError)
    {
        Applied = updated;
        hotkeyError = null;
        return true;
    }

    public void SuspendHotkey() => Suspensions++;

    public void ResumeHotkey()
    {
    }
}
