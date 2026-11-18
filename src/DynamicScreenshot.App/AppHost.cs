using System.Diagnostics;
using System.Windows;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App;

/// <summary>The running app: tray icon, global hotkey, settings, capture sessions and editor windows.</summary>
internal sealed class AppHost : IEditorHost, ISettingsHost, IDisposable
{
    private readonly SettingsStore _store = new();
    private readonly TrayIcon _tray;
    private readonly HotkeyManager _hotkeys;
    private readonly CaptureCoordinator _capture = new();
    private SettingsWindow? _settingsWindow;
    private bool _disposed;

    public AppHost()
    {
        Settings = _store.Load();
        _tray = new TrayIcon();
        _tray.CaptureRequested += (_, _) => StartCapture();
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.OpenFolderRequested += (_, _) => OpenSaveFolder();
        _tray.ExitRequested += (_, _) => Exit();
        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += (_, _) => StartCapture();
        _capture.Completed += OnCaptureCompleted;
    }

    public AppSettings Settings { get; private set; }

    public bool IsHotkeyRegistered => _hotkeys.Current is not null;

    public void Start(bool quiet)
    {
        Log.Info("Dynamic Screenshot started.");
        RegisterHotkey(Settings.Hotkey, notifyOnFailure: true);
        SyncStartupRegistration();
        if (Settings.ShowWelcome && !quiet)
        {
            Notify("Dynamic Screenshot is running", $"Press {Settings.Hotkey} to capture. Right-click the tray icon for options.");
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

    public void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void OpenSaveFolder()
    {
        string folder = SettingsStore.ResolveSaveFolder(Settings);
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"Could not open {folder}.", ex);
            _tray.Notify("Folder unavailable", $"Could not open {folder}.", isWarning: true);
        }
    }

    public void Exit()
    {
        Log.Info("Exit requested from the tray.");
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

    private void OnCaptureCompleted(object? sender, CaptureResult result)
    {
        try
        {
            if (result.CopyOnly || Settings.CopyToClipboardOnCapture)
            {
                ClipboardService.CopyImage(result.Image);
            }

            if (result.CopyOnly)
            {
                Notify("Copied to clipboard", $"{result.Image.Width:N0} × {result.Image.Height:N0} px");
                return;
            }

            var editor = new EditorWindow(result.Image, this, result.ScreenArea);
            editor.Show();
            editor.Activate();
        }
        catch (Exception ex)
        {
            Log.Error("Could not open the finished capture.", ex);
            _tray.Notify("Something went wrong", "The capture could not be opened. Details were written to the log.", isWarning: true);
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
    }

    private void SyncStartupRegistration()
    {
        try
        {
            if (StartupRegistration.IsEnabled() != Settings.LaunchAtStartup)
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
