using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Capture;

public readonly record struct BarSize(double Width, double Height);

/// <summary>Where the overlay's two bars go: the vertical tool bar and the horizontal action bar.</summary>
public sealed record ToolbarPlacement(RectD Tools, RectD Actions);

/// <summary>
/// Places the capture overlay's bars: the tool bar always on the right of the area and the action bar always under
/// it, right-aligned, so the two meet at the bottom-right corner (the live preview keeps the left side). When there is
/// no room outside, a bar moves inside the area on its own side. The bars stay on screen and never cover each other.
/// </summary>
public static class OverlayToolbarLayout
{
    public static ToolbarPlacement Place(RectD area, BarSize tools, BarSize actions, RectD screen, double gap, double margin)
    {
        var actionBar = PlaceActions(area, actions, screen, gap, margin);
        var toolBar = PlaceTools(area, tools, screen, gap, margin, actionBar);
        return new ToolbarPlacement(toolBar, actionBar);
    }

    private static RectD PlaceActions(RectD area, BarSize size, RectD screen, double gap, double margin)
    {
        // Always at the bottom: under the area, or inside along its bottom edge when there's no room under it.
        double below = area.Bottom + gap;
        double y = below + size.Height <= screen.Bottom - margin ? below : area.Bottom - gap - size.Height;
        return Clamp(new RectD(area.Right - size.Width, y, size.Width, size.Height), screen, margin);
    }

    private static RectD PlaceTools(RectD area, BarSize size, RectD screen, double gap, double margin, RectD actions)
    {
        // Always on the right (the preview takes the left): beside the area, or inside along its right edge.
        double right = area.Right + gap;
        double x = right + size.Width <= screen.Right - margin ? right : area.Right - gap - size.Width;
        var bar = Clamp(new RectD(x, area.Bottom - size.Height, size.Width, size.Height), screen, margin);
        if (!bar.IntersectsWith(actions))
        {
            return bar;
        }

        // Both bars ended up in the same corner: stack the tools on the far side of the actions, or, when the screen
        // edge leaves no room there (a small area near the top), on the near side.
        double above = actions.Y - gap - size.Height;
        double below = actions.Bottom + gap;
        bool aboveFirst = actions.Center.Y >= bar.Center.Y;
        var first = Clamp(bar with { Y = aboveFirst ? above : below }, screen, margin);
        if (!first.IntersectsWith(actions))
        {
            return first;
        }

        var second = Clamp(bar with { Y = aboveFirst ? below : above }, screen, margin);
        return second.IntersectsWith(actions) ? first : second;
    }

    private static RectD Clamp(RectD bar, RectD screen, double margin)
    {
        double x = Math.Clamp(bar.X, screen.X + margin, Math.Max(screen.X + margin, screen.Right - margin - bar.Width));
        double y = Math.Clamp(bar.Y, screen.Y + margin, Math.Max(screen.Y + margin, screen.Bottom - margin - bar.Height));
        return bar with { X = x, Y = y };
    }
}
