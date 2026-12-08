namespace DynamicScreenshot.Core.Settings;

/// <summary>How strongly the screen around the selected area is blurred and dimmed.</summary>
public readonly record struct OverlayLook(double BlurStrength, double DimOpacity)
{
    /// <summary>
    /// The look that suits a display, from its height in physical pixels and its Windows scale (1.0 = 100%).
    /// Coarse, low-density screens get a stronger blur and dim: their chunky text stays readable through a light blur,
    /// so the selected area would barely stand out. Dense screens (4K) look right with the lighter values.
    /// </summary>
    public static OverlayLook ForDisplay(int heightPixels, double scale)
    {
        if (heightPixels <= 0 || !double.IsFinite(scale) || scale <= 0)
        {
            return new OverlayLook(AppSettings.DefaultBlur, AppSettings.DefaultDim);
        }

        return heightPixels switch
        {
            <= 900 => new OverlayLook(9, 0.45),                                  // 1366x768, 1600x900 laptops
            <= 1200 => scale <= 1.25 ? new OverlayLook(8, 0.42) : new OverlayLook(7, 0.40), // 1080p / 1200p
            <= 1600 => new OverlayLook(7, 0.38),                                 // 1440p
            _ => new OverlayLook(AppSettings.DefaultBlur, AppSettings.DefaultDim), // 4K and up
        };
    }
}
