using System.Diagnostics;
using System.Windows;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Dialogs;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.App.Settings;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App;

/// <summary>
/// The running app: tray icon, global hotkey, settings and capture sessions. It lives in the notification area:
/// its windows have no taskbar buttons, and a left-click on the icon shows Settings (or starts a capture, if chosen).
/// </summary>
internal sealed partial class AppHost : ISettingsHost, IDisposable
{
    private readonly SettingsStore _store;
    private readonly TrayIcon _tray;
    private readonly HotkeyManager _hotkeys;
    private readonly HotkeyManager _printScreen; // only while this is the default screenshot app
    private readonly CaptureCoordinator _capture = new();
    private SettingsWindow? _settingsWindow;
    private bool _hotkeyPaused;
    private bool _disposed;

    /// <param name="store">Where settings are kept; tests pass a store in a temporary folder.</param>
    public AppHost(SettingsStore? store = null)
    {
        _store = store ?? new SettingsStore();
        Settings = _store.Load();
        _tray = new TrayIcon();
        _tray.Clicked += (_, _) => OnTrayClicked();
        _tray.CaptureRequested += (_, _) => StartCapture();
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.OpenFolderRequested += (_, _) => OpenSaveFolder();
        _tray.ExitRequested += (_, _) => Exit();
        _tray.UpdateCheckRequested += (_, _) => _ = CheckForUpdatesAsync(manual: true);
        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += (_, _) => StartCapture();
        _printScreen = new HotkeyManager();
        _printScreen.Pressed += (_, _) => StartCapture();
        _capture.ActiveChanged += (_, _) => PauseHotkeyWhileCapturing();
        _capture.Completed += OnCaptureCompleted;
        _capture.SettingsRequested += (_, _) => ShowSettings();
        _capture.CustomColorsChanged += (_, colors) => SaveSettings(Settings with { CustomColors = colors });
        _capture.Failed += (_, message) => _tray.Notify("Capture failed", message, isWarning: true);
    }

    public event EventHandler<AppSettings>? SettingsChanged;

    public AppSettings Settings { get; private set; }

    public bool IsHotkeyRegistered => _hotkeys.Current is not null;

    internal SettingsWindow? SettingsWindow => _settingsWindow;

    internal TrayIcon Tray => _tray;

    public void Start(bool quiet)
    {
        Log.Info("QShot started.");
        BecomeDefaultOnFirstRun();
        RegisterHotkey(Settings.Hotkey, notifyOnFailure: true);
        SyncPrintScreen(notifyOnFailure: true);
        SyncStartupRegistration();
        Updater.CleanUp();
        if (Updater.TakeWhatsNew() is { } updated)
        {
            Log.Info($"Updated to {updated.Release.Tag}.");
            _ = ShowWhatsNewAsync(updated.Release, updated.From);
        }

        _ = CheckForUpdatesLaterAsync();
        if (!quiet)
        {
            Welcome();
        }
    }

    /// <summary>The first time only: says where the app is and how to start a capture.</summary>
    private void Welcome()
    {
        if (Settings.ShowWelcome)
        {
            Notify("QShot is running", $"Press {Settings.MainShortcut} to capture. Click the icon in the notification area (^) for settings.");
            SaveSettings(Settings with { ShowWelcome = false });
        }
    }

    /// <summary>
    /// The first start after installing (the installer opens the app) makes it the screenshot app straight away, with
    /// no question: Print Screen opens it, and it starts with Windows. Both can be turned off in Settings, and that
    /// choice is kept from then on (<see cref="AppSettings.DefaultAppAsked"/> marks it as decided).
    /// </summary>
    private void BecomeDefaultOnFirstRun()
    {
        if (Settings.DefaultAppAsked)
        {
            return;
        }

        Log.Info("First start: Print Screen opens this app, and it starts with Windows.");
        SaveSettings(Settings with { IsDefaultScreenshotApp = true, DefaultAppAsked = true, LaunchAtStartup = true });
    }

    /// <summary>Gives Print Screen back to Windows (when uninstalling).</summary>
    internal static void ReleasePrintScreen() => ChangePrintScreenSetting(PrintScreenKey.Release);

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

    /// <summary>Left-click on the tray icon: Settings (or a capture, if chosen).</summary>
    internal void OnTrayClicked()
    {
        if (Settings.TrayClick == TrayClickAction.Capture)
        {
            StartCapture();
        }
        else
        {
            ShowSettings();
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
            if (!TryRegisterHotkey(normalized.Hotkey, out hotkeyError))
            {
                RegisterHotkey(Settings.Hotkey, notifyOnFailure: false); // keep the previous shortcut working
                SyncPrintScreen(notifyOnFailure: false);
                return false;
            }
        }

        var previous = Settings;
        Settings = normalized;
        if (!SyncPrintScreen(notifyOnFailure: false, out hotkeyError))
        {
            Settings = previous;
            SyncPrintScreen(notifyOnFailure: false);
            RegisterHotkey(Settings.Hotkey, notifyOnFailure: false);
            return false;
        }

        Settings = previous; // SaveSettings tells the open windows what changed
        SaveSettings(normalized);
        SyncStartupRegistration();
        return true;
    }

    public void SuspendHotkey()
    {
        _hotkeys.Unregister();
        _printScreen.Unregister();
    }

    public void ResumeHotkey()
    {
        RegisterHotkey(Settings.Hotkey, notifyOnFailure: false);
        SyncPrintScreen(notifyOnFailure: false);
    }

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
        _printScreen.Dispose();
        _tray.Dispose();
    }

    /// <summary>
    /// The overlay closed with a result: carry out the action picked on the action bar (copy, save, print, copy text).
    /// </summary>
    private async void OnCaptureCompleted(object? sender, CaptureResult result)
    {
        try
        {
            await RunQuickActionAsync(result);
        }
        catch (Exception ex)
        {
            Log.Error("Could not finish the capture.", ex);
            _tray.Notify("Something went wrong", "The capture could not be finished. Details were written to the log.", isWarning: true);
        }
    }

    /// <summary>Registers the capture shortcut; Print Screen is first freed from Windows and from the default-app key.</summary>
    private bool TryRegisterHotkey(HotkeyGesture gesture, out string? error)
    {
        if (gesture == HotkeyGesture.PrintScreen)
        {
            _printScreen.Unregister();
            ChangePrintScreenSetting(PrintScreenKey.Take);
        }

        return _hotkeys.TryRegister(gesture, out error);
    }

    /// <summary>
    /// A shortcut that is an ordinary key (Enter, a letter, Ctrl + C) belongs to the capture itself while one is open:
    /// for its tools, for typing text, for saving and copying.
    /// </summary>
    private void PauseHotkeyWhileCapturing()
    {
        if (_disposed)
        {
            return;
        }

        if (_capture.IsActive && _hotkeys.Current is { ReplacesUsualKey: true })
        {
            _hotkeys.Unregister();
            _hotkeyPaused = true;
        }
        else if (!_capture.IsActive && _hotkeyPaused)
        {
            _hotkeyPaused = false;
            RegisterHotkey(Settings.Hotkey, notifyOnFailure: true);
        }
    }

    private void RegisterHotkey(HotkeyGesture gesture, bool notifyOnFailure)
    {
        if (TryRegisterHotkey(gesture, out var error))
        {
            ShowShortcut();
            Log.Info($"Hotkey {gesture} registered.");
            return;
        }

        ShowShortcut();
        Log.Warn($"Hotkey registration failed: {error}");
        if (notifyOnFailure)
        {
            _tray.Notify("Shortcut unavailable", error ?? $"{gesture} could not be registered.", isWarning: true, ShowSettings);
        }
    }

    private void SyncPrintScreen(bool notifyOnFailure)
    {
        if (!SyncPrintScreen(notifyOnFailure, out var error))
        {
            Log.Warn($"Print Screen: {error}");
        }
    }

    /// <summary>Takes Print Screen as the default screenshot app, or gives it back, as the settings say.</summary>
    private bool SyncPrintScreen(bool notifyOnFailure, out string? error)
    {
        error = null;
        if (!Settings.IsDefaultScreenshotApp)
        {
            _printScreen.Unregister();
            ChangePrintScreenSetting(Settings.Hotkey == HotkeyGesture.PrintScreen ? PrintScreenKey.Take : PrintScreenKey.Release);
            ShowShortcut();
            return true;
        }

        ChangePrintScreenSetting(PrintScreenKey.Take); // first, so Windows lets go of the key
        bool registered = _hotkeys.Current == HotkeyGesture.PrintScreen // also chosen as the other shortcut
            || _printScreen.Current is not null
            || _printScreen.TryRegister(HotkeyGesture.PrintScreen, out error);
        ShowShortcut();
        if (!registered && notifyOnFailure)
        {
            _tray.Notify("Print Screen is taken", "Another app is using the Print Screen key. Turn it off there, then start QShot again.", isWarning: true, ShowSettings);
        }

        return registered;
    }

    private static void ChangePrintScreenSetting(Action change)
    {
        try
        {
            change();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Warn("Could not change the Windows Print Screen setting.", ex);
        }
    }

    /// <summary>The tray icon names the main shortcut that works.</summary>
    private void ShowShortcut() => _tray.SetHotkeyText((_printScreen.Current ?? _hotkeys.Current)?.ToString());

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
                    _tray.Notify("You're up to date", $"QShot {Updater.CurrentVersion.ToString(3)} is the latest version.");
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
