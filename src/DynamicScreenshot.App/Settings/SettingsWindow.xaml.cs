using System.Reflection;
using System.Windows;
using System.Windows.Input;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Settings;

/// <summary>Settings: shortcut (with a key recorder), blur/dim strength, save folder, export defaults, startup.</summary>
internal partial class SettingsWindow : Window
{
    private readonly ISettingsHost _host;
    private HotkeyGesture _hotkey;
    private string _folder;
    private bool _recording;

    internal SettingsWindow(ISettingsHost host)
    {
        _host = host;
        InitializeComponent();
        var settings = host.Settings;
        _hotkey = settings.Hotkey;
        _folder = settings.SaveFolder;

        HotkeyButton.Content = _hotkey.ToString();
        HotkeyStatus.Text = host.IsHotkeyRegistered
            ? "Press it anywhere to start a capture."
            : "Not active — another app is using it.";
        BlurSlider.Value = settings.BlurStrength;
        DimSlider.Value = Math.Round(settings.DimOpacity * 100);
        QualitySlider.Value = settings.JpegQuality;
        CopyOnCapture.IsChecked = settings.CopyToClipboardOnCapture;
        StartWithWindows.IsChecked = settings.LaunchAtStartup;
        ShowNotifications.IsChecked = settings.ShowNotifications;
        FolderBox.Text = SettingsStore.ResolveSaveFolder(settings);
        FormatPng.IsChecked = settings.DefaultFormat == ExportFormat.Png;
        FormatJpeg.IsChecked = settings.DefaultFormat == ExportFormat.Jpeg;
        FormatPdf.IsChecked = settings.DefaultFormat == ExportFormat.Pdf;
        PdfContinuous.IsChecked = settings.PdfLayout == PdfLayoutMode.Continuous;
        PdfMultipage.IsChecked = settings.PdfLayout == PdfLayoutMode.Multipage;
        PaperA4.IsChecked = settings.PdfPaper == PaperSize.A4;
        PaperLetter.IsChecked = settings.PdfPaper == PaperSize.Letter;
        PaperLegal.IsChecked = settings.PdfPaper == PaperSize.Legal;
        VersionText.Text = $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}  ·  everything stays on this PC";
        UpdateSliderLabels();

        PreviewKeyDown += OnPreviewKeyDown;
        Closed += (_, _) =>
        {
            if (_recording)
            {
                _host.ResumeHotkey();
            }
        };
    }

    private void OnRecordHotkey(object sender, RoutedEventArgs e)
    {
        if (_recording)
        {
            StopRecording();
            return;
        }

        _recording = true;
        _host.SuspendHotkey(); // so pressing the current shortcut reaches this window
        HotkeyButton.Tag = "recording";
        HotkeyButton.Content = "Press a shortcut…";
        HotkeyStatus.Text = "Use Ctrl, Alt, Shift or Win with a letter, number or F-key. Esc cancels.";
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

            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            StopRecording();
            return;
        }

        if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return; // wait for the main key
        }

        var gesture = new HotkeyGesture(CurrentModifiers(), KeyInterop.VirtualKeyFromKey(key));
        if (!gesture.IsValid)
        {
            HotkeyStatus.Text = $"{gesture} can't be used. Add Ctrl, Alt or Shift, or use a letter, number or F-key.";
            return;
        }

        _hotkey = gesture;
        StopRecording();
        HotkeyStatus.Text = "Applied when you press Save.";
    }

    private void StopRecording()
    {
        _recording = false;
        HotkeyButton.Tag = null;
        HotkeyButton.Content = _hotkey.ToString();
        _host.ResumeHotkey();
    }

    private static HotkeyModifiers CurrentModifiers()
    {
        var modifiers = HotkeyModifiers.None;
        var held = Keyboard.Modifiers;
        if (held.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (held.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (held.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (held.HasFlag(ModifierKeys.Windows))
        {
            modifiers |= HotkeyModifiers.Windows;
        }

        return modifiers;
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

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateSliderLabels();

    private void UpdateSliderLabels()
    {
        if (BlurValue is null || DimValue is null || QualityValue is null)
        {
            return; // called while the window is still being built
        }

        BlurValue.Text = BlurSlider.Value < 0.5 ? "Off" : $"{Math.Round(BlurSlider.Value)}";
        DimValue.Text = $"{Math.Round(DimSlider.Value)}%";
        QualityValue.Text = $"{Math.Round(QualitySlider.Value)}%";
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
            BlurStrength = Math.Round(BlurSlider.Value),
            DimOpacity = Math.Round(DimSlider.Value) / 100,
            CopyToClipboardOnCapture = CopyOnCapture.IsChecked == true,
            SaveFolder = _folder,
            DefaultFormat = FormatJpeg.IsChecked == true ? ExportFormat.Jpeg : FormatPdf.IsChecked == true ? ExportFormat.Pdf : ExportFormat.Png,
            JpegQuality = (int)Math.Round(QualitySlider.Value),
            PdfLayout = PdfMultipage.IsChecked == true ? PdfLayoutMode.Multipage : PdfLayoutMode.Continuous,
            PdfPaper = PaperLetter.IsChecked == true ? PaperSize.Letter : PaperLegal.IsChecked == true ? PaperSize.Legal : PaperSize.A4,
            LaunchAtStartup = StartWithWindows.IsChecked == true,
            ShowNotifications = ShowNotifications.IsChecked == true,
        };

        if (_host.TryApply(updated, out var error))
        {
            Close();
            return;
        }

        ErrorText.Text = error ?? "The shortcut could not be registered. Choose a different one.";
        ErrorText.Visibility = Visibility.Visible;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
