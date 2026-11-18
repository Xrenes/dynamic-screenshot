namespace DynamicScreenshot.Core.Editing;

/// <summary>A UI-framework-independent 32-bit color.</summary>
public readonly record struct ArgbColor(byte A, byte R, byte G, byte B)
{
    public static ArgbColor Black { get; } = new(255, 0, 0, 0);

    public static ArgbColor White { get; } = new(255, 255, 255, 255);

    public static ArgbColor FromArgb(uint argb) =>
        new((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public static ArgbColor FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    public uint ToArgb() => ((uint)A << 24) | ((uint)R << 16) | ((uint)G << 8) | B;

    /// <summary>The packed pixel value as stored in a <see cref="Imaging.PixelBuffer"/>.</summary>
    public int ToPixel() => unchecked((int)ToArgb());

    public ArgbColor WithAlpha(byte alpha) => this with { A = alpha };

    public double RelativeLuminance => ((0.2126 * R) + (0.7152 * G) + (0.0722 * B)) / 255.0;

    public bool IsLight => RelativeLuminance > 0.6;

    public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}
