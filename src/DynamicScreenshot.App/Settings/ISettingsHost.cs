using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Settings;

/// <summary>What the settings window needs from the running app.</summary>
internal interface ISettingsHost
{
    AppSettings Settings { get; }

    bool IsHotkeyRegistered { get; }

    /// <summary>Applies and saves settings. Fails (keeping the old shortcut) if the new hotkey is taken.</summary>
    bool TryApply(AppSettings updated, out string? hotkeyError);

    /// <summary>Temporarily releases the global hotkey so the user can press it while recording a new one.</summary>
    void SuspendHotkey();

    void ResumeHotkey();
}
