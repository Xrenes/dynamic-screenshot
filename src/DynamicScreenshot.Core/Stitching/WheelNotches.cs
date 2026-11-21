namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Adds up mouse-wheel movement into whole notches (120 units each). Touchpads and high-resolution wheels send
/// many small steps for one notch; without this, one swipe would turn into a burst of scroll steps.
/// </summary>
/// <param name="Remainder">Movement toward the next notch so far (its sign is the direction).</param>
public readonly record struct WheelNotches(int Remainder)
{
    /// <summary>
    /// Adds one wheel message. <c>Notch</c> is +1 or -1 once a whole notch has turned that way, otherwise 0.
    /// A message worth several notches still gives one (only the partial notch carries over), so a free-spinning
    /// wheel can't queue a long run of steps. Turning the other way starts a fresh notch.
    /// </summary>
    public (int Notch, WheelNotches Next) Add(int delta)
    {
        int total = Math.Sign(delta) == Math.Sign(Remainder) ? Remainder + delta : delta;
        if (Math.Abs(total) < ScrollPacer.NotchDelta)
        {
            return (0, new WheelNotches(total));
        }

        return (Math.Sign(total), new WheelNotches(total % ScrollPacer.NotchDelta));
    }
}
