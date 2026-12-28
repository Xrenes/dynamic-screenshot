namespace DynamicScreenshot.Core.Settings;

/// <summary>How strongly the screen around the selected area is blurred and dimmed.</summary>
public readonly record struct OverlayLook(double BlurStrength, double DimOpacity)
{
    /// <summary>
    /// The look unless the user chose their own: no blur and a light, even dim, the same on every display, so the
    /// selected area stands out while everything around it stays readable.
    /// </summary>
    public static OverlayLook Automatic { get; } = new(0, 0.25);
}
