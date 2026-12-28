using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.App.Capture;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Settings;

/// <summary>
/// Settings in four pages: General (tray icon click, taskbar, startup, notifications), Capture (shortcut recorder,
/// blur and dim), Saving (folder, formats) and Drawing tools (toolbar tools, default color, font, size and
/// text style; see the Tools partial). Nothing changes until Save.
/// </summary>
internal partial class SettingsWindow : Window, IStepsAsideDuringCapture
{
    private readonly ISettingsHost _host;
    private HotkeyGesture _hotkey;
    private string _folder;
    private bool _recording;
    private KeyRecorder? _recorder;
    private bool _autoLook;
    private double _shownBlur;
    private double _shownDim;

    internal SettingsWindow(ISettingsHost host)
    {
        _host = host;
        InitializeComponent();
        _hotkey = host.Settings.Hotkey;
        _folder = host.Settings.SaveFolder;
        HotkeyStatus.Text = host.IsHotkeyRegistered
            ? "Press it anywhere to start a capture."
            : "Not active — another app is using it.";
        VersionText.Text = VersionLine();
        Populate(host.Settings);
        ShowPage(NavGeneral);

        PreviewKeyDown += OnPreviewKeyDown;
        Deactivated += (_, _) =>
        {
            if (_recording)
            {
                StopRecording(); // never holds the keyboard while another window is in use
            }

            _recorder?.Dispose();
        };
        Closed += (_, _) =>
        {
            _recorder?.Dispose();
            if (_recording)
            {
                _host.ResumeHotkey();
            }
        };
    }

    /// <summary>Shows one page; <paramref name="item"/> is its button in the page list.</summary>
    internal void ShowPage(RadioButton item)
    {
        item.IsChecked = true;
        string page = item.Tag as string ?? "General";
        PageGeneral.Visibility = page == "General" ? Visibility.Visible : Visibility.Collapsed;
        PageCapture.Visibility = page == "Capture" ? Visibility.Visible : Visibility.Collapsed;
        PageSaving.Visibility = page == "Saving" ? Visibility.Visible : Visibility.Collapsed;
        PageTools.Visibility = page == "Tools" ? Visibility.Visible : Visibility.Collapsed;
        PageScroller.ScrollToTop();
    }

    private static string VersionLine() =>
        $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}  ·  everything stays on this PC";

    private void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton item && PageGeneral is not null) // also raised while the window is being built
        {
            ShowPage(item);
        }
    }

    /// <summary>Puts every control in the state <paramref name="settings"/> describes.</summary>
    private void Populate(AppSettings settings)
    {
        _hotkey = settings.Hotkey;
        _folder = settings.SaveFolder;
        HotkeyButton.Content = _hotkey.ToString();
        DefaultApp.IsChecked = settings.IsDefaultScreenshotApp;
        TrayOpensSettings.IsChecked = settings.TrayClick == TrayClickAction.OpenSettings;
        TrayStartsCapture.IsChecked = settings.TrayClick == TrayClickAction.Capture;
        StartWithWindows.IsChecked = settings.LaunchAtStartup;
        ShowNotifications.IsChecked = settings.ShowNotifications;
        // Automatic blur/dim shows what is used; moving a slider makes it the user's own choice.
        _autoLook = settings.AutoOverlayLook;
        var look = settings.Look;
        _shownBlur = look.BlurStrength;
        _shownDim = Math.Round(look.DimOpacity * 100);
        BlurSlider.Value = _shownBlur;
        DimSlider.Value = _shownDim;
        CopyOnCapture.IsChecked = settings.CopyToClipboardOnCapture;
        FolderBox.Text = SettingsStore.ResolveSaveFolder(settings);
        FormatPng.IsChecked = settings.DefaultFormat == ExportFormat.Png;
        FormatJpeg.IsChecked = settings.DefaultFormat == ExportFormat.Jpeg;
        FormatPdf.IsChecked = settings.DefaultFormat == ExportFormat.Pdf;
        QualitySlider.Value = settings.JpegQuality;
        PdfContinuous.IsChecked = settings.PdfLayout == PdfLayoutMode.Continuous;
        PdfMultipage.IsChecked = settings.PdfLayout == PdfLayoutMode.Multipage;
        PdfSelectableText.IsChecked = settings.PdfSelectableText;
        OcrStatus.Text = TextRecognizer.IsAvailable
            ? $"Reads the text ({TextRecognizer.LanguageName}) with Windows text recognition, on this PC, so it can be selected, searched and copied."
            : "Windows has no text recognition for your language yet. Add one in Settings › Time & language › Language & region.";
        PaperA4.IsChecked = settings.PdfPaper == PaperSize.A4;
        PaperLetter.IsChecked = settings.PdfPaper == PaperSize.Letter;
        PaperLegal.IsChecked = settings.PdfPaper == PaperSize.Legal;
        PopulateEditorDefaults(settings);
        UpdateSliderLabels();
    }

    private void OnRecordHotkey(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            StopRecording();
            return;
        }

        _recorder?.Dispose();
        _recorder = new KeyRecorder { Pressed = OnShortcutPressed, ModifiersChanged = ShowHeldModifiers };
        if (!_recorder.IsListening)
        {
            HotkeyStatus.Text = "The keyboard can't be read right now. Try again.";
            return;
        }

        _recording = true;
        _host.SuspendHotkey(); // so the current shortcut can be picked again
        HotkeyButton.Tag = "recording";
        HotkeyButton.Content = "Press a shortcut…";
        HotkeyStatus.Text = "Press PrtSc, any other key, or keys together. Esc cancels.";
    }

    private void OnResetHotkey(object sender, RoutedEventArgs e)
    {
        _hotkey = HotkeyGesture.Default;
        if (_recording)
        {
            StopRecording();
        }

        HotkeyButton.Content = _hotkey.ToString();
        HotkeyStatus.Text = "Applied when you press Save.";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_recording)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }
    }

    /// <summary>A key was pressed while recording: it becomes the shortcut (Esc on its own cancels).</summary>
    private bool OnShortcutPressed(HotkeyGesture gesture)
    {
        if (gesture == new HotkeyGesture(HotkeyModifiers.None, VirtualKeyNames.Escape))
        {
            StopRecording();
            HotkeyStatus.Text = "Kept as it was.";
            return true;
        }

        if (!gesture.IsValid)
        {
            HotkeyStatus.Text = "That key can't be used. Try another one.";
            return false;
        }

        _hotkey = gesture;
        StopRecording();
        HotkeyStatus.Text = gesture.ReplacesUsualKey
            ? $"Careful: {gesture} will start a capture in every app instead of its usual job. Press Save to use it."
            : "Applied when you press Save.";
        return true;
    }

    private void ShowHeldModifiers(HotkeyModifiers held) =>
        HotkeyButton.Content = held == HotkeyModifiers.None ? "Press a shortcut…" : $"{HotkeyGesture.Describe(held)} + …";

    private void StopRecording()
    {
        _recording = false;
        _recorder?.Finish();
        HotkeyButton.Tag = null;
        HotkeyButton.Content = _hotkey.ToString();
        _host.ResumeHotkey();
    }

    private void OnBrowseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose the screenshots folder",
            InitialDirectory = FolderBox.Text,
        };
        if (dialog.ShowDialog(this) == true)
        {
            _folder = dialog.FolderName;
            FolderBox.Text = _folder;
        }
    }

    private void OnDefaultFolder(object sender, RoutedEventArgs e)
    {
        _folder = string.Empty;
        FolderBox.Text = AppPaths.DefaultSaveFolder;
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        string folder = FolderBox.Text;
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
        {
            Log.Warn($"Could not open {folder}.", ex);
            ShowError($"Could not open {folder}: {ex.Message}", NavSaving);
        }
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateSliderLabels();

    private void UpdateSliderLabels()
    {
        if (BlurValue is null || DimValue is null || QualityValue is null)
        {
            return; // called while the window is still being built
        }

        string auto = IsLookAutomatic ? " (auto)" : string.Empty;
        BlurValue.Text = (BlurSlider.Value < 0.5 ? "Off" : $"{Math.Round(BlurSlider.Value)}") + auto;
        DimValue.Text = $"{Math.Round(DimSlider.Value)}%" + auto;
        QualityValue.Text = $"{Math.Round(QualitySlider.Value)}%";
    }

    /// <summary>Still automatic: it was, and neither slider has been moved off the value shown for this screen.</summary>
    private bool IsLookAutomatic =>
        _autoLook && Math.Round(BlurSlider.Value) == Math.Round(_shownBlur) && Math.Round(DimSlider.Value) == _shownDim;

    private void OnRestoreDefaults(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            StopRecording();
        }

        Populate(new AppSettings() with { ShowWelcome = _host.Settings.ShowWelcome, IsDefaultScreenshotApp = DefaultApp.IsChecked == true });
        HotkeyStatus.Text = "Applied when you press Save.";
        ErrorText.Visibility = Visibility.Collapsed;
        VersionText.Text = "Defaults restored. Press Save to keep them.";
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            StopRecording();
        }

        var updated = _host.Settings with
        {
            Hotkey = _hotkey,
            IsDefaultScreenshotApp = DefaultApp.IsChecked == true,
            DefaultAppAsked = true, // saved here, on or off, it is the user's choice: never changed for them again
            TrayClick = TrayStartsCapture.IsChecked == true ? TrayClickAction.Capture : TrayClickAction.OpenSettings,
            LaunchAtStartup = StartWithWindows.IsChecked == true,
            ShowNotifications = ShowNotifications.IsChecked == true,
            AutoOverlayLook = IsLookAutomatic,
            BlurStrength = IsLookAutomatic ? _host.Settings.BlurStrength : Math.Round(BlurSlider.Value),
            DimOpacity = IsLookAutomatic ? _host.Settings.DimOpacity : Math.Round(DimSlider.Value) / 100,
            CopyToClipboardOnCapture = CopyOnCapture.IsChecked == true,
            SaveFolder = _folder,
            DefaultFormat = FormatJpeg.IsChecked == true ? ExportFormat.Jpeg : FormatPdf.IsChecked == true ? ExportFormat.Pdf : ExportFormat.Png,
            JpegQuality = (int)Math.Round(QualitySlider.Value),
            PdfLayout = PdfMultipage.IsChecked == true ? PdfLayoutMode.Multipage : PdfLayoutMode.Continuous,
            PdfPaper = PaperLetter.IsChecked == true ? PaperSize.Letter : PaperLegal.IsChecked == true ? PaperSize.Legal : PaperSize.A4,
            PdfSelectableText = PdfSelectableText.IsChecked == true,
        };
        updated = WithEditorDefaults(updated);

        if (_host.TryApply(updated, out var error))
        {
            Close();
            return;
        }

        ShowError(error ?? "The shortcut could not be registered. Choose a different one.", NavCapture);
    }

    /// <summary>Shortcut errors appear under the shortcut; anything else in the footer.</summary>
    private void ShowError(string message, RadioButton page)
    {
        ShowPage(page);
        if (ReferenceEquals(page, NavCapture))
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            VersionText.Text = message;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
