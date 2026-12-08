using System.Diagnostics;
using System.Windows;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Dialogs;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App;

/// <summary>
/// The running app: tray icon, global hotkey, settings, capture sessions and editor windows. It lives in the
/// notification area: its windows have no taskbar buttons (unless chosen in Settings), and a left-click on the
/// icon brings open editors back, or, with none open, shows Settings (or starts a capture, if chosen).
/// </summary>
internal sealed partial class AppHost : IEditorHost, ISettingsHost, IDisposable
{
    private readonly SettingsStore _store;
    private readonly TrayIcon _tray;
    private readonly HotkeyManager _hotkeys;
    private readonly CaptureCoordinator _capture = new();
    private readonly List<EditorWindow> _editors = [];
    private SettingsWindow? _settingsWindow;
    private bool _trayHintShown;
    private bool _disposed;

    /// <param name="store">Where settings are kept; tests pass a store in a temporary folder.</param>
    public AppHost(SettingsStore? store = null)
    {
        _store = store ?? new SettingsStore();
        Settings = _store.Load();
        _tray = new TrayIcon(EditorMenuEntries);
        _tray.Clicked += (_, _) => OnTrayClicked();
        _tray.CaptureRequested += (_, _) => StartCapture();
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.OpenFolderRequested += (_, _) => OpenSaveFolder();
        _tray.ExitRequested += (_, _) => Exit();
        _tray.UpdateCheckRequested += (_, _) => _ = CheckForUpdatesAsync(manual: true);
        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += (_, _) => StartCapture();
        _capture.Completed += OnCaptureCompleted;
        _capture.SettingsRequested += (_, _) => ShowSettings();
        _capture.Failed += (_, message) => _tray.Notify("Capture failed", message, isWarning: true);
    }

    public event EventHandler<AppSettings>? SettingsChanged;

    public AppSettings Settings { get; private set; }

    public bool IsHotkeyRegistered => _hotkeys.Current is not null;

    /// <summary>The open editor windows, including ones hidden in the notification area.</summary>
    internal IReadOnlyList<EditorWindow> Editors => _editors;

    internal SettingsWindow? SettingsWindow => _settingsWindow;

    public void Start(bool quiet)
    {
        Log.Info("Dynamic Screenshot started.");
        RegisterHotkey(Settings.Hotkey, notifyOnFailure: true);
        SyncStartupRegistration();
        Updater.CleanUp();
        if (Updater.TakeWhatsNew() is { } updated)
        {
            Log.Info($"Updated to {updated.Release.Tag}.");
            _ = ShowWhatsNewAsync(updated.Release, updated.From);
        }

        _ = CheckForUpdatesLaterAsync();
        if (Settings.ShowWelcome && !quiet)
        {
            Notify("Dynamic Screenshot is running", $"Press {Settings.Hotkey} to capture. Click the icon in the notification area (^) for settings.");
            SaveSettings(Settings with { ShowWelcome = false });
        }
    }

    public void StartCapture()
    {
        try
        {
            _capture.Start(Settings);
        }
        catch (Exception ex)
        {
            Log.Error("Could not start a capture.", ex);
            _tray.Notify("Capture failed", "The screen could not be captured. Details were written to the log.", isWarning: true);
        }
    }

    /// <summary>Left-click on the tray icon: open editors come back first; otherwise Settings (or a capture).</summary>
    internal void OnTrayClicked()
    {
        if (_editors.Count > 0)
        {
            ShowEditors();
            return;
        }

        if (Settings.TrayClick == TrayClickAction.Capture)
        {
            StartCapture();
        }
        else
        {
            ShowSettings();
        }
    }

    internal EditorWindow OpenEditor(PixelBuffer image, PixelRect screenArea) => OpenEditor(EditorDocument.Create(image), screenArea);

    /// <summary>Opens a screenshot (with anything drawn on it) and carries on with the overlay's tool, if given.</summary>
    internal EditorWindow OpenEditor(EditorDocument document, PixelRect screenArea, EditorStart? start = null)
    {
        var editor = new EditorWindow(document, this, screenArea, start);
        editor.HiddenToTray += OnEditorHiddenToTray;
        editor.Closed += (_, _) => _editors.Remove(editor);
        _editors.Add(editor);
        editor.Show();
        editor.Activate();
        return editor;
    }

    public void Notify(string title, string message, Action? onClick = null)
    {
        if (Settings.ShowNotifications)
        {
            _tray.Notify(title, message, isWarning: false, onClick);
        }
    }

    public void RevealFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn($"Could not show {path} in Explorer.", ex);
        }
    }

    public void RememberExportChoice(AppSettings updated)
    {
        if (updated != Settings)
        {
            SaveSettings(updated.Normalize());
        }
    }

    public bool TryApply(AppSettings updated, out string? hotkeyError)
    {
        hotkeyError = null;
        var normalized = updated.Normalize();
        if (normalized.Hotkey != Settings.Hotkey || _hotkeys.Current is null)
        {
            if (!_hotkeys.TryRegister(normalized.Hotkey, out hotkeyError))
            {
                RegisterHotkey(Settings.Hotkey, notifyOnFailure: false); // keep the previous shortcut working
                return false;
            }

            _tray.SetHotkeyText(normalized.Hotkey.ToString());
        }

        SaveSettings(normalized);
        SyncStartupRegistration();
        return true;
    }

    public void SuspendHotkey() => _hotkeys.Unregister();

    public void ResumeHotkey() => RegisterHotkey(Settings.Hotkey, notifyOnFailure: false);

    public void OpenSettings() => ShowSettings();

    public void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.BringToFront();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.BringToFront();
    }

    public void OpenSaveFolder()
    {
        string folder = SettingsStore.ResolveSaveFolder(Settings);
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                                       or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"Could not open {folder}.", ex);
            _tray.Notify("Folder unavailable", $"Could not open {folder}.", isWarning: true);
        }
    }

    public void Exit()
    {
        Log.Info("Exit requested from the tray.");
        if (!ConfirmDiscardingUnsavedEditors())
        {
            return;
        }

        foreach (var editor in _editors.ToList())
        {
            editor.DiscardAndClose();
        }

        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _hotkeys.Dispose();
        _tray.Dispose();
    }

    private void ShowEditors()
    {
        foreach (var editor in _editors.ToList())
        {
            editor.ShowFromTray();
        }
    }

    private IReadOnlyList<TrayMenuEntry> EditorMenuEntries() => _editors
        .Select(editor => new TrayMenuEntry($"Show editor  ({editor.Document.Width:N0} × {editor.Document.Height:N0})", editor.ShowFromTray))
        .ToList();

    /// <summary>The first time an editor hides in the tray, say where it went (even with notifications off).</summary>
    private void OnEditorHiddenToTray(object? sender, EventArgs e)
    {
        if (_trayHintShown)
        {
            return;
        }

        _trayHintShown = true;
        _tray.Notify(
            "The editor is still open",
            "It's in the notification area. Click the Dynamic Screenshot icon (next to the clock, or under the ^ arrow) to bring it back.",
            isWarning: false,
            ShowEditors);
    }

    /// <summary>Exiting closes every editor; ask first when some screenshots were never saved or copied.</summary>
    private bool ConfirmDiscardingUnsavedEditors()
    {
        var unsaved = _editors.Where(editor => editor.HasUnsavedWork).ToList();
        if (unsaved.Count == 0)
        {
            return true;
        }

        ShowEditors();
        string message = unsaved.Count == 1
            ? "One screenshot hasn't been saved or copied yet. Exiting closes it."
            : $"{unsaved.Count} screenshots haven't been saved or copied yet. Exiting closes them.";
        return MessageDialog.Show(unsaved[^1], "Exit Dynamic Screenshot?", message, primary: "Exit", secondary: "Keep editing", danger: true);
    }

    /// <summary>
    /// The overlay closed with a result: open it in the editor (Enter, Done), or carry out the quick action picked on
    /// the action bar (copy, save, print, copy text).
    /// </summary>
    private async void OnCaptureCompleted(object? sender, CaptureResult result)
    {
        try
        {
            if (result.Action != CaptureAction.Edit)
            {
                await RunQuickActionAsync(result);
                return;
            }

            if (Settings.CopyToClipboardOnCapture)
            {
                await CopyCaptureAsync(result.Document, notify: false);
            }

            OpenEditor(result.Document, result.ScreenArea, result.Start);
        }
        catch (Exception ex)
        {
            Log.Error("Could not finish the capture.", ex);
            _tray.Notify("Something went wrong", "The capture could not be finished. Details were written to the log.", isWarning: true);
        }
    }

    private void RegisterHotkey(HotkeyGesture gesture, bool notifyOnFailure)
    {
        if (_hotkeys.TryRegister(gesture, out var error))
        {
            _tray.SetHotkeyText(gesture.ToString());
            Log.Info($"Hotkey {gesture} registered.");
            return;
        }

        _tray.SetHotkeyText(null);
        Log.Warn($"Hotkey registration failed: {error}");
        if (notifyOnFailure)
        {
            _tray.Notify("Shortcut unavailable", error ?? $"{gesture} could not be registered.", isWarning: true, ShowSettings);
        }
    }

    private void SaveSettings(AppSettings settings)
    {
        bool changed = settings != Settings;
        Settings = settings;
        try
        {
            _store.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not save settings.", ex);
            _tray.Notify("Settings not saved", "Your settings could not be written to disk.", isWarning: true);
        }

        if (changed)
        {
            SettingsChanged?.Invoke(this, settings);
        }
    }

    private UpdateWindow? _updateWindow;

    /// <summary>Right after an update: what's new in the version that is now running.</summary>
    private async Task ShowWhatsNewAsync(Core.Updates.ReleaseInfo release, Version? from)
    {
        await Task.Delay(TimeSpan.FromSeconds(1.5)); // let the tray icon settle first
        if (_disposed || _updateWindow is not null)
        {
            return;
        }

        _updateWindow = UpdateWindow.ForWhatsNew(release, from);
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    /// <summary>The automatic check: a little after startup (so signing in stays fast), at most about once a day.</summary>
    private async Task CheckForUpdatesLaterAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(30));
        if (!_disposed && Updater.IsCheckDue)
        {
            await CheckForUpdatesAsync(manual: false);
        }
    }

    /// <summary>
    /// Looks for a newer release and offers it. Asked for from the tray menu, it also says when the app is up to date
    /// or the check failed; the automatic check stays silent then (offline PCs are normal).
    /// </summary>
    internal async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updateWindow is { IsWhatsNew: false })
        {
            _updateWindow.Activate();
            return;
        }

        try
        {
            var release = await Updater.CheckAsync(manual);
            if (_disposed)
            {
                return;
            }

            if (release is null)
            {
                if (manual)
                {
                    _tray.Notify("You're up to date", $"Dynamic Screenshot {Updater.CurrentVersion.ToString(3)} is the latest version.");
                }

                return;
            }

            _updateWindow?.Close(); // a "what's new" still open gives way to the newer update
            _updateWindow = UpdateWindow.ForUpdate(release, Exit);
            _updateWindow.Closed += (_, _) => _updateWindow = null;
            _updateWindow.Show();
            _updateWindow.Activate();
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException)
        {
            Log.Info($"Update check failed: {ex.Message}");
            if (manual)
            {
                _tray.Notify("Couldn't check for updates", "Check your internet connection and try again.", isWarning: true);
            }
        }
    }

    private void SyncStartupRegistration()
    {
        try
        {
            bool enabled = StartupRegistration.IsEnabled();
            if (enabled != Settings.LaunchAtStartup || (enabled && !StartupRegistration.PointsHere()))
            {
                StartupRegistration.Apply(Settings.LaunchAtStartup);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException)
        {
            Log.Warn("Could not update the Windows startup entry.", ex);
        }
    }
}
