namespace DynamicScreenshot.Core.Stitching;

/// <summary>
/// The lines stamped as the start and the stop of a scrolling capture, along the scroll axis, counted from the top (left)
/// of the first frame. They stay on the same content however far the capture goes on in either direction. The result is
/// exactly what lies between them; a mark that isn't set leaves that end open. They may be set in either order.
/// </summary>
public readonly record struct CaptureMarks(int? Start, int? Stop)
{
    public bool IsEmpty => Start is null && Stop is null;

    /// <summary>The marked part in the composed screenshot.</summary>
    /// <param name="bodyShift">How far the first frame's content moved in the output (<see cref="StitchSession.BodyShift"/>).</param>
    /// <param name="length">The output's whole length.</param>
    public (int From, int To) Within(int bodyShift, int length)
    {
        int from = Start is { } start ? Math.Clamp(start + bodyShift, 0, length) : 0;
        int to = Stop is { } stop ? Math.Clamp(stop + bodyShift, 0, length) : length;
        return from <= to ? (from, to) : (to, from);
    }
}
