using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Views.Animations;
using DynamicScreenshot.Core.Imaging;
using Path = Android.Graphics.Path;

namespace QShot.Android;

/// <summary>
/// The capture screen's picture, as on Windows: the screen as it was, frozen, with a light dim around the area and the
/// frame (a white line on a dark halo, red dots on it) with its size above it. Drag a dot or an edge to resize the area,
/// drag inside to move it, drag outside it to draw a new one. While a dot or an edge is held, a magnifier shows it up
/// close over the finger. Everything is in screen pixels: the frozen screen is drawn 1:1.
/// </summary>
internal sealed class ChooserView : View
{
    [Flags]
    private enum Grip
    {
        None = 0,
        Left = 1,
        Top = 2,
        Right = 4,
        Bottom = 8,
        Move = 16,
        New = 32,
    }

    private const float Zoom = 2.5f;

    private readonly Bitmap _screen;
    private readonly int _width;
    private readonly int _height;
    private readonly int _slop;
    private readonly Paint _dim = QShotUi.Fill(QShotUi.Dim);
    private readonly Paint _halo;
    private readonly Paint _line;
    private readonly Paint _dotRing = QShotUi.Fill(unchecked((int)0xFFFFFFFF));
    private readonly Paint _dotFill = QShotUi.Fill(QShotUi.Accent);
    private readonly Paint _pill = QShotUi.Fill(QShotUi.Overlay);
    private readonly Paint _pillBorder;
    private readonly Paint _pillText;
    private readonly Paint _loupeLine;
    private readonly Paint _loupeHalo;
    private readonly Paint _loupeRing;
    private readonly Path _loupeClip = new();
    private readonly StampPainter _stamps;
    private PixelRect _area;
    private PixelRect _start;
    private Grip _grip;
    private float _downX;
    private float _downY;
    private bool _dragging;
    private PointF? _spot;   // what the magnifier shows (a corner, or the spot on an edge), while one is held
    private PointF? _finger;

    public ChooserView(Context context, Bitmap screen, PixelRect area) : base(context)
    {
        _screen = screen;
        _width = screen.Width;
        _height = screen.Height;
        _area = area;
        _slop = ViewConfiguration.Get(context)!.ScaledTouchSlop;
        (_halo, _line) = QShotUi.FramePaints(context);
        _pillBorder = QShotUi.Stroke(QShotUi.BorderStrong, Math.Max(1, Dp(1)));
        _pillText = new Paint(PaintFlags.AntiAlias) { Color = new Color(QShotUi.Text), TextSize = TypedValue.ApplyDimension(ComplexUnitType.Sp, 12, context.Resources!.DisplayMetrics) };
        _pillText.SetTypeface(QShotUi.SemiBold);
        _loupeLine = QShotUi.Stroke(QShotUi.Accent, Dp(3));
        _loupeHalo = QShotUi.Stroke(unchecked((int)0x8C000000), Dp(5));
        _loupeRing = QShotUi.Stroke(unchecked((int)0xFFE6E6E6), Dp(2.5f));
        _stamps = new StampPainter(context);
    }

    /// <summary>A finger started moving the area (the bars hide until it lets go).</summary>
    public event Action? DragStarted;

    /// <summary>The finger let go of the area.</summary>
    public event Action? AreaChanged;

    /// <summary>A stamp was put on a line of the area (in screen pixels).</summary>
    public event Action<StampKind, int>? StampPlaced;

    /// <summary>
    /// The stamp in hand, as on Windows: a finger puts its line on the area (it follows the finger, and stays where the
    /// finger lets go) instead of drawing or moving the area. Null: none.
    /// </summary>
    public StampKind? Stamping
    {
        get => _stamping;
        set
        {
            _stamping = value;
            _stampAt = null;
            Invalidate();
        }
    }

    /// <summary>The Start stamp's line, once it is placed (in screen pixels).</summary>
    public int? StartLine
    {
        get => _startLine;
        set
        {
            _startLine = value;
            Invalidate();
        }
    }

    private StampKind? _stamping;
    private float? _stampAt;
    private int? _startLine;

    /// <summary>The area to keep, in screen pixels.</summary>
    public PixelRect Area => _area;

    /// <summary>Where this view is on the screen (the bars are placed in screen pixels too).</summary>
    public int OffsetX { get; private set; }

    public int OffsetY { get; private set; }

    /// <summary>The size goes inside the area's corner when the bars stand over the area.</summary>
    public bool SizeInside
    {
        get => _sizeInside;
        set
        {
            _sizeInside = value;
            Invalidate();
        }
    }

    private bool _sizeInside;
    private bool _areaLocked;
    private MarkBoard? _board;
    private ValueAnimator? _areaAnimation;

    /// <summary>The marks drawn on the screen; with a tool in use, a finger draws instead of moving the area.</summary>
    public MarkBoard? Board
    {
        get => _board;
        set
        {
            if (_board is not null)
            {
                _board.Changed -= Invalidate;
            }

            _board = value;
            if (value is not null)
            {
                value.Changed += Invalidate;
            }

            Invalidate();
        }
    }

    /// <summary>The area can't be moved (while drawing, and once it is locked): its dots are hidden.</summary>
    public bool AreaLocked
    {
        get => _areaLocked;
        set
        {
            _areaLocked = value;
            KeepGesturesOffDots();
            Invalidate();
        }
    }

    /// <summary>The dim and the frame as they look over the page during a long screenshot (a little lighter).</summary>
    public bool LikeCapture
    {
        get => _likeCapture;
        set
        {
            _likeCapture = value;
            _dim.Alpha = value ? 0x59 * 3 / 4 : 0x59;
            _line.Alpha = value ? 191 : 255;
            _halo.Alpha = value ? 0x99 * 3 / 4 : 0x99;
            Invalidate();
        }
    }

    private bool _likeCapture;

    /// <summary>Moves the frame to another area smoothly (a locked area made shorter for the bar, or back).</summary>
    public void AnimateArea(PixelRect to)
    {
        _areaAnimation?.Cancel();
        var from = _area;
        if (from == to)
        {
            return;
        }

        var move = ValueAnimator.OfFloat(0f, 1f)!;
        move.SetDuration(260);
        move.SetInterpolator(new DecelerateInterpolator(1.6f));
        move.Update += (_, e) =>
        {
            float f = e.Animation.AnimatedFraction;
            int Mix(int a, int b) => a + (int)MathF.Round((b - a) * f);
            _area = PixelRect.FromEdges(Mix(from.X, to.X), Mix(from.Y, to.Y), Mix(from.Right, to.Right), Mix(from.Bottom, to.Bottom));
            Invalidate();
        };
        move.AnimationEnd += (_, _) =>
        {
            _area = to;
            KeepGesturesOffDots();
            Invalidate();
        };
        _areaAnimation = move;
        move.Start();
    }

    /// <summary>Sets the area straight away.</summary>
    public void SetArea(PixelRect area)
    {
        _areaAnimation?.Cancel();
        _area = area;
        KeepGesturesOffDots();
        Invalidate();
    }

    protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
    {
        base.OnLayout(changed, left, top, right, bottom);
        var at = new int[2];
        GetLocationOnScreen(at);
        OffsetX = at[0];
        OffsetY = at[1];
        KeepGesturesOffDots();
    }

    protected override void OnDraw(Canvas canvas)
    {
        canvas.Save();
        canvas.Translate(-OffsetX, -OffsetY);
        canvas.DrawBitmap(_screen, 0, 0, null);
        _board?.Draw(canvas);
        var a = _area;
        canvas.DrawRect(0, 0, _width, a.Y, _dim);
        canvas.DrawRect(0, a.Bottom, _width, _height, _dim);
        canvas.DrawRect(0, a.Y, a.X, a.Bottom, _dim);
        canvas.DrawRect(a.Right, a.Y, _width, a.Bottom, _dim);

        var frame = Frame();
        canvas.DrawRect(frame, _halo);
        canvas.DrawRect(frame, _line);
        float radius = Dp(7), ring = Dp(2);
        foreach (var (x, y) in _areaLocked ? [] : Dots(frame))
        {
            canvas.DrawCircle(x, y, radius, _dotRing);
            canvas.DrawCircle(x, y, radius - ring, _dotFill);
        }

        var inside = new RectF(a.X, a.Y, a.Right, a.Bottom);
        if (_startLine is int start)
        {
            _stamps.Draw(canvas, StampKind.Start, start, inside);
        }

        if (_stamping is StampKind stamping && _stampAt is float at)
        {
            _stamps.Draw(canvas, stamping, at, inside);
        }

        DrawSize(canvas, frame);
        if (_spot is PointF spot && _finger is PointF finger)
        {
            DrawLoupe(canvas, spot, finger);
        }

        canvas.Restore();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
        {
            return false;
        }

        float x = e.GetX() + OffsetX, y = e.GetY() + OffsetY;
        if (_stamping is StampKind kind)
        {
            Stamp(e, kind, y);
            return true;
        }

        if (_board?.Tool is not null)
        {
            Draw(e, x, y);
            return true;
        }

        if (_areaLocked)
        {
            return true; // the area stays put
        }

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _grip = GripAt(x, y);
                _downX = x;
                _downY = y;
                _start = _area;
                _dragging = false;
                return true;
            case MotionEventActions.Move:
                if (!_dragging)
                {
                    if (Math.Abs(x - _downX) < _slop && Math.Abs(y - _downY) < _slop)
                    {
                        return true;
                    }

                    _dragging = true;
                    DragStarted?.Invoke();
                }

                DragTo(x, y);
                Invalidate();
                return true;
            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                _spot = null;
                _finger = null;
                if (_dragging)
                {
                    _dragging = false;
                    KeepGesturesOffDots();
                    AreaChanged?.Invoke();
                }

                Invalidate();
                return true;
            default:
                return true;
        }
    }

    /// <summary>A finger with a tool: the mark follows it (a second finger stops it).</summary>
    private void Draw(MotionEvent e, float x, float y)
    {
        var board = _board!;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _drawingMark = board.Down(x, y);
                break;
            case MotionEventActions.Move when _drawingMark:
                board.Move(x, y);
                break;
            case MotionEventActions.Up when _drawingMark:
                _drawingMark = false;
                board.Up(x, y);
                break;
            case MotionEventActions.PointerDown:
            case MotionEventActions.Cancel:
                if (_drawingMark)
                {
                    _drawingMark = false;
                    board.Cancel();
                }

                break;
        }
    }

    private bool _drawingMark;

    /// <summary>A finger with a stamp: its line follows the finger across the area and stays where the finger lets go.</summary>
    private void Stamp(MotionEvent e, StampKind kind, float y)
    {
        float line = Math.Clamp(y, _area.Y, Math.Max(_area.Y, _area.Bottom - 1));
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
            case MotionEventActions.Move:
                _stampAt = line;
                break;
            case MotionEventActions.Up when _stampAt is not null:
                _stampAt = null;
                StampPlaced?.Invoke(kind, (int)MathF.Round(line));
                break;
            case MotionEventActions.PointerDown:
            case MotionEventActions.Cancel:
                _stampAt = null;
                break;
        }

        Invalidate();
    }

    /// <summary>The frame's place: just outside the area, but kept on the screen so it always shows.</summary>
    private RectF Frame()
    {
        var frame = QShotUi.FrameAround(Context!, _area);
        float half = Dp(5) / 2f;
        frame.Left = Math.Max(frame.Left, half);
        frame.Top = Math.Max(frame.Top, half);
        frame.Right = Math.Min(frame.Right, _width - half);
        frame.Bottom = Math.Min(frame.Bottom, _height - half);
        return frame;
    }

    /// <summary>The red dots: the corners, then the middles of the edges.</summary>
    private static (float X, float Y)[] Dots(RectF f) =>
    [
        (f.Left, f.Top), (f.Right, f.Top), (f.Right, f.Bottom), (f.Left, f.Bottom),
        (f.CenterX(), f.Top), (f.Right, f.CenterY()), (f.CenterX(), f.Bottom), (f.Left, f.CenterY()),
    ];

    private static readonly Grip[] DotGrips =
    [
        Grip.Left | Grip.Top, Grip.Right | Grip.Top, Grip.Right | Grip.Bottom, Grip.Left | Grip.Bottom,
        Grip.Top, Grip.Right, Grip.Bottom, Grip.Left,
    ];

    /// <summary>What a finger put down here takes hold of: the nearest dot, else an edge, else the inside or the outside.</summary>
    private Grip GripAt(float x, float y)
    {
        var frame = Frame();
        var dots = Dots(frame);
        float reach = Dp(28), best = float.MaxValue;
        var grip = Grip.None;
        for (int i = 0; i < dots.Length; i++)
        {
            float distance = MathF.Sqrt(((x - dots[i].X) * (x - dots[i].X)) + ((y - dots[i].Y) * (y - dots[i].Y)));
            if (distance <= reach && distance < best)
            {
                best = distance;
                grip = DotGrips[i];
            }
        }

        if (grip != Grip.None)
        {
            return grip;
        }

        float edge = Dp(18);
        if (y >= frame.Top - edge && y <= frame.Bottom + edge)
        {
            if (Math.Abs(x - frame.Left) <= edge)
            {
                return Grip.Left;
            }

            if (Math.Abs(x - frame.Right) <= edge)
            {
                return Grip.Right;
            }
        }

        if (x >= frame.Left - edge && x <= frame.Right + edge)
        {
            if (Math.Abs(y - frame.Top) <= edge)
            {
                return Grip.Top;
            }

            if (Math.Abs(y - frame.Bottom) <= edge)
            {
                return Grip.Bottom;
            }
        }

        return _area.Contains((int)x, (int)y) ? Grip.Move : Grip.New;
    }

    private void DragTo(float x, float y)
    {
        int dx = (int)MathF.Round(x - _downX), dy = (int)MathF.Round(y - _downY), min = Dp(32);
        var s = _start;
        int left = s.X, top = s.Y, right = s.Right, bottom = s.Bottom;
        switch (_grip)
        {
            case Grip.Move:
                left = QShotUi.Clamp(s.X + dx, 0, _width - s.Width);
                top = QShotUi.Clamp(s.Y + dy, 0, _height - s.Height);
                right = left + s.Width;
                bottom = top + s.Height;
                break;
            case Grip.New:
                left = QShotUi.Clamp((int)MathF.Min(_downX, x), 0, _width);
                right = QShotUi.Clamp((int)MathF.Max(_downX, x), 0, _width);
                top = QShotUi.Clamp((int)MathF.Min(_downY, y), 0, _height);
                bottom = QShotUi.Clamp((int)MathF.Max(_downY, y), 0, _height);
                if (right - left < min || bottom - top < min)
                {
                    return; // too small to be an area yet: the old one stays until it is bigger
                }

                _spot = new PointF(QShotUi.Clamp((int)x, 0, _width), QShotUi.Clamp((int)y, 0, _height));
                _finger = new PointF(x, y);
                break;
            default:
                if (_grip.HasFlag(Grip.Left))
                {
                    left = QShotUi.Clamp(s.X + dx, 0, right - min);
                }

                if (_grip.HasFlag(Grip.Right))
                {
                    right = QShotUi.Clamp(s.Right + dx, left + min, _width);
                }

                if (_grip.HasFlag(Grip.Top))
                {
                    top = QShotUi.Clamp(s.Y + dy, 0, bottom - min);
                }

                if (_grip.HasFlag(Grip.Bottom))
                {
                    bottom = QShotUi.Clamp(s.Bottom + dy, top + min, _height);
                }

                float spotX = _grip.HasFlag(Grip.Left) ? left : _grip.HasFlag(Grip.Right) ? right : Math.Clamp(x, left, right);
                float spotY = _grip.HasFlag(Grip.Top) ? top : _grip.HasFlag(Grip.Bottom) ? bottom : Math.Clamp(y, top, bottom);
                _spot = new PointF(spotX, spotY);
                _finger = new PointF(x, y);
                break;
        }

        _area = PixelRect.FromEdges(left, top, right, bottom);
    }

    /// <summary>The size ("W × H", as on Windows) above the area's top-left corner, or inside it when there's no room.</summary>
    private void DrawSize(Canvas canvas, RectF frame)
    {
        string text = $"{_area.Width} × {_area.Height}";
        float padX = Dp(9), padY = Dp(4), gap = Dp(8);
        var metrics = _pillText.GetFontMetrics()!;
        float textHeight = metrics.Descent - metrics.Ascent;
        float width = _pillText.MeasureText(text) + (2 * padX), height = textHeight + (2 * padY);
        float left = Math.Max(Dp(4), frame.Left), top = frame.Top - height - gap;
        if (SizeInside || top < Dp(4))
        {
            left = frame.Left + Dp(14);
            top = frame.Top + Dp(14);
        }

        left = Math.Min(left, _width - width - Dp(4));
        var box = new RectF(left, top, left + width, top + height);
        float radius = Dp(7);
        canvas.DrawRoundRect(box, radius, radius, _pill);
        canvas.DrawRoundRect(box, radius, radius, _pillBorder);
        canvas.DrawText(text, left + padX, top + padY - metrics.Ascent, _pillText);
    }

    /// <summary>
    /// The magnifier, as on Windows: the held corner (or spot on an edge) in the middle, 2.5 times as big, with the
    /// area's edges drawn through it. It sits above the finger, or under it near the top.
    /// </summary>
    private void DrawLoupe(Canvas canvas, PointF spot, PointF finger)
    {
        float radius = Dp(55), lift = Dp(115), margin = Dp(8);
        float cx = Math.Clamp(finger.X, radius + margin, _width - radius - margin);
        float cy = finger.Y - lift;
        if (cy - radius < margin)
        {
            cy = finger.Y + lift;
        }

        canvas.Save();
        _loupeClip.Reset();
        _loupeClip.AddCircle(cx, cy, radius, Path.Direction.Cw!);
        canvas.ClipPath(_loupeClip);
        canvas.DrawColor(Color.Black);
        float half = radius / Zoom;
        int left = Math.Max(0, (int)MathF.Floor(spot.X - half)), top = Math.Max(0, (int)MathF.Floor(spot.Y - half));
        int right = Math.Min(_width, (int)MathF.Ceiling(spot.X + half)), bottom = Math.Min(_height, (int)MathF.Ceiling(spot.Y + half));
        if (right > left && bottom > top)
        {
            var source = new Rect(left, top, right, bottom);
            canvas.DrawBitmap(_screen, source, Zoomed(left, top, right, bottom, spot, cx, cy), null);
        }

        var edges = Zoomed(_area.X, _area.Y, _area.Right, _area.Bottom, spot, cx, cy);
        canvas.DrawRect(edges, _loupeHalo);
        canvas.DrawRect(edges, _loupeLine);
        canvas.Restore();
        canvas.DrawCircle(cx, cy, radius, _loupeRing);
    }

    private static RectF Zoomed(float left, float top, float right, float bottom, PointF spot, float cx, float cy) =>
        new(cx + ((left - spot.X) * Zoom), cy + ((top - spot.Y) * Zoom), cx + ((right - spot.X) * Zoom), cy + ((bottom - spot.Y) * Zoom));

    /// <summary>
    /// Android's back gesture starts at the screen's left and right edges: the dots near them are kept out of it, so
    /// dragging them resizes the area instead of closing the screen.
    /// </summary>
    private void KeepGesturesOffDots()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            return;
        }

        int size = Dp(56), near = Dp(48);
        var rects = new List<Rect>();
        foreach (var (x, y) in _areaLocked ? [] : Dots(Frame()))
        {
            if (x < near || x > _width - near)
            {
                int cx = (int)x - OffsetX, cy = (int)y - OffsetY;
                rects.Add(new Rect(cx - (size / 2), cy - (size / 2), cx + (size / 2), cy + (size / 2)));
            }
        }

        SystemGestureExclusionRects = rects;
    }

    private int Dp(float dp) => QShotUi.Dp(Context!, dp);
}
