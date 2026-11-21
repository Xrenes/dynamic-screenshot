using System.Windows;
using System.Windows.Controls;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Editor;

/// <summary>The user's export choices. <paramref name="SelectableText"/>: read the text so PDFs can be searched and copied.</summary>
internal sealed record ExportChoice(ExportFormat Format, int JpegQuality, PdfExportOptions PdfOptions, double Scale, bool QuickSave, bool SelectableText);

/// <summary>Export sheet: format, JPEG quality, PDF layout/paper/orientation and output size.</summary>
internal partial class ExportPanel : UserControl
{
    private int _width;
    private int _height;
    private bool _loading;
    private bool _busy;

    public ExportPanel() => InitializeComponent();

    public event EventHandler<ExportChoice>? ExportRequested;

    public event EventHandler? Cancelled;

    private ExportFormat Format =>
        FormatJpeg.IsChecked == true ? ExportFormat.Jpeg : FormatPdf.IsChecked == true ? ExportFormat.Pdf : ExportFormat.Png;

    private double Scale =>
        Size75.IsChecked == true ? 0.75 : Size50.IsChecked == true ? 0.5 : Size25.IsChecked == true ? 0.25 : 1.0;

    private PdfExportOptions PdfOptions => new()
    {
        Layout = LayoutMultipage.IsChecked == true ? PdfLayoutMode.Multipage : PdfLayoutMode.Continuous,
        Paper = PaperLetter.IsChecked == true ? PaperSize.Letter : PaperLegal.IsChecked == true ? PaperSize.Legal : PaperSize.A4,
        Orientation = OrientPortrait.IsChecked == true ? PageOrientation.Portrait : OrientLandscape.IsChecked == true ? PageOrientation.Landscape : PageOrientation.Auto,
    };

    public void Configure(int width, int height, AppSettings settings)
    {
        _loading = true;
        _width = width;
        _height = height;
        FormatPng.IsChecked = settings.DefaultFormat == ExportFormat.Png;
        FormatJpeg.IsChecked = settings.DefaultFormat == ExportFormat.Jpeg;
        FormatPdf.IsChecked = settings.DefaultFormat == ExportFormat.Pdf;
        QualitySlider.Value = settings.JpegQuality;
        LayoutContinuous.IsChecked = settings.PdfLayout == PdfLayoutMode.Continuous;
        LayoutMultipage.IsChecked = settings.PdfLayout == PdfLayoutMode.Multipage;
        PaperA4.IsChecked = settings.PdfPaper == PaperSize.A4;
        PaperLetter.IsChecked = settings.PdfPaper == PaperSize.Letter;
        PaperLegal.IsChecked = settings.PdfPaper == PaperSize.Legal;
        OrientAuto.IsChecked = settings.PdfOrientation == PageOrientation.Auto;
        OrientPortrait.IsChecked = settings.PdfOrientation == PageOrientation.Portrait;
        OrientLandscape.IsChecked = settings.PdfOrientation == PageOrientation.Landscape;
        bool canRead = TextRecognizer.IsAvailable;
        SelectableText.IsEnabled = canRead;
        SelectableText.IsChecked = canRead && settings.PdfSelectableText;
        SelectableTextHint.Text = canRead
            ? $"Reads the text ({TextRecognizer.LanguageName}) with Windows text recognition, on this PC, so it can be selected, searched and copied."
            : "Not available: Windows has no text recognition for your language. Add one in Settings › Time & language › Language & region.";
        Size100.IsChecked = true;
        ErrorText.Visibility = Visibility.Collapsed;
        _loading = false;
        Refresh();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        SaveAsButton.Content = busy ? "Saving…" : "Save as…";
        Refresh();
    }

    public void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void Refresh()
    {
        if (_loading || _width == 0)
        {
            return;
        }

        var format = Format;
        bool pdf = format == ExportFormat.Pdf;
        JpegOptions.Visibility = format == ExportFormat.Jpeg ? Visibility.Visible : Visibility.Collapsed;
        PdfOptionsPanel.Visibility = pdf ? Visibility.Visible : Visibility.Collapsed;
        PaperOptions.Visibility = pdf && LayoutMultipage.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        QualityValue.Text = $"{(int)QualitySlider.Value}%";
        FormatHint.Text = format switch
        {
            ExportFormat.Png => "Lossless — best for text and interfaces.",
            ExportFormat.Jpeg => "Smaller files with slight quality loss.",
            _ => SelectableText.IsChecked == true
                ? "Looks exactly like the screenshot, and its text can be selected and copied."
                : "Image-only PDF (text isn't selectable).",
        };

        int width = Math.Max(1, (int)Math.Round(_width * Scale));
        int height = Math.Max(1, (int)Math.Round(_height * Scale));
        bool blocked = false;
        PdfWarning.Visibility = Visibility.Collapsed;
        if (pdf)
        {
            var options = PdfOptions;
            if (options.Layout == PdfLayoutMode.Continuous && !PdfLayoutPlanner.FitsOnContinuousPage(width, height, options))
            {
                blocked = true;
                PdfWarning.Visibility = Visibility.Visible;
                PdfWarningText.Text = $"At {width:N0} × {height:N0} px this screenshot is longer than the 200-inch limit " +
                    $"for a single PDF page ({PdfLayoutPlanner.MaxContinuousPixels(options):N0} px).";
                OutputSummary.Text = "PDF  ·  too long for one page";
            }
            else
            {
                int pages = PdfLayoutPlanner.Plan(width, height, options).Count;
                OutputSummary.Text = options.Layout == PdfLayoutMode.Continuous
                    ? $"PDF  ·  1 page  ·  {width:N0} × {height:N0} px"
                    : $"PDF  ·  {pages} {(pages == 1 ? "page" : "pages")}  ·  {options.Paper}";
            }
        }
        else
        {
            OutputSummary.Text = $"{(format == ExportFormat.Png ? "PNG" : "JPEG")}  ·  {width:N0} × {height:N0} px";
        }

        SaveAsButton.IsEnabled = !blocked && !_busy;
        QuickSaveButton.IsEnabled = !blocked && !_busy;
    }

    private void Raise(bool quick)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        ExportRequested?.Invoke(this, new ExportChoice(Format, (int)QualitySlider.Value, PdfOptions, Scale, quick, SelectableText.IsChecked == true));
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e) => Refresh();

    private void OnQualityChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => Refresh();

    private void OnUseMultipage(object sender, RoutedEventArgs e) => LayoutMultipage.IsChecked = true;

    private void OnSaveAs(object sender, RoutedEventArgs e) => Raise(quick: false);

    private void OnQuickSave(object sender, RoutedEventArgs e) => Raise(quick: true);

    private void OnCancel(object sender, RoutedEventArgs e) => Cancelled?.Invoke(this, EventArgs.Empty);
}
