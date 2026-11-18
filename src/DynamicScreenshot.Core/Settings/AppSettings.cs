using DynamicScreenshot.Core.Export;

namespace DynamicScreenshot.Core.Settings;

/// <summary>User preferences. Immutable; use <c>with</c> to change and <see cref="Normalize"/> to validate.</summary>
public sealed record AppSettings
{
    public const double MinBlurStrength = 0;
    public const double MaxBlurStrength = 30;
    public const double MinDimOpacity = 0;
    public const double MaxDimOpacity = 0.8;
    public const int MinJpegQuality = 30;
    public const int MaxJpegQuality = 100;
    private const double DefaultBlur = 6;
    private const double DefaultDim = 0.35;

    public HotkeyGesture Hotkey { get; init; } = HotkeyGesture.Default;

    /// <summary>Blur radius applied to the desktop outside the selection (0 = no blur).</summary>
    public double BlurStrength { get; init; } = DefaultBlur;

    /// <summary>Darkening applied to the desktop outside the selection (0..0.8).</summary>
    public double DimOpacity { get; init; } = DefaultDim;

    /// <summary>Folder for quick saves; empty means Pictures\Dynamic Screenshot.</summary>
    public string SaveFolder { get; init; } = string.Empty;

    public ExportFormat DefaultFormat { get; init; } = ExportFormat.Png;

    public int JpegQuality { get; init; } = 90;

    public PdfLayoutMode PdfLayout { get; init; } = PdfLayoutMode.Continuous;

    public PaperSize PdfPaper { get; init; } = PaperSize.A4;

    public PageOrientation PdfOrientation { get; init; } = PageOrientation.Auto;

    public bool LaunchAtStartup { get; init; }

    public bool ShowNotifications { get; init; } = true;

    public bool CopyToClipboardOnCapture { get; init; }

    public bool ShowWelcome { get; init; } = true;

    /// <summary>Returns a copy with every value forced into its valid range.</summary>
    public AppSettings Normalize() => this with
    {
        Hotkey = Hotkey.IsValid ? Hotkey : HotkeyGesture.Default,
        BlurStrength = ClampFinite(BlurStrength, MinBlurStrength, MaxBlurStrength, DefaultBlur),
        DimOpacity = ClampFinite(DimOpacity, MinDimOpacity, MaxDimOpacity, DefaultDim),
        SaveFolder = (SaveFolder ?? string.Empty).Trim(),
        DefaultFormat = Enum.IsDefined(DefaultFormat) ? DefaultFormat : ExportFormat.Png,
        JpegQuality = Math.Clamp(JpegQuality, MinJpegQuality, MaxJpegQuality),
        PdfLayout = Enum.IsDefined(PdfLayout) ? PdfLayout : PdfLayoutMode.Continuous,
        PdfPaper = Enum.IsDefined(PdfPaper) ? PdfPaper : PaperSize.A4,
        PdfOrientation = Enum.IsDefined(PdfOrientation) ? PdfOrientation : PageOrientation.Auto,
    };

    public PdfExportOptions ToPdfOptions() => new()
    {
        Layout = PdfLayout,
        Paper = PdfPaper,
        Orientation = PdfOrientation,
    };

    private static double ClampFinite(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
