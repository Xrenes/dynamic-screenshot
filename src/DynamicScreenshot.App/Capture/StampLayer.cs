using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace DynamicScreenshot.App.Capture;

internal enum StampKind
{
    Start,
    Stop,
}

/// <summary>
/// The line that follows the mouse while a Start or Stop stamp is being placed on the page; nothing stays on the page
/// afterwards. Also draws the labelled stamps for the live preview.
/// </summary>
internal sealed class StampLayer : FrameworkElement
{
    private static readonly Brush StartBrush = Frozen(Color.FromRgb(0x16, 0xA3, 0x4A));
    private static readonly Brush StopBrush = Frozen(Color.FromRgb(0xDC, 0x26, 0x26));
    private static readonly Brush HitBrush = Frozen(Color.FromArgb(1, 0, 0, 0)); // invisible, but catches the mouse

    private State _state = new(StampKind.Start, null, true, false);

    public StampLayer()
    {
        ClipToBounds = true;
    }

    public void Update(State state)
    {
        if (state != _state)
        {
            _state = state;
            InvalidateVisual();
        }
    }

    /// <summary>One stamp: a line across, with its badge on the side that is kept.</summary>
    public static void Draw(DrawingContext dc, StampKind kind, double at, double cross, double length, bool vertical, double fontSize)
    {
        var brush = kind == StampKind.Start ? StartBrush : StopBrush;
        double thickness = Math.Max(2, fontSize / 6);
        var text = new FormattedText(
            kind == StampKind.Start ? "START" : "STOP",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            fontSize,
            Brushes.White,
            1);
        double width = text.Width + fontSize;
        double height = text.Height + (fontSize / 3);
        double along = vertical ? height : width;
        double badge = Math.Clamp(kind == StampKind.Start ? at : at - along, 0, Math.Max(0, length - along));
        var line = vertical ? new Rect(0, at - (thickness / 2), cross, thickness) : new Rect(at - (thickness / 2), 0, thickness, cross);
        var box = vertical ? new Rect(Math.Max(0, cross - width - fontSize), badge, width, height) : new Rect(badge, fontSize, width, height);
        dc.DrawRectangle(brush, null, line);
        dc.DrawRoundedRectangle(brush, new Pen(Brushes.White, fontSize / 12), box, fontSize / 4, fontSize / 4);
        dc.DrawText(text, new Point(box.X + ((box.Width - text.Width) / 2), box.Y + ((box.Height - text.Height) / 2)));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var s = _state;
        if (s.CatchesMouse)
        {
            drawingContext.DrawRectangle(HitBrush, null, new Rect(RenderSize));
        }

        if (s.At is { } at)
        {
            const double thickness = 2;
            drawingContext.DrawRectangle(
                s.Placing == StampKind.Start ? StartBrush : StopBrush,
                null,
                s.Vertical ? new Rect(0, at - (thickness / 2), ActualWidth, thickness) : new Rect(at - (thickness / 2), 0, thickness, ActualHeight));
        }
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <param name="Placing">The stamp being placed.</param>
    /// <param name="At">Where along the scroll axis the mouse is, or null when it isn't over the area.</param>
    /// <param name="CatchesMouse">Whether clicks land here rather than on the app underneath.</param>
    public sealed record State(StampKind Placing, double? At, bool Vertical, bool CatchesMouse);
}
