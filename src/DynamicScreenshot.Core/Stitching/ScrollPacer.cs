namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Chooses how much to scroll per step (in mouse-wheel delta units, 120 = one notch) so consecutive
/// frames keep a healthy overlap. It learns how many pixels a notch moves and adapts.
/// </summary>
public sealed record ScrollPacer
{
    public const int NotchDelta = 120;
    public const int MinDelta = 30;
    public const int MaxDelta = 1200;

    /// <summary>Aim to move about this share of the scrolling area per step (the rest is overlap).</summary>
    public const double TargetFraction = 0.55;

    public int Delta { get; init; } = NotchDelta;

    /// <summary>Learned pixels per notch; 0 until the first successful measurement.</summary>
    public double PixelsPerNotch { get; init; }

    public ScrollPacer Learn(int deltaSent, int displacement, int movingLength)
    {
        if (deltaSent <= 0 || displacement == 0 || movingLength <= 0)
        {
            return this;
        }

        double measured = Math.Abs(displacement) * (double)NotchDelta / deltaSent;
        double pixelsPerNotch = PixelsPerNotch > 0 ? (PixelsPerNotch + measured) / 2 : measured;
        double ideal = TargetFraction * movingLength / pixelsPerNotch * NotchDelta;

        int delta = (int)Math.Floor(ideal / NotchDelta) * NotchDelta;
        if (delta < NotchDelta)
        {
            delta = Math.Max(MinDelta, (int)Math.Floor(ideal / MinDelta) * MinDelta);
        }

        return this with { PixelsPerNotch = pixelsPerNotch, Delta = Math.Clamp(delta, MinDelta, MaxDelta) };
    }

    /// <summary>The last step moved too far to align: halve the step.</summary>
    public ScrollPacer AfterOvershoot() => this with { Delta = Math.Max(MinDelta, Delta / 2) };

    /// <summary>Nothing moved: some apps ignore partial notches, so never stay below one notch.</summary>
    public ScrollPacer AfterStall() => Delta < NotchDelta ? this with { Delta = NotchDelta } : this;

    /// <summary>Maps how far an extension handle is dragged to a 0..1 speed.</summary>
    public static double SpeedFromDrag(double distance, double deadZone = 6, double fullSpeedDistance = 160)
    {
        if (distance <= deadZone)
        {
            return 0;
        }

        return Math.Clamp((distance - deadZone) / (fullSpeedDistance - deadZone), 0.05, 1);
    }

    /// <summary>Scroll delta for a drag speed; slow drags use smaller steps.</summary>
    public int DeltaForSpeed(double speed)
    {
        if (speed <= 0)
        {
            return 0;
        }

        double factor = 0.35 + (0.65 * Math.Clamp(speed, 0, 1));
        return Math.Clamp((int)Math.Round(Delta * factor / MinDelta) * MinDelta, MinDelta, MaxDelta);
    }
}
