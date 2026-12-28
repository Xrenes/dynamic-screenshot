using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.Core.Tests.Settings;

public sealed class OverlayLookTests
{
    [Fact]
    public void Automatic_IsALightDimWithoutBlur()
    {
        var look = new AppSettings().Look;

        Assert.Equal(0, look.BlurStrength);
        Assert.InRange(look.DimOpacity, 0.15, 0.3);
    }

    [Fact]
    public void LookFor_UsesTheUsersValues_OnceTheyChoseThem()
    {
        var settings = new AppSettings { AutoOverlayLook = false, BlurStrength = 20, DimOpacity = 0.1 };

        Assert.Equal(new OverlayLook(20, 0.1), settings.Look);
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
