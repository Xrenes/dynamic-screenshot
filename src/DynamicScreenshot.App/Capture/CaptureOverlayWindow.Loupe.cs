using System.Windows;
using System.Windows.Shapes;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// A small round magnifier while a corner or an edge of the area is being adjusted (not while a new area is drawn).
/// The grabbed corner, or the spot on the grabbed edge level with the mouse, sits in its middle, zoomed in, with the
/// area's edges drawn through it, so they can be put on the exact pixel. It floats beside that spot, outside the area
/// unless there is no room outside.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const double LoupeSize = 110; // a radius of 55
    private const double LoupeZoom = 3;
    private const double LoupeGap = 28;

    private Point _loupeSpot;

    /// <summary>Whether the magnifier shows (for the UI tests).</summary>
    internal bool IsLoupeShown => Loupe.Visibility == Visibility.Visible;

    /// <summary>The spot in the middle of the magnifier, in window units (for the UI tests).</summary>
    internal Point LoupeSpot => _loupeSpot;

    private void UpdateLoupe(Point mouse)
    {
        if (_mode != OverlayMode.Resizing || _selection.IsEmpty)
        {
            HideLoupe();
            return;
        }

        var area = ToDip(_selection);
        var spot = GrabbedSpot(area, mouse);
        _loupeSpot = spot;
        double half = LoupeSize / LoupeZoom / 2;
        var view = new Rect(spot.X - half, spot.Y - half, 2 * half, 2 * half);
        LoupeBrush.Viewbox = view;
        var zoomed = new Rect((area.X - view.X) * LoupeZoom, (area.Y - view.Y) * LoupeZoom, area.Width * LoupeZoom, area.Height * LoupeZoom);
        PlaceOutside(LoupeFrameHalo, zoomed);
        PlaceOutside(LoupeFrame, zoomed);
        var place = LoupePlace(spot, area);
        PlaceAt(Loupe, place.X, place.Y);
        Loupe.Visibility = Visibility.Visible;
    }

    private void HideLoupe() => Loupe.Visibility = Visibility.Collapsed;

    /// <summary>
    /// Where the magnifier goes: outside the area whenever it fits on the screen there, so it never covers what is being
    /// selected. First diagonally away from the spot (leaving the spot and the edges through it in view), then beside
    /// the area level with the spot, nearest first. Only when nothing fits outside does it go inside the area.
    /// </summary>
    private Point LoupePlace(Point spot, Rect area)
    {
        var screen = new Rect(
            EdgeMargin,
            EdgeMargin,
            Math.Max(0, (_snapshot.Width / _scale) - (2 * EdgeMargin)),
            Math.Max(0, (_snapshot.Height / _scale) - (2 * EdgeMargin)));
        int awayX = spot.X <= area.X + (area.Width / 2) ? -1 : 1;
        int awayY = spot.Y <= area.Y + (area.Height / 2) ? -1 : 1;
        Rect Diagonal(int x, int y) => new(
            x < 0 ? spot.X - LoupeGap - LoupeSize : spot.X + LoupeGap,
            y < 0 ? spot.Y - LoupeGap - LoupeSize : spot.Y + LoupeGap,
            LoupeSize,
            LoupeSize);

        double alongX = Math.Clamp(spot.X - (LoupeSize / 2), screen.Left, Math.Max(screen.Left, screen.Right - LoupeSize));
        double alongY = Math.Clamp(spot.Y - (LoupeSize / 2), screen.Top, Math.Max(screen.Top, screen.Bottom - LoupeSize));
        var diagonals = new[] { Diagonal(awayX, awayY), Diagonal(-awayX, awayY), Diagonal(awayX, -awayY), Diagonal(-awayX, -awayY) };
        var beside = new[]
        {
            new Rect(area.Right + LoupeGap, alongY, LoupeSize, LoupeSize),
            new Rect(area.Left - LoupeGap - LoupeSize, alongY, LoupeSize, LoupeSize),
            new Rect(alongX, area.Top - LoupeGap - LoupeSize, LoupeSize, LoupeSize),
            new Rect(alongX, area.Bottom + LoupeGap, LoupeSize, LoupeSize),
        }.OrderBy(box => (new Point(box.X + (LoupeSize / 2), box.Y + (LoupeSize / 2)) - spot).Length);

        foreach (var box in diagonals.Concat(beside))
        {
            if (screen.Contains(box) && !box.IntersectsWith(area))
            {
                return box.TopLeft;
            }
        }

        foreach (var box in diagonals)
        {
            if (screen.Contains(box))
            {
                return box.TopLeft; // no room outside: inside the area, still beside the spot
            }
        }

        return new Point(alongX, alongY);
    }

    /// <summary>
    /// The corner being dragged, or the spot on the edge being dragged that is level with the mouse. The moving edges are
    /// the ones nearest the mouse (the area may have turned over while it was dragged past its other side).
    /// </summary>
    private Point GrabbedSpot(Rect area, Point mouse)
    {
        double x = Math.Clamp(mouse.X, area.Left, area.Right);
        double y = Math.Clamp(mouse.Y, area.Top, area.Bottom);
        if (_activeHandle is not (SelectionHandle.Top or SelectionHandle.Bottom))
        {
            x = Nearest(x, area.Left, area.Right); // a corner, or the left or right edge
        }

        if (_activeHandle is not (SelectionHandle.Left or SelectionHandle.Right))
        {
            y = Nearest(y, area.Top, area.Bottom); // a corner, or the top or bottom edge
        }

        return new Point(x, y);
    }

    private static double Nearest(double value, double first, double second) =>
        Math.Abs(value - first) <= Math.Abs(value - second) ? first : second;

    /// <summary>Draws the area's outline just outside it, so the pixels along its edges stay in view.</summary>
    private static void PlaceOutside(Rectangle outline, Rect area)
    {
        double outset = outline.StrokeThickness / 2;
        PlaceRect(outline, new Rect(area.X - outset, area.Y - outset, area.Width + (2 * outset), area.Height + (2 * outset)));
    }
}
