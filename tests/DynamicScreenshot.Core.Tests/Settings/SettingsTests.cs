using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.Core.Tests.Settings;

public sealed class HotkeyGestureTests
{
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
    public void TryParse_AcceptsValidGestures(string text, HotkeyModifiers modifiers, int key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(new HotkeyGesture(modifiers, key), gesture);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Alt")]
    [InlineData("S")]
    [InlineData("Alt+Alt+S")]
    [InlineData("Alt+S+D")]
    [InlineData("Alt+Banana")]
    public void TryParse_RejectsInvalidGestures(string? text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _));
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
            BlurStrength = 12,
            DimOpacity = 0.5,
            SaveFolder = @"D:\Shots",
            DefaultFormat = ExportFormat.Pdf,
            JpegQuality = 75,
            PdfLayout = PdfLayoutMode.Multipage,
            PdfPaper = PaperSize.Letter,
            PdfOrientation = PageOrientation.Landscape,
            LaunchAtStartup = true,
            ShowNotifications = false,
            CopyToClipboardOnCapture = true,
            ShowWelcome = false,
        };

        Assert.True(SettingsSerializer.TryDeserialize(SettingsSerializer.Serialize(settings), out var loaded));
        Assert.Equal(settings, loaded);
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
