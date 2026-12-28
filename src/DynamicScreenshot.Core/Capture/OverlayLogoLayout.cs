using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Capture;

/// <summary>
/// What the logo placement needs: the selected area, the logos' size, the screen, and every piece of the overlay that
/// is showing around the area (a bar that is hidden is left out).
/// </summary>
/// <param name="Tools">The tool bar, when it shows.</param>
/// <param name="Actions">The action bar under the area, when it shows.</param>
/// <param name="Directions">The direction keys above the tool bar (all that is left of the bars while scrolling).</param>
/// <param name="Hud">The capture bar of a scrolling capture, when it shows.</param>
/// <param name="Preview">The live preview of a scrolling capture, when it shows.</param>
public sealed record LogoPlacementRequest(
    RectD Area,
    BarSize Logos,
    RectD Screen,
    RectD? Tools,
    RectD? Actions,
    RectD? Directions,
    RectD? Hud = null,
    RectD? Preview = null);

/// <summary>
/// Places the makers' logos (QRARG, then DAZDREAM) in the corner the two bars leave empty: centred under the tool bar,
/// level with the action bar. While scrolling, when only the direction keys are left of the bars, they sit under the
/// keys, where the tool bar was. When that spot is taken (an area at a screen edge, a tiny area, the whole screen), the
/// next spot against the bars wins. A spot is free when it stays on screen and keeps clear of the area, every bar, the
/// capture bar and the live preview. Only when no spot outside the area is free do the logos go inside it, next to the
/// bars there, as the bars themselves do.
/// </summary>
public static class OverlayLogoLayout
{
    /// <returns>Where the logos go, in whole units; null when no spot is free (no bars, or a screen too small).</returns>
    public static RectD? Place(LogoPlacementRequest request, double gap, double margin)
    {
        if (request.Logos.Width <= 0 || request.Logos.Height <= 0 || (request.Tools is null && request.Directions is null))
        {
            return null;
        }

        var screen = new RectD(
            request.Screen.X + margin,
            request.Screen.Y + margin,
            request.Screen.Width - (2 * margin),
            request.Screen.Height - (2 * margin));
        double clearance = gap / 2; // so the logos never touch a bar, nor the area's frame and handles
        var taken = new List<RectD>();
        foreach (var piece in new[] { request.Tools, request.Actions, request.Directions, request.Hud, request.Preview })
        {
            if (piece is { IsEmpty: false } rect)
            {
                taken.Add(rect.Inflate(clearance));
            }
        }

        // A spot that pokes past the screen edge moves back in (the logos are a little wider than the tool bar, which
        // may stand against the edge); one that then lands on a bar is skipped.
        var spots = Spots(request, gap)
            .Select(p => new RectD(
                Fit(p.X, screen.X, screen.Right - request.Logos.Width),
                Fit(p.Y, screen.Y, screen.Bottom - request.Logos.Height),
                request.Logos.Width,
                request.Logos.Height))
            .ToList();
        var area = request.Area.Inflate(clearance);
        foreach (bool mayCoverArea in new[] { false, true })
        {
            foreach (var spot in spots)
            {
                if (Inside(spot, screen) && !taken.Any(spot.IntersectsWith) && (mayCoverArea || !spot.IntersectsWith(area)))
                {
                    return spot;
                }
            }
        }

        return null;
    }

    /// <summary>The spots against the bars, best first.</summary>
    private static IEnumerable<PointD> Spots(LogoPlacementRequest request, double gap)
    {
        double width = request.Logos.Width;
        double height = request.Logos.Height;
        var anchor = request.Tools ?? request.Directions!.Value; // the tool bar, or, while scrolling, the direction keys
        double centred = anchor.X + ((anchor.Width - width) / 2);
        double columnTop = Math.Min(anchor.Y, request.Directions?.Y ?? anchor.Y);
        if (request.Actions is { } actions)
        {
            double level = actions.Y + ((actions.Height - height) / 2);
            double corner = Math.Max(anchor.Bottom + gap, level);
            yield return new PointD(centred, corner); // the corner: under the tool bar, level with the action bar
            yield return new PointD(Math.Max(centred, actions.Right + gap), corner); // the same, clear of the action bar's end
            yield return new PointD(centred, anchor.Bottom + gap); // under the tool bar (the action bar is elsewhere)
            yield return new PointD(actions.Right + gap, level); // after the action bar
            yield return new PointD(actions.X - gap - width, level); // before the action bar
            yield return new PointD(anchor.Right + gap, anchor.Bottom - height); // beside the tool bar's foot, outside
            yield return new PointD(anchor.X - gap - width, anchor.Bottom - height); // beside the tool bar's foot, inside
        }
        else
        {
            yield return new PointD(centred, anchor.Bottom + gap); // under the direction keys, where the tool bar was
            yield return new PointD(anchor.Right + gap, anchor.Y); // beside the keys
            yield return new PointD(anchor.X - gap - width, anchor.Y);
        }

        yield return new PointD(centred, columnTop - gap - height); // above the bar column
        if (request.Hud is { } hud)
        {
            double level = hud.Y + ((hud.Height - height) / 2);
            yield return new PointD(hud.Right + gap, level); // beside the capture bar
            yield return new PointD(hud.X - gap - width, level);
        }
    }

    /// <summary>A position in whole units, kept between the two limits when it can be.</summary>
    private static double Fit(double value, double min, double max)
    {
        double low = Math.Ceiling(min);
        return Math.Clamp(Math.Round(value), low, Math.Max(low, Math.Floor(max)));
    }

    private static bool Inside(RectD spot, RectD screen) =>
        spot.X >= screen.X - 0.001 && spot.Y >= screen.Y - 0.001 && spot.Right <= screen.Right + 0.001 && spot.Bottom <= screen.Bottom + 0.001;
}
