using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.Core.Tests.Settings;

public sealed class OverlayLookTests
{
    [Theory]
    [InlineData(768, 1.0, 9, 0.45)]   // 1366x768 laptop
    [InlineData(1080, 1.0, 8, 0.42)]  // 1080p at 100%
    [InlineData(1080, 1.5, 7, 0.40)]  // 1080p laptop at 150%
    [InlineData(1440, 1.25, 7, 0.38)] // 1440p
    [InlineData(2160, 2.0, 6, 0.35)]  // 4K at 200%
    public void ForDisplay_PicksAStrongerLookForCoarserScreens(int height, double scale, double blur, double dim)
    {
        var look = OverlayLook.ForDisplay(height, scale);

        Assert.Equal(blur, look.BlurStrength);
        Assert.Equal(dim, look.DimOpacity, 3);
    }

    [Fact]
    public void ForDisplay_FallsBackToDefaults_ForUnknownDisplays()
    {
        Assert.Equal(new OverlayLook(AppSettings.DefaultBlur, AppSettings.DefaultDim), OverlayLook.ForDisplay(0, double.NaN));
    }

    [Fact]
    public void LookFor_UsesTheUsersValues_OnceTheyChoseThem()
    {
        var settings = new AppSettings { AutoOverlayLook = false, BlurStrength = 20, DimOpacity = 0.1 };

        Assert.Equal(new OverlayLook(20, 0.1), settings.LookFor(768, 1.0));
    }

    [Fact]
    public void Defaults_AreAutomaticAndStartWithWindows()
    {
        var settings = new AppSettings();

        Assert.True(settings.AutoOverlayLook);
        Assert.True(settings.LaunchAtStartup);
    }

    [Theory]
    [InlineData("""{ "blurStrength": 6, "dimOpacity": 0.35 }""", true)]  // old file, never changed: automatic
    [InlineData("""{ "blurStrength": 15, "dimOpacity": 0.35 }""", false)] // old file, user picked a blur: kept
    [InlineData("""{ "autoOverlayLook": false, "blurStrength": 6 }""", false)]
    [InlineData("""{ }""", true)]
    public void Deserialize_MigratesOlderFiles(string json, bool expectedAuto)
    {
        Assert.True(SettingsSerializer.TryDeserialize(json, out var settings));
        Assert.Equal(expectedAuto, settings.AutoOverlayLook);
    }

    [Fact]
    public void AutomaticLook_RoundTrips()
    {
        var manual = new AppSettings { AutoOverlayLook = false, BlurStrength = 12 };

        Assert.True(SettingsSerializer.TryDeserialize(SettingsSerializer.Serialize(manual), out var restored));
        Assert.False(restored.AutoOverlayLook);
        Assert.Equal(12, restored.BlurStrength);
    }
}
