using System.Text.Json;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;

namespace DynamicScreenshot.Core.Settings;

/// <summary>
/// Reads and writes settings as JSON. Reading is tolerant: missing or invalid values fall back to defaults,
/// and a corrupt file never prevents the app from starting.
/// </summary>
public static class SettingsSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public static string Serialize(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();
        var document = new SettingsDocument
        {
            Hotkey = normalized.Hotkey.ToString(),
            IsDefaultScreenshotApp = normalized.IsDefaultScreenshotApp,
            DefaultAppAsked = normalized.DefaultAppAsked,
            BlurStrength = normalized.BlurStrength,
            DimOpacity = normalized.DimOpacity,
            AutoOverlayLook = normalized.AutoOverlayLook,
            SaveFolder = normalized.SaveFolder,
            DefaultFormat = normalized.DefaultFormat.ToString(),
            JpegQuality = normalized.JpegQuality,
            PdfLayout = normalized.PdfLayout.ToString(),
            PdfPaper = normalized.PdfPaper.ToString(),
            PdfOrientation = normalized.PdfOrientation.ToString(),
            PdfSelectableText = normalized.PdfSelectableText,
            LaunchAtStartup = normalized.LaunchAtStartup,
            ShowNotifications = normalized.ShowNotifications,
            CopyToClipboardOnCapture = normalized.CopyToClipboardOnCapture,
            ShowWelcome = normalized.ShowWelcome,
            TrayClick = normalized.TrayClick.ToString(),
            HiddenTools = normalized.HiddenTools.Tools.Select(tool => tool.ToString()).ToArray(),
            CustomColors = normalized.CustomColors,
            AnnotationColor = normalized.AnnotationColor.ToString(),
            TextFont = normalized.TextFont,
            TextSize = normalized.TextSize,
            TextStyle = normalized.TextStyle.ToString(),
            ShareTargets = normalized.ShareTargets,
        };
        return JsonSerializer.Serialize(document, Options);
    }

    /// <summary>Returns false (and default settings) when the JSON is empty or unreadable.</summary>
    public static bool TryDeserialize(string? json, out AppSettings settings)
    {
        var defaults = new AppSettings();
        settings = defaults;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        SettingsDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<SettingsDocument>(json, Options);
        }
        catch (JsonException)
        {
            return false;
        }

        if (document is null)
        {
            return false;
        }

        settings = new AppSettings
        {
            Hotkey = HotkeyGesture.TryParse(document.Hotkey, out var hotkey) ? hotkey : defaults.Hotkey,
            IsDefaultScreenshotApp = document.IsDefaultScreenshotApp ?? defaults.IsDefaultScreenshotApp,
            DefaultAppAsked = document.DefaultAppAsked ?? defaults.DefaultAppAsked,
            BlurStrength = document.BlurStrength ?? defaults.BlurStrength,
            DimOpacity = document.DimOpacity ?? defaults.DimOpacity,
            AutoOverlayLook = document.AutoOverlayLook ?? IsUntouchedLook(document),
            SaveFolder = document.SaveFolder ?? defaults.SaveFolder,
            DefaultFormat = ParseEnum(document.DefaultFormat, defaults.DefaultFormat),
            JpegQuality = document.JpegQuality ?? defaults.JpegQuality,
            PdfLayout = ParseEnum(document.PdfLayout, defaults.PdfLayout),
            PdfPaper = ParseEnum(document.PdfPaper, defaults.PdfPaper),
            PdfOrientation = ParseEnum(document.PdfOrientation, defaults.PdfOrientation),
            PdfSelectableText = document.PdfSelectableText ?? defaults.PdfSelectableText,
            LaunchAtStartup = document.LaunchAtStartup ?? defaults.LaunchAtStartup,
            ShowNotifications = document.ShowNotifications ?? defaults.ShowNotifications,
            CopyToClipboardOnCapture = document.CopyToClipboardOnCapture ?? defaults.CopyToClipboardOnCapture,
            ShowWelcome = document.ShowWelcome ?? defaults.ShowWelcome,
            TrayClick = ParseEnum(document.TrayClick, defaults.TrayClick),
            HiddenTools = document.HiddenTools is null ? defaults.HiddenTools : EditorToolSet.FromNames(document.HiddenTools),
            CustomColors = document.CustomColors ?? defaults.CustomColors,
            AnnotationColor = ArgbColor.TryParse(document.AnnotationColor, out var color) ? color : defaults.AnnotationColor,
            TextFont = document.TextFont ?? defaults.TextFont,
            TextSize = document.TextSize ?? defaults.TextSize,
            TextStyle = ParseEnum(document.TextStyle, defaults.TextStyle),
            ShareTargets = document.ShareTargets ?? defaults.ShareTargets,
        }.Normalize();
        return true;
    }

    /// <summary>
    /// Files from before the automatic look always stored blur and dim. Values still at the old defaults were never
    /// chosen, so they become automatic; anything else was the user's choice and is kept.
    /// </summary>
    private static bool IsUntouchedLook(SettingsDocument document) =>
        (document.BlurStrength ?? AppSettings.DefaultBlur) == AppSettings.DefaultBlur
        && Math.Abs((document.DimOpacity ?? AppSettings.DefaultDim) - AppSettings.DefaultDim) < 0.005;

    private static T ParseEnum<T>(string? value, T fallback)
        where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : fallback;

    private sealed class SettingsDocument
    {
        public string? Hotkey { get; set; }

        public bool? IsDefaultScreenshotApp { get; set; }

        public bool? DefaultAppAsked { get; set; }

        public double? BlurStrength { get; set; }

        public double? DimOpacity { get; set; }

        public bool? AutoOverlayLook { get; set; }

        public string? SaveFolder { get; set; }

        public string? DefaultFormat { get; set; }

        public int? JpegQuality { get; set; }

        public string? PdfLayout { get; set; }

        public string? PdfPaper { get; set; }

        public string? PdfOrientation { get; set; }

        public bool? PdfSelectableText { get; set; }

        public bool? LaunchAtStartup { get; set; }

        public bool? ShowNotifications { get; set; }

        public bool? CopyToClipboardOnCapture { get; set; }

        public bool? ShowWelcome { get; set; }

        public string? TrayClick { get; set; }

        public string?[]? HiddenTools { get; set; }

        public string? CustomColors { get; set; }

        public string? ShareTargets { get; set; }

        public string? AnnotationColor { get; set; }

        public string? TextFont { get; set; }

        public double? TextSize { get; set; }

        public string? TextStyle { get; set; }
    }
}
