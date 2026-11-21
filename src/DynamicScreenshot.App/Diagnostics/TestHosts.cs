using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Diagnostics;

/// <summary>Editor host for UI tests: saves into the test folder and records requests instead of acting on them.</summary>
internal sealed class TestEditorHost(string folder) : IEditorHost
{
    public event EventHandler<AppSettings>? SettingsChanged;

    public AppSettings Settings { get; private set; } = new() { SaveFolder = folder, ShowNotifications = false };

    public int CaptureRequests { get; private set; }

    public int SettingsRequests { get; private set; }

    public void StartCapture() => CaptureRequests++;

    public void OpenSettings() => SettingsRequests++;

    public void Notify(string title, string message, Action? onClick = null)
    {
    }

    public void RevealFile(string path)
    {
    }

    public void RememberExportChoice(AppSettings updated) => Apply(updated with { SaveFolder = Settings.SaveFolder });

    /// <summary>Changes settings the way the Settings window would, so open editors react.</summary>
    public void Apply(AppSettings updated)
    {
        Settings = updated.Normalize();
        SettingsChanged?.Invoke(this, Settings);
    }
}

/// <summary>Settings host for UI tests: records what would be applied, never touches the registry or disk.</summary>
internal sealed class TestSettingsHost(AppSettings? settings = null) : ISettingsHost
{
    public AppSettings Settings { get; } = settings ?? new();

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
