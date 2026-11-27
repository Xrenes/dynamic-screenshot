using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Capture;

public readonly record struct BarSize(double Width, double Height);

/// <summary>Where the overlay's two bars go: the vertical tool bar and the horizontal action bar.</summary>
public sealed record ToolbarPlacement(RectD Tools, RectD Actions);

/// <summary>
/// Places the capture overlay's bars the way Lightshot does: the tool bar stands beside the area's right edge and
/// the action bar lies under it, right-aligned, so the two meet at the bottom-right corner. Near a screen edge a bar
/// moves to the other side (tools to the left, actions above), and when there is no room outside at all it moves
/// inside the area. The bars always stay on screen and never cover each other.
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
        double below = area.Bottom + gap;
        double above = area.Y - gap - size.Height;
        double y = below + size.Height <= screen.Bottom - margin
            ? below
            : above >= screen.Y + margin
                ? above
                : area.Bottom - gap - size.Height; // no room outside: inside, along the bottom edge
        return Clamp(new RectD(area.Right - size.Width, y, size.Width, size.Height), screen, margin);
    }

    private static RectD PlaceTools(RectD area, BarSize size, RectD screen, double gap, double margin, RectD actions)
    {
        double right = area.Right + gap;
        double left = area.X - gap - size.Width;
        double x = right + size.Width <= screen.Right - margin
            ? right
            : left >= screen.X + margin
                ? left
                : area.Right - gap - size.Width; // no room outside: inside, along the right edge
        var bar = Clamp(new RectD(x, area.Bottom - size.Height, size.Width, size.Height), screen, margin);
        if (!bar.IntersectsWith(actions))
        {
            return bar;
        }

        // Both bars ended up in the same corner: stack the tools on the far side of the actions.
        double y = actions.Center.Y >= bar.Center.Y ? actions.Y - gap - size.Height : actions.Bottom + gap;
        return Clamp(bar with { Y = y }, screen, margin);
    }

    private static RectD Clamp(RectD bar, RectD screen, double margin)
    {
        double x = Math.Clamp(bar.X, screen.X + margin, Math.Max(screen.X + margin, screen.Right - margin - bar.Width));
        double y = Math.Clamp(bar.Y, screen.Y + margin, Math.Max(screen.Y + margin, screen.Bottom - margin - bar.Height));
        return bar with { X = x, Y = y };
    }
}
