namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// Picks the scrolling axis from a mouse move (middle-click and move). A hand rarely moves in a straight line, so the
/// axis is chosen only once the move clearly favors it; a move that stays diagonal is settled further out.
/// </summary>
public static class AxisPicker
{
    /// <summary>Shorter moves are ignored: a click, or the hand settling.</summary>
    public const double MinDistance = 16;

    /// <summary>One direction must be this many times the other (within about 32° of it).</summary>
    public const double Dominance = 1.6;

    /// <summary>A move still diagonal this far out goes with its larger part (a tie goes to up and down).</summary>
    public const double DecideDistance = 56;

    /// <summary>The axis for a move of (<paramref name="dx"/>, <paramref name="dy"/>), or null while it isn't clear yet.</summary>
    public static StitchAxis? FromDrag(double dx, double dy)
    {
        double across = Math.Abs(dx);
        double along = Math.Abs(dy);
        double distance = Math.Sqrt((dx * dx) + (dy * dy));
        if (distance < MinDistance)
        {
            return null;
        }

        if (along >= across * Dominance)
        {
            return StitchAxis.Vertical;
        }

        if (across >= along * Dominance)
        {
            return StitchAxis.Horizontal;
        }

        if (distance < DecideDistance)
        {
            return null;
        }

        return along >= across ? StitchAxis.Vertical : StitchAxis.Horizontal;
    }
}
