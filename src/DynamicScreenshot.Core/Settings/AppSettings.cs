using DynamicScreenshot.Core.Editing;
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
    public const double MinTextSize = 10;
    public const double MaxTextSize = 96;
    public const int MaxFontNameLength = 100;
    public const double DefaultBlur = 6;
    public const double DefaultDim = 0.35;
    private const double DefaultTextSize = 22;

    /// <summary>The default annotation color (a vivid red that reads well on most screenshots).</summary>
    public static ArgbColor DefaultAnnotationColor { get; } = ArgbColor.FromRgb(255, 69, 58);

    public HotkeyGesture Hotkey { get; init; } = HotkeyGesture.Default;

    /// <summary>Blur radius applied to the desktop outside the selection (0 = no blur).</summary>
    public double BlurStrength { get; init; } = DefaultBlur;

    /// <summary>Darkening applied to the desktop outside the selection (0..0.8).</summary>
    public double DimOpacity { get; init; } = DefaultDim;

    /// <summary>
    /// True (the default) until the user sets blur or dim themselves: each screen then gets the look that suits its
    /// resolution and scale (<see cref="OverlayLook.ForDisplay"/>) and <see cref="BlurStrength"/> and
    /// <see cref="DimOpacity"/> are not used.
    /// </summary>
    public bool AutoOverlayLook { get; init; } = true;

    /// <summary>The blur and dim to use on a display of this height (physical pixels) and scale.</summary>
    public OverlayLook LookFor(int heightPixels, double scale) =>
        AutoOverlayLook ? OverlayLook.ForDisplay(heightPixels, scale) : new OverlayLook(BlurStrength, DimOpacity);

    /// <summary>Folder for quick saves; empty means Pictures\Dynamic Screenshot.</summary>
    public string SaveFolder { get; init; } = string.Empty;

    public ExportFormat DefaultFormat { get; init; } = ExportFormat.Png;

    public int JpegQuality { get; init; } = 90;

    public PdfLayoutMode PdfLayout { get; init; } = PdfLayoutMode.Continuous;

    public PaperSize PdfPaper { get; init; } = PaperSize.A4;

    public PageOrientation PdfOrientation { get; init; } = PageOrientation.Auto;

    /// <summary>Read the text in a screenshot (Windows OCR, on this PC) so it can be selected and copied in PDFs.</summary>
    public bool PdfSelectableText { get; init; } = true;

    /// <summary>Start with Windows (in the notification area). On by default.</summary>
    public bool LaunchAtStartup { get; init; } = true;

    public bool ShowNotifications { get; init; } = true;

    public bool CopyToClipboardOnCapture { get; init; }

    public bool ShowWelcome { get; init; } = true;

    /// <summary>Left-clicking the tray icon opens settings or starts a capture (an open editor is always shown first).</summary>
    public TrayClickAction TrayClick { get; init; } = TrayClickAction.OpenSettings;

    /// <summary>When false (the default) editor windows have no taskbar button and minimize to the tray.</summary>
    public bool ShowEditorInTaskbar { get; init; }

    /// <summary>Tools removed from the editor toolbar. Select can never be hidden.</summary>
    public EditorToolSet HiddenTools { get; init; }

    /// <summary>Starting color for pen, arrow, shape, text and step annotations.</summary>
    public ArgbColor AnnotationColor { get; init; } = DefaultAnnotationColor;

    public string TextFont { get; init; } = TextAnnotation.DefaultFont;

    public double TextSize { get; init; } = DefaultTextSize;

    public TextStyle TextStyle { get; init; } = TextStyle.Plain;

    /// <summary>The places shown under Share, by id, comma-separated (chosen in Settings).</summary>
    public string ShareTargets { get; init; } = DefaultShareTargets;

    public const string DefaultShareTargets = "whatsapp,messenger,facebook,mail";

    /// <summary>Returns a copy with every value forced into its valid range.</summary>
    public AppSettings Normalize() => this with
    {
        Hotkey = Hotkey.IsValid ? Hotkey : HotkeyGesture.Default,
        BlurStrength = ClampFinite(BlurStrength, MinBlurStrength, MaxBlurStrength, DefaultBlur),
        DimOpacity = ClampFinite(DimOpacity, MinDimOpacity, MaxDimOpacity, DefaultDim),
        SaveFolder = NormalizeFolder(SaveFolder),
        DefaultFormat = Enum.IsDefined(DefaultFormat) ? DefaultFormat : ExportFormat.Png,
        JpegQuality = Math.Clamp(JpegQuality, MinJpegQuality, MaxJpegQuality),
        PdfLayout = Enum.IsDefined(PdfLayout) ? PdfLayout : PdfLayoutMode.Continuous,
        PdfPaper = Enum.IsDefined(PdfPaper) ? PdfPaper : PaperSize.A4,
        PdfOrientation = Enum.IsDefined(PdfOrientation) ? PdfOrientation : PageOrientation.Auto,
        TrayClick = Enum.IsDefined(TrayClick) ? TrayClick : TrayClickAction.OpenSettings,
        HiddenTools = HiddenTools.With(EditorTool.Select, false),
        AnnotationColor = AnnotationColor.WithAlpha(255),
        TextFont = NormalizeFont(TextFont),
        TextSize = ClampFinite(TextSize, MinTextSize, MaxTextSize, DefaultTextSize),
        TextStyle = Enum.IsDefined(TextStyle) ? TextStyle : TextStyle.Plain,
    };

    public PdfExportOptions ToPdfOptions() => new()
    {
        Layout = PdfLayout,
        Paper = PdfPaper,
        Orientation = PdfOrientation,
    };

    private static double ClampFinite(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    /// <summary>
    /// The folder as typed, or empty (the default folder) when it contains characters Windows never allows in a
    /// path. A hand-edited settings file must not be able to smuggle quotes into the Explorer command line.
    /// </summary>
    private static string NormalizeFolder(string? folder)
    {
        string path = (folder ?? string.Empty).Trim();
        return path.Any(c => char.IsControl(c) || c is '"' or '<' or '>' or '|' or '*' or '?') ? string.Empty : path;
    }

    /// <summary>A usable font family name, or the default when it is empty, too long or contains control characters.</summary>
    private static string NormalizeFont(string? font)
    {
        string name = (font ?? string.Empty).Trim();
        return name.Length == 0 || name.Length > MaxFontNameLength || name.Any(char.IsControl) ? TextAnnotation.DefaultFont : name;
    }
}
