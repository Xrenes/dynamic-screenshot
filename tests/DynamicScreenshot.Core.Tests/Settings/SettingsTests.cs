using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.Core.Tests.Settings;

public sealed class HotkeyGestureTests
{
    [Fact]
    public void PrintScreen_IsTheMainShortcut_FromTheStart_UnlessTurnedOff()
    {
        var settings = new AppSettings();
        Assert.True(settings.IsDefaultScreenshotApp);
        Assert.True(settings.LaunchAtStartup);
        Assert.Equal("PrintScreen", settings.MainShortcut.ToString());
        Assert.True(settings.MainShortcut.IsValid);

        var off = (settings with { IsDefaultScreenshotApp = false }).Normalize();
        Assert.Equal(HotkeyGesture.Default, off.MainShortcut);
    }

    [Fact]
    public void Default_IsAltS()
    {
        Assert.Equal("Alt + S", HotkeyGesture.Default.ToString());
        Assert.True(HotkeyGesture.Default.IsValid);
    }

    [Theory]
    [InlineData("Alt+S", HotkeyModifiers.Alt, 0x53)]
    [InlineData("ctrl + shift + F2", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x71)]
    [InlineData("Win+Alt+5", HotkeyModifiers.Windows | HotkeyModifiers.Alt, 0x35)]
    [InlineData("PrtSc", HotkeyModifiers.None, 0x2C)]
    [InlineData("F9", HotkeyModifiers.None, 0x78)]
    [InlineData("S", HotkeyModifiers.None, 0x53)]
    [InlineData("Space", HotkeyModifiers.None, 0x20)]
    [InlineData("Shift + Tab", HotkeyModifiers.Shift, 0x09)]
    [InlineData("Ctrl + ;", HotkeyModifiers.Control, 0xBA)]
    [InlineData("Win + NumPlus", HotkeyModifiers.Windows, 0x6B)]
    [InlineData("Alt + Esc", HotkeyModifiers.Alt, 0x1B)]
    public void TryParse_AcceptsValidGestures(string text, HotkeyModifiers modifiers, int key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(new HotkeyGesture(modifiers, key), gesture);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Alt")]
    [InlineData("Esc")]
    [InlineData("Alt+Alt+S")]
    [InlineData("Alt+S+D")]
    [InlineData("Alt+Banana")]
    public void TryParse_RejectsInvalidGestures(string? text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _));
    }

    [Fact]
    public void EveryKeyRoundTrips_AloneAndCombined()
    {
        int keys = 0;
        for (int code = 0; code <= 0xFF; code++)
        {
            foreach (var modifiers in new[] { HotkeyModifiers.None, HotkeyModifiers.Control | HotkeyModifiers.Shift })
            {
                var gesture = new HotkeyGesture(modifiers, code);
                if (gesture.IsValid)
                {
                    keys++;
                    Assert.True(HotkeyGesture.TryParse(gesture.ToString(), out var parsed), gesture.ToString());
                    Assert.Equal(gesture, parsed);
                }
            }
        }

        Assert.True(keys > 400);
    }

    [Theory]
    [InlineData("A", true)]
    [InlineData("Shift + A", true)]
    [InlineData("Ctrl + C", true)]
    [InlineData("PrintScreen", false)]
    [InlineData("F9", false)]
    [InlineData("Alt + S", false)]
    [InlineData("Ctrl + Shift + C", false)]
    public void ReplacesUsualKey_IsTrueForKeysNeededElsewhere(string text, bool expected)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(expected, gesture.ReplacesUsualKey);
    }

    [Fact]
    public void ToString_RoundTripsThroughTryParse()
    {
        var gesture = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 0x2C);

        Assert.True(HotkeyGesture.TryParse(gesture.ToString(), out var parsed));
        Assert.Equal(gesture, parsed);
        Assert.Equal("Ctrl + Alt + Shift + PrintScreen", gesture.ToString());
    }
}

public sealed class SettingsSerializerTests
{
    [Fact]
    public void Serialize_RoundTripsEveryValue()
    {
        var settings = new AppSettings
        {
            Hotkey = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x41),
            IsDefaultScreenshotApp = true,
            DefaultAppAsked = true,
            BlurStrength = 12,
            DimOpacity = 0.5,
            SaveFolder = @"D:\Shots",
            DefaultFormat = ExportFormat.Pdf,
            JpegQuality = 75,
            PdfLayout = PdfLayoutMode.Multipage,
            PdfPaper = PaperSize.Letter,
            PdfOrientation = PageOrientation.Landscape,
            PdfSelectableText = false,
            LaunchAtStartup = true,
            ShowNotifications = false,
            CopyToClipboardOnCapture = true,
            ShowWelcome = false,
            TrayClick = TrayClickAction.Capture,
            HiddenTools = EditorToolSet.Of(EditorTool.Crop, EditorTool.Spotlight),
            AnnotationColor = ArgbColor.FromRgb(10, 132, 255),
            CustomColors = "#1E90FF,#FFAA00",
            TextFont = "Georgia",
            TextSize = 36,
            TextStyle = TextStyle.Outline,
        };

        Assert.True(SettingsSerializer.TryDeserialize(SettingsSerializer.Serialize(settings), out var loaded));
        Assert.Equal(settings, loaded);
    }

    [Fact]
    public void Serialize_WritesHiddenToolsByName()
    {
        var settings = new AppSettings { HiddenTools = EditorToolSet.Of(EditorTool.Eraser, EditorTool.Crop) };

        string json = SettingsSerializer.Serialize(settings);

        Assert.Contains("\"Crop\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Eraser\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void TryDeserialize_UsesDefaults_ForSettingsMissingFromOlderFiles()
    {
        const string json = """{ "hotkey": "Alt+S", "blurStrength": 4 }""";

        Assert.True(SettingsSerializer.TryDeserialize(json, out var settings));
        Assert.Equal(4, settings.BlurStrength);
        Assert.Equal(TrayClickAction.OpenSettings, settings.TrayClick);
        Assert.True(settings.HiddenTools.IsEmpty);
        Assert.Equal(AppSettings.DefaultAnnotationColor, settings.AnnotationColor);
        Assert.Equal(TextAnnotation.DefaultFont, settings.TextFont);
        Assert.Equal(TextStyle.Plain, settings.TextStyle);
        Assert.True(settings.PdfSelectableText);
    }

    [Fact]
    public void TryDeserialize_IgnoresUnknownTools_AndNeverHidesSelect()
    {
        const string json = """{ "hiddenTools": ["Select", "Blur", "Banana", null, "eraser"] }""";

        Assert.True(SettingsSerializer.TryDeserialize(json, out var settings));
        Assert.Equal(EditorToolSet.Of(EditorTool.Blur, EditorTool.Eraser), settings.HiddenTools);
    }

    [Fact]
    public void TryDeserialize_RepairsInvalidEditorDefaults()
    {
        const string json = """
            {
              "annotationColor": "not a color",
              "textFont": "   ",
              "textSize": 500,
              "textStyle": "Sparkly",
              "trayClick": "Explode"
            }
            """;

        Assert.True(SettingsSerializer.TryDeserialize(json, out var settings));
        Assert.Equal(AppSettings.DefaultAnnotationColor, settings.AnnotationColor);
        Assert.Equal(TextAnnotation.DefaultFont, settings.TextFont);
        Assert.Equal(AppSettings.MaxTextSize, settings.TextSize);
        Assert.Equal(TextStyle.Plain, settings.TextStyle);
        Assert.Equal(TrayClickAction.OpenSettings, settings.TrayClick);
    }

    [Theory]
    [InlineData(@"C:\Shots"" /select,""C:\Windows\notepad.exe")]
    [InlineData(@"C:\Shots|more")]
    [InlineData("C:\\Sh\u0001ots")]
    [InlineData(@"C:\Shots\*")]
    public void Normalize_FallsBackToTheDefaultFolder_ForPathsWindowsNeverAllows(string folder)
    {
        Assert.Equal(string.Empty, new AppSettings { SaveFolder = folder }.Normalize().SaveFolder);
    }

    [Fact]
    public void Normalize_KeepsOrdinaryFolders_IncludingSpacesAndUnicode()
    {
        Assert.Equal(@"D:\New folder\Screens — 2026", new AppSettings { SaveFolder = @"  D:\New folder\Screens — 2026 " }.Normalize().SaveFolder);
    }

    [Fact]
    public void Normalize_MakesTheAnnotationColorOpaque_AndRejectsControlCharactersInFontNames()
    {
        var settings = new AppSettings { AnnotationColor = new ArgbColor(10, 1, 2, 3), TextFont = "Ari\u0000al" }.Normalize();

        Assert.Equal(new ArgbColor(255, 1, 2, 3), settings.AnnotationColor);
        Assert.Equal(TextAnnotation.DefaultFont, settings.TextFont);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("{\"blurStrength\": \"high\"}")]
    [InlineData("null")]
    public void TryDeserialize_FallsBackToDefaults_ForUnreadableInput(string? json)
    {
        Assert.False(SettingsSerializer.TryDeserialize(json, out var settings));
        Assert.Equal(new AppSettings(), settings);
    }

    [Fact]
    public void TryDeserialize_ClampsAndRepairsInvalidValues()
    {
        const string json = """
            {
              "hotkey": "Banana",
              "blurStrength": 999,
              "dimOpacity": -3,
              "jpegQuality": 5,
              "defaultFormat": "Gif",
              "pdfPaper": "legal",
            }
            """;

        Assert.True(SettingsSerializer.TryDeserialize(json, out var settings));
        Assert.Equal(HotkeyGesture.Default, settings.Hotkey);
        Assert.Equal(AppSettings.MaxBlurStrength, settings.BlurStrength);
        Assert.Equal(AppSettings.MinDimOpacity, settings.DimOpacity);
        Assert.Equal(AppSettings.MinJpegQuality, settings.JpegQuality);
        Assert.Equal(ExportFormat.Png, settings.DefaultFormat);
        Assert.Equal(PaperSize.Legal, settings.PdfPaper);
        Assert.True(settings.ShowNotifications);
    }

    [Fact]
    public void ToPdfOptions_CopiesPdfPreferences()
    {
        var options = new AppSettings { PdfLayout = PdfLayoutMode.Multipage, PdfPaper = PaperSize.Legal }.ToPdfOptions();

        Assert.Equal(PdfLayoutMode.Multipage, options.Layout);
        Assert.Equal(PaperSize.Legal, options.Paper);
    }
}
