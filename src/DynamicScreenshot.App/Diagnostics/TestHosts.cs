using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Diagnostics;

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
