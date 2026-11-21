using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicScreenshot.App.Controls;

/// <summary>
/// A loading indicator: a faint ring with a turning accent arc. It only animates while visible, so a hidden
/// spinner costs nothing.
/// </summary>
internal sealed class Spinner : FrameworkElement
{
    private const double DefaultSize = 28;
    private static readonly Duration Turn = new(TimeSpan.FromSeconds(0.9));

    private readonly RotateTransform _rotation = new();

    public Spinner()
    {
        RenderTransform = _rotation;
        RenderTransformOrigin = new Point(0.5, 0.5);
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Animate(IsVisible);
    }

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsNaN(Width) ? DefaultSize : Width,
        double.IsNaN(Height) ? DefaultSize : Height);

    protected override void OnRender(DrawingContext drawingContext)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }

        double thickness = Math.Max(2, size / 9);
        double radius = (size - thickness) / 2;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var accent = TryFindResource("Brush.Accent") as Brush ?? Brushes.DodgerBlue;
        var track = new Pen(new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)), thickness);
        drawingContext.DrawEllipse(null, track, center, radius, radius);

        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(center.X, center.Y - radius), isFilled: false, isClosed: false);
            context.ArcTo(new Point(center.X + radius, center.Y), new Size(radius, radius), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        arc.Freeze();
        drawingContext.DrawGeometry(null, new Pen(accent, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }

    private void Animate(bool on) => _rotation.BeginAnimation(
        RotateTransform.AngleProperty,
        on ? new DoubleAnimation(0, 360, Turn) { RepeatBehavior = RepeatBehavior.Forever } : null);
}
