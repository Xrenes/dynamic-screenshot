using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using DynamicScreenshot.Core.Imaging;

namespace QShot.Android;

/// <summary>Where the capture screen put the bar, so it stays in the same place over the page, with the same buttons.</summary>
internal sealed record OverlaySpec(int BarX, int BarY, int SlotWidth, int MiddleIndex, int Swatch);

/// <summary>
/// What shows over the page during a long screenshot: the frame around the area, with the light dim around it, and
/// QShot's bar where the capture screen had it: the Start and Stop stamps, the tools, and Locked. Neither gets into the
/// picture: the capture screen already put the bar outside the area (making the area shorter if it had to). The frame
/// takes no touches, so the page under it scrolls as usual. (Android lets touches through a window of another app
/// only if it is at most 80 % opaque: the frame's window is drawn at 75 %.) With a stamp in hand, a layer over the
/// area takes the touches instead: its line follows the finger and goes where the finger lets go. No frames are taken
/// while that layer is up (its line would be in them).
/// </summary>
internal sealed class ScrollOverlay : IDisposable
{
    private readonly IWindowManager _windows;
    private readonly FrameView _frame;
    private readonly PixelRect _area;
    private StampCatcher? _catcher;
    private bool _shown;

    public ScrollOverlay(Context context, PixelRect area, int width, int height, OverlaySpec spec, Action<BarItem> tapped)
    {
        _windows = context.GetSystemService(Context.WindowService).JavaCast<IWindowManager>()!;
        _area = area;
        Bar = new ToolBarView(context, spec.SlotWidth);
        Bar.Show(Capturing(spec, selected: null, stamp: null, startPlaced: true), animate: false);
        Bar.Tapped += (item, _) => tapped(item);
        _frame = new FrameView(context, area, width, height);
        _windows.AddView(_frame, FrameParams(width, height));
        _windows.AddView(Bar, BarParams(spec.BarX, spec.BarY));
        _shown = true;
    }

    public ToolBarView Bar { get; }

    /// <summary>A stamp was put on a line of the area (counted from the area's top, in pixels).</summary>
    public event Action<StampKind, int>? StampPlaced;

    /// <summary>Whether the layer that places a stamp is up (the page under it can't be scrolled, and no frames are taken).</summary>
    public bool Catching => _catcher is not null;

    /// <summary>
    /// The bar while QShot captures: Start (placed; tap it to place it again), Stop (tap it, then the line where the
    /// screenshot ends), the tools, which wait for the picture, and Locked.
    /// </summary>
    public static BarState Capturing(OverlaySpec spec, string? selected, string? stamp, bool startPlaced) =>
        new(startPlaced ? BarItems.StartPlaced : BarItems.Start, BarItems.Stop, BarItems.Tools, BarItems.Locked)
        {
            MiddleIndex = spec.MiddleIndex,
            Selected = selected,
            Stamp = stamp,
            Swatch = spec.Swatch,
        };

    /// <summary>Puts the layer over the area that places <paramref name="kind"/>; <paramref name="start"/> shows where Start is now.</summary>
    public void Catch(StampKind kind, int? start)
    {
        if (!_shown)
        {
            return;
        }

        StopCatching();
        var catcher = new StampCatcher(_frame.Context!, kind, start);
        catcher.Placed += line => StampPlaced?.Invoke(kind, line);
        _windows.AddView(catcher, CatcherParams(_area));
        _catcher = catcher;
    }

    /// <summary>Takes the stamp layer away: the page scrolls again.</summary>
    public void StopCatching()
    {
        if (_catcher is { } catcher)
        {
            _catcher = null;
            Remove(catcher);
        }
    }

    public void Dispose()
    {
        if (!_shown)
        {
            return;
        }

        _shown = false;
        StopCatching();
        Remove(_frame);
        Remove(Bar);
    }

    private void Remove(View view)
    {
        try
        {
            _windows.RemoveViewImmediate(view);
        }
        catch (Java.Lang.Exception)
        {
            // already gone
        }
    }

    private static WindowManagerLayoutParams FrameParams(int width, int height)
    {
        var flags = WindowManagerFlags.NotTouchable | WindowManagerFlags.NotFocusable | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits;
        var layout = new WindowManagerLayoutParams(width, height, WindowManagerTypes.ApplicationOverlay, flags, Format.Translucent)
        {
            Gravity = GravityFlags.Top | GravityFlags.Left,
            X = 0,
            Y = 0,
            Alpha = 0.75f,
        };
        return OnTheWholeScreen(layout);
    }

    private static WindowManagerLayoutParams BarParams(int x, int y)
    {
        var flags = WindowManagerFlags.NotFocusable | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits;
        var layout = new WindowManagerLayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent,
            WindowManagerTypes.ApplicationOverlay, flags, Format.Translucent)
        {
            Gravity = GravityFlags.Top | GravityFlags.Left,
            X = x,
            Y = y,
        };
        return OnTheWholeScreen(layout);
    }

    /// <summary>The stamp layer: exactly over the area, taking its touches.</summary>
    private static WindowManagerLayoutParams CatcherParams(PixelRect area)
    {
        var flags = WindowManagerFlags.NotFocusable | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits;
        var layout = new WindowManagerLayoutParams(area.Width, area.Height, WindowManagerTypes.ApplicationOverlay, flags, Format.Translucent)
        {
            Gravity = GravityFlags.Top | GravityFlags.Left,
            X = area.X,
            Y = area.Y,
        };
        return OnTheWholeScreen(layout);
    }

    /// <summary>Placed in screen pixels, from the screen's top-left corner: not moved clear of the system bars or the camera.</summary>
    private static WindowManagerLayoutParams OnTheWholeScreen(WindowManagerLayoutParams layout)
    {
        layout.LayoutInDisplayCutoutMode = OperatingSystem.IsAndroidVersionAtLeast(30) ? LayoutInDisplayCutoutMode.Always : LayoutInDisplayCutoutMode.ShortEdges;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            layout.FitInsetsTypes = 0;
        }

        return layout;
    }

    /// <summary>The dim around the area and the frame just outside it.</summary>
    private sealed class FrameView : View
    {
        private readonly PixelRect _area;
        private readonly int _width;
        private readonly int _height;
        private readonly Paint _dim = QShotUi.Fill(QShotUi.Dim);
        private readonly Paint _halo;
        private readonly Paint _line;
        private readonly int[] _at = new int[2];

        public FrameView(Context context, PixelRect area, int width, int height) : base(context)
        {
            _area = area;
            _width = width;
            _height = height;
            (_halo, _line) = QShotUi.FramePaints(context);
        }

        protected override void OnDraw(Canvas canvas)
        {
            GetLocationOnScreen(_at); // in case Android placed the window anywhere but the screen's corner
            canvas.Save();
            canvas.Translate(-_at[0], -_at[1]);
            var frame = QShotUi.FrameAround(Context!, _area);
            canvas.DrawRect(0, 0, _width, frame.Top, _dim);
            canvas.DrawRect(0, frame.Bottom, _width, _height, _dim);
            canvas.DrawRect(0, frame.Top, frame.Left, frame.Bottom, _dim);
            canvas.DrawRect(frame.Right, frame.Top, _width, frame.Bottom, _dim);
            canvas.DrawRect(frame, _halo);
            canvas.DrawRect(frame, _line);
            canvas.Restore();
        }
    }

    /// <summary>
    /// The layer over the area while a stamp is in hand: the stamp's line follows the finger and is placed where it
    /// lets go; Start shows where it is now, when it is on the screen.
    /// </summary>
    private sealed class StampCatcher(Context context, StampKind kind, int? start) : View(context)
    {
        private readonly StampPainter _stamps = new(context);
        private float? _at;

        /// <summary>The line the stamp was put on, from the area's top.</summary>
        public event Action<int>? Placed;

        protected override void OnDraw(Canvas canvas)
        {
            var inside = new RectF(0, 0, Width, Height);
            if (kind == StampKind.Stop && start is int line && line >= 0 && line < Height)
            {
                _stamps.Draw(canvas, StampKind.Start, line, inside);
            }

            if (_at is float at)
            {
                _stamps.Draw(canvas, kind, at, inside);
            }
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null)
            {
                return false;
            }

            float line = Math.Clamp(e.GetY(), 0, Math.Max(0, Height - 1));
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                case MotionEventActions.Move:
                    _at = line;
                    break;
                case MotionEventActions.Up when _at is not null:
                    _at = null;
                    int placed = (int)MathF.Round(line);
                    Post(() => Placed?.Invoke(placed)); // after this touch: placing it takes this layer away
                    break;
                case MotionEventActions.PointerDown:
                case MotionEventActions.Cancel:
                    _at = null;
                    break;
            }

            Invalidate();
            return true;
        }
    }
}
