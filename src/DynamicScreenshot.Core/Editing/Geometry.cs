using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Editing;

/// <summary>A point in image pixel coordinates.</summary>
public readonly record struct PointD(double X, double Y)
{
    public PointD Offset(double dx, double dy) => new(X + dx, Y + dy);

    public double DistanceTo(PointD other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}

/// <summary>A rectangle in image pixel coordinates.</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public PointD Center => new(X + (Width / 2), Y + (Height / 2));

    public static RectD FromPoints(PointD a, PointD b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public RectD Offset(double dx, double dy) => this with { X = X + dx, Y = Y + dy };

    public RectD Inflate(double amount) => new(X - amount, Y - amount, Width + (2 * amount), Height + (2 * amount));

    public bool Contains(PointD point) => point.X >= X && point.X <= Right && point.Y >= Y && point.Y <= Bottom;

    public bool IntersectsWith(RectD other) => other.X < Right && other.Right > X && other.Y < Bottom && other.Bottom > Y;

    /// <summary>Smallest pixel rectangle that fully covers this rectangle.</summary>
    public PixelRect ToPixelRect() => PixelRect.FromEdges(
        (int)Math.Floor(X), (int)Math.Floor(Y), (int)Math.Ceiling(Right), (int)Math.Ceiling(Bottom));
}
