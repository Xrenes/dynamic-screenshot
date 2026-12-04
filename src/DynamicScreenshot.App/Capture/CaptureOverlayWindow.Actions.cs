using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Lightshot's action bar under the area, with Dynamic Screenshot's own actions in place of the online ones: grab text,
/// copy all the text, open in the editor, print, copy, save and close. Copy and Save open small option panels (size;
/// format, quality and PDF layout, quick save or save as), so nothing needs the editor. Each action finishes with what
/// was drawn on the area; stopped mid-capture, it takes the whole long screenshot. The app then copies, saves, prints
/// or reads it once the overlay is gone.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private static readonly ExportFormat[] SaveFormats = [ExportFormat.Png, ExportFormat.Jpeg, ExportFormat.Pdf];

    private ExportFormat _saveFormat;
    private int _jpegQuality;
    private double _outputScale = 1;
    private PdfLayoutMode _pdfLayout;
    private string? _outputPanel;

    private void OnCopyTextClick(object sender, RoutedEventArgs e) => CopyText();

    private void OnEditClick(object sender, RoutedEventArgs e) => OpenInEditor();

    private void OnPrintClick(object sender, RoutedEventArgs e) => Print();

    private void OnCopyClick(object sender, RoutedEventArgs e) => ToggleOutputPanel("copy");

    private void OnSaveClick(object sender, RoutedEventArgs e) => ToggleOutputPanel("save");

    private void OnShareClick(object sender, RoutedEventArgs e) => ToggleOutputPanel("share");

    private void OnCancelClick(object sender, RoutedEventArgs e) => _coordinator.Cancel();

    private void OpenInEditor() => Finish(CaptureAction.Edit);

    private void CopyToClipboard() => Finish(CaptureAction.Copy);

    private void CopyText() => Finish(CaptureAction.CopyText);

    private void Print() => Finish(CaptureAction.Print);

    private CaptureExport CurrentExport() => new(
        _saveFormat,
        _jpegQuality,
        new PdfExportOptions { Layout = _pdfLayout, Paper = _settings.PdfPaper, Orientation = _settings.PdfOrientation },
        _outputScale,
        _settings.PdfSelectableText);

    /// <summary>Ends the capture with the area and what was drawn on it, and hands it on for the chosen action.</summary>
    private void Finish(CaptureAction action, string? savePath = null, CaptureExport? export = null)
    {
        if (IsLiveSuspended)
        {
            FinishFromSuspended(action, savePath, export); // stopped mid-capture: the whole long screenshot
            return;
        }

        if (_mode != OverlayMode.Selected)
        {
            return;
        }

        CommitTextEditing();
        var area = _selection.Intersect(MonitorArea);
        if (area.IsEmpty)
        {
            return;
        }

        var start = new EditorStart(_options, _toolInfo?.Tool ?? EditorTool.Select);
        _coordinator.Complete(new CaptureResult(Document.Crop(area), action, ToScreen(area), start, savePath, export));
    }

    // ---- save and copy options ----

    private void InitializeOutputOptions()
    {
        _saveFormat = _settings.DefaultFormat;
        _jpegQuality = _settings.JpegQuality;
        _pdfLayout = _settings.PdfLayout;
    }

    private void ToggleOutputPanel(string kind)
    {
        if (OutputCard.IsVisible && _outputPanel == kind)
        {
            CloseOutputPanel();
            return;
        }

        CloseOptions();
        _outputPanel = kind;
        OutputHost.Child = BuildOutputPanel(kind);
        OutputCard.Visibility = Visibility.Visible;
        LayoutChrome();
    }

    private void CloseOutputPanel()
    {
        if (OutputCard.Visibility != Visibility.Visible)
        {
            return;
        }

        OutputCard.Visibility = Visibility.Collapsed;
        OutputHost.Child = null;
        _outputPanel = null;
    }

    private void RefreshOutputPanel()
    {
        if (_outputPanel is { } kind)
        {
            OutputHost.Child = BuildOutputPanel(kind);
            LayoutChrome();
        }
    }

    private StackPanel BuildSavePanel()
    {
        var panel = OutputPanel("Save");
        panel.Children.Add(Labeled("Format", Segments(
            [("PNG", ExportFormat.Png), ("JPEG", ExportFormat.Jpeg), ("PDF", ExportFormat.Pdf)],
            _saveFormat,
            value => { _saveFormat = value; RefreshOutputPanel(); })));

        if (_saveFormat == ExportFormat.Jpeg)
        {
            var value = new TextBlock { Text = $"{_jpegQuality}", Foreground = Res<Brush>("Brush.TextSecondary"), HorizontalAlignment = HorizontalAlignment.Right };
            var header = new Grid();
            header.Children.Add(new TextBlock { Text = "Quality", Foreground = Res<Brush>("Brush.TextSecondary") });
            header.Children.Add(value);
            var slider = new Slider { Minimum = 40, Maximum = 100, Value = _jpegQuality, Margin = new Thickness(0, 4, 0, 0) };
            slider.ValueChanged += (_, e) =>
            {
                _jpegQuality = (int)Math.Round(e.NewValue);
                value.Text = $"{_jpegQuality}";
            };
            var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            stack.Children.Add(header);
            stack.Children.Add(slider);
            panel.Children.Add(stack);
        }

        if (_saveFormat == ExportFormat.Pdf)
        {
            panel.Children.Add(Spaced(Labeled("PDF", Segments(
                [("One long page", PdfLayoutMode.Continuous), ($"{_settings.PdfPaper} pages", PdfLayoutMode.Multipage)],
                _pdfLayout,
                value => _pdfLayout = value))));
        }

        panel.Children.Add(Spaced(Labeled("Size", Segments(
            [("100%", 1.0), ("75%", 0.75), ("50%", 0.5), ("25%", 0.25)],
            _outputScale,
            value => _outputScale = value))));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var saveAs = new Button { Content = "Save as…", Style = Res<Style>("SecondaryButton"), Margin = new Thickness(0, 0, 6, 0) };
        saveAs.Click += (_, _) => SaveAs();
        var quick = new Button { Content = "Quick save", Style = Res<Style>("AccentButton"), ToolTip = $"Save to {SettingsStore.ResolveSaveFolder(_settings)}" };
        quick.Click += (_, _) => QuickSave();
        buttons.Children.Add(saveAs);
        buttons.Children.Add(quick);
        panel.Children.Add(buttons);
        return panel;
    }

    private StackPanel BuildOutputPanel(string kind) => kind switch
    {
        "save" => BuildSavePanel(),
        "share" => BuildSharePanel(),
        _ => BuildCopyPanel(),
    };

    /// <summary>Share with: each opens its app when installed, otherwise its website, with the picture ready to paste.</summary>
    private StackPanel BuildSharePanel()
    {
        var panel = OutputPanel("Share with");
        var icons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var target in ShareTargets.Shown(_settings.ShareTargets))
        {
            icons.Children.Add(ShareButtonFor(target));
        }

        panel.Children.Add(icons);
        panel.Children.Add(new TextBlock
        {
            Text = "Installed apps get the screenshot attached; on a website, paste it with Ctrl + V. Choose which show in Settings.",
            Style = Res<Style>("HintText"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        });
        return panel;
    }

    /// <summary>The place's app icon with its name under it; opens its app or website.</summary>
    private Button ShareButtonFor(ShareTarget target)
    {
        var icon = Controls.ShareIcon.Create(target, 44);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var stack = new StackPanel { Width = 62 };
        stack.Children.Add(icon);
        stack.Children.Add(new TextBlock
        {
            Text = target.Name.Split(' ')[0],
            FontSize = 11,
            Margin = new Thickness(0, 5, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var button = new Button
        {
            Style = Res<Style>("HudButton"),
            Content = stack,
            Height = double.NaN,
            Padding = new Thickness(2, 6, 2, 6),
            ToolTip = ShareTargets.HasApp(target) ? $"{target.Name}: sends the screenshot to the app" : $"{target.Name}: opens the website (paste with Ctrl + V)",
        };
        System.Windows.Automation.AutomationProperties.SetName(button, $"Share with {target.Name}");
        button.Click += (_, _) => Finish(CaptureAction.Share, target.Id);
        return button;
    }

    private StackPanel BuildCopyPanel()
    {
        var panel = OutputPanel("Copy");
        panel.Children.Add(PanelButton("Copy image", "Ctrl+C", accent: true, () => Finish(CaptureAction.Copy, export: CurrentExport() with { Scale = 1 })));
        panel.Children.Add(PanelButton("Copy at half size", null, accent: false, () => Finish(CaptureAction.Copy, export: CurrentExport() with { Scale = 0.5 })));
        panel.Children.Add(PanelButton("Copy all the text", "Ctrl+Shift+C", accent: false, CopyText));
        panel.Children.Add(PanelButton("Grab some text…", null, accent: false, () =>
        {
            CloseOutputPanel();
            SetTextGrab(true);
        }));
        return panel;
    }

    /// <summary>Saves straight to the screenshots folder with the chosen options.</summary>
    private void QuickSave()
    {
        string folder = SettingsStore.ResolveSaveFolder(_settings);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not create {folder}.", ex);
        }

        string path = Path.Combine(folder, ExportFileNames.Suggest(DateTime.Now, _saveFormat));
        Finish(CaptureAction.Save, path, CurrentExport());
    }

    /// <summary>Asks where to save (starting with the chosen format), then finishes with the chosen options.</summary>
    private void SaveAs()
    {
        if (!IsLiveSuspended && _mode != OverlayMode.Selected)
        {
            return;
        }

        CommitTextEditing();
        CloseOptions();
        string folder = SettingsStore.ResolveSaveFolder(_settings);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not create {folder}.", ex);
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save screenshot",
            InitialDirectory = folder,
            FileName = ExportFileNames.Suggest(DateTime.Now, _saveFormat),
            Filter = string.Join("|", SaveFormats.Select(f => f.FileFilter())),
            FilterIndex = Math.Max(0, Array.IndexOf(SaveFormats, _saveFormat)) + 1,
            DefaultExt = _saveFormat.FileExtension(),
            AddExtension = true,
            OverwritePrompt = true,
        };

        // Owned by the overlay, the dialog shows above it; cancelling it simply returns to the area.
        if (dialog.ShowDialog(this) != true)
        {
            FocusOverlay();
            return;
        }

        // A typed name like "notes.txt" gets the picked format's extension, so the file is what its name says.
        var picked = SaveFormats[Math.Clamp(dialog.FilterIndex - 1, 0, SaveFormats.Length - 1)];
        var (path, _) = ExportFileNames.WithKnownExtension(dialog.FileName, picked);
        Finish(CaptureAction.Save, path, CurrentExport() with { Format = picked });
    }

    // ---- panel pieces (the editor's flyout look) ----

    private static StackPanel OutputPanel(string title)
    {
        var panel = new StackPanel { MinWidth = 230, MaxWidth = 280 };
        panel.Children.Add(new TextBlock { Text = title, Style = Res<Style>("FlyoutTitle") });
        return panel;
    }

    private static FrameworkElement Spaced(FrameworkElement element)
    {
        element.Margin = new Thickness(0, 12, 0, 0);
        return element;
    }

    private static StackPanel Labeled(string label, UIElement content)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = label, Foreground = Res<Brush>("Brush.TextSecondary"), Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(content);
        return stack;
    }

    private static Border Segments<T>(IReadOnlyList<(string Label, T Value)> items, T current, Action<T> pick)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        string group = Guid.NewGuid().ToString("N");
        foreach (var (label, value) in items)
        {
            var segment = new RadioButton
            {
                Content = label,
                GroupName = group,
                Style = Res<Style>("Segment"),
                MinWidth = 0,
                Padding = new Thickness(8, 4, 8, 4),
                IsChecked = EqualityComparer<T>.Default.Equals(value, current),
            };
            segment.Checked += (_, _) => pick(value);
            stack.Children.Add(segment);
        }

        return new Border { Style = Res<Style>("SegmentHost"), Child = stack };
    }

    private static Button PanelButton(string text, string? shortcut, bool accent, Action click)
    {
        var content = new Grid { MinWidth = 200 };
        content.Children.Add(new TextBlock { Text = text });
        if (shortcut is not null)
        {
            content.Children.Add(new TextBlock { Text = shortcut, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 0, 0) });
        }

        var button = new Button
        {
            Content = content,
            Style = Res<Style>(accent ? "AccentButton" : "SecondaryButton"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 8, 0, 0),
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static T Res<T>(string key) => (T)Application.Current.FindResource(key);
}
