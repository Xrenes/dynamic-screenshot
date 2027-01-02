using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using DynamicScreenshot.Core.Imaging;

namespace QShot.Android;

/// <summary>A button's colour on the bar: white, Locked orange, grey when it can't be used.</summary>
internal enum Tone
{
    Normal,
    Locked,
    Disabled,
}

/// <summary>One button of the bar: what it does, the Windows app's icon for it, and the word under it.</summary>
internal sealed record BarItem(string Id, int Icon, string Label, Tone Tone = Tone.Normal)
{
    public bool Enabled => Tone != Tone.Disabled;
}

/// <summary>Everything on the bar at one time: two buttons on the left, the row that swipes, the lock.</summary>
internal sealed record BarState(BarItem First, BarItem Second, IReadOnlyList<BarItem> Middle, BarItem Last)
{
    /// <summary>Where the row starts, when it changes to other buttons.</summary>
    public int MiddleIndex { get; init; }

    /// <summary>The tool in use, shown in red as on Windows.</summary>
    public string? Selected { get; init; }

    /// <summary>The stamp being placed ("start" or "stop"), shown in red too.</summary>
    public string? Stamp { get; init; }

    /// <summary>The colour the Color button shows.</summary>
    public int Swatch { get; init; } = QShotUi.MarkRed;
}

/// <summary>The bar's buttons. The icons are the Windows app's (Themes/Icons.xaml).</summary>
internal static class BarItems
{
    public static readonly BarItem Pen = new("pen", Resource.Drawable.ic_pen, "Pen");
    public static readonly BarItem Done = new("done", Resource.Drawable.ic_check, "Done");
    public static readonly BarItem Close = new("close", Resource.Drawable.ic_close, "Close");
    public static readonly BarItem Lock = new("lock", Resource.Drawable.ic_unlock, "Lock");
    public static readonly BarItem Locked = new("locked", Resource.Drawable.ic_lock, "Locked", Tone.Locked);
    /// <summary>The Start and Stop stamps, as on Windows: tap one, then the line where the long screenshot begins or ends.</summary>
    public static readonly BarItem Start = new("start", Resource.Drawable.ic_stamp, "Start");
    public static readonly BarItem StartPlaced = Start with { Label = "Start ✓" };
    public static readonly BarItem Stop = new("stop", Resource.Drawable.ic_stamp, "Stop");
    public static readonly BarItem StopUnused = Stop with { Tone = Tone.Disabled };

    public static readonly IReadOnlyList<BarItem> Actions =
    [
        new("copy", Resource.Drawable.ic_copy, "Copy"),
        new("save", Resource.Drawable.ic_save, "Save"),
        new("share", Resource.Drawable.ic_share, "Share"),
        new("print", Resource.Drawable.ic_print, "Print"),
    ];

    /// <summary>The drawing tools: the design's four first, Undo one swipe away, then the rest of the Windows tools.</summary>
    public static readonly IReadOnlyList<BarItem> Tools =
    [
        new("arrow", Resource.Drawable.ic_arrow, "Arrow"),
        new("text", Resource.Drawable.ic_text, "Text"),
        new("box", Resource.Drawable.ic_rectangle, "Box"),
        new("circle", Resource.Drawable.ic_ellipse, "Circle"),
        new("undo", Resource.Drawable.ic_undo, "Undo"),
        new("color", 0, "Color"),
        new("draw", Resource.Drawable.ic_pen, "Pen"),
        new("line", Resource.Drawable.ic_line, "Line"),
        new("marker", Resource.Drawable.ic_highlighter, "Marker"),
        new("steps", Resource.Drawable.ic_step, "Steps"),
        new("blur", Resource.Drawable.ic_blur, "Blur"),
        new("redact", Resource.Drawable.ic_redact, "Redact"),
    ];

    /// <summary>The tools that draw (Undo and Color are buttons, not tools).</summary>
    public static bool IsTool(string id) => id is not ("undo" or "color") && Tools.Any(tool => tool.Id == id);
}

/// <summary>
/// QShot's bar on the phone: two buttons that stay put on the left, a row of four in the middle that swipes round
/// and round, and the lock on the right. Each button is the Windows app's icon over its word.
/// </summary>
internal sealed class ToolBarView : LinearLayout
{
    private const int Columns = 7; // 2 fixed + 4 that swipe + 1 fixed

    private readonly SlotView _first;
    private readonly SlotView _second;
    private readonly SlotView _last;
    private readonly CarouselView _middle;
    private readonly TextView _note;
    private readonly Java.Lang.Runnable _hideNote;
    private BarState? _state;

    public ToolBarView(Context context, int slotWidth) : base(context)
    {
        Orientation = global::Android.Widget.Orientation.Horizontal;
        SetGravity(GravityFlags.CenterVertical);
        int pad = Pad(context), height = SlotHeight(context);
        SetPadding(pad, pad, pad, pad);
        Background = QShotUi.Rounded(context, QShotUi.BarFill, 18, QShotUi.BarBorder);
        Elevation = QShotUi.Dp(context, 8);

        _first = AddSlot(context, slotWidth, height);
        _second = AddSlot(context, slotWidth, height);
        AddView(Divider(context));
        var middle = new FrameLayout(context);
        _middle = new CarouselView(context, slotWidth, height);
        _middle.Tapped += (item, view) => Tapped?.Invoke(item, view);
        middle.AddView(_middle, new FrameLayout.LayoutParams(CarouselView.Shown * slotWidth, height));
        _note = new TextView(context) { Gravity = GravityFlags.Center, Visibility = ViewStates.Gone, Alpha = 0f, Clickable = true, Typeface = QShotUi.SemiBold };
        _note.SetTextColor(new Color(QShotUi.Text));
        _note.SetTextSize(ComplexUnitType.Sp, 12);
        _note.SetMaxLines(3);
        _note.SetLineSpacing(0, 0.95f);
        _note.SetPadding(QShotUi.Dp(context, 6), 0, QShotUi.Dp(context, 6), 0);
        _note.Click += (_, _) => HideNote();
        middle.AddView(_note, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        AddView(middle, new LayoutParams(CarouselView.Shown * slotWidth, height));
        AddView(Divider(context));
        _last = AddSlot(context, slotWidth, height);
        _hideNote = new Java.Lang.Runnable(HideNote);
    }

    /// <summary>A button was tapped (with its view, for what opens next to it).</summary>
    public event Action<BarItem, View>? Tapped;

    /// <summary>The first of the four buttons shown in the middle.</summary>
    public int MiddleIndex => _middle.Index;

    public BarState? State => _state;

    /// <summary>The bar's width of a button: seven across the screen, less its margins, at most 62 dp.</summary>
    public static int SlotWidthFor(Context context, int screenWidth)
    {
        int room = screenWidth - (2 * QShotUi.Dp(context, 8)) - (2 * Pad(context)) - (2 * DividerRoom(context));
        return Math.Min(QShotUi.Dp(context, 62), room / Columns);
    }

    /// <summary>The bar's size for that button width (the same on the capture screen and over the page).</summary>
    public static (int Width, int Height) SizeFor(Context context, int slotWidth) =>
        ((Columns * slotWidth) + (2 * Pad(context)) + (2 * DividerRoom(context)), SlotHeight(context) + (2 * Pad(context)));

    /// <summary>Shows these buttons; with <paramref name="animate"/> the ones that change flip over and the row swaps in.</summary>
    public void Show(BarState state, bool animate)
    {
        var old = _state;
        _state = state;
        Put(_first, old?.First, state.First, state, animate);
        Put(_second, old?.Second, state.Second, state, animate);
        Put(_last, old?.Last, state.Last, state, animate);
        _middle.SetItems(state.Middle, state.MiddleIndex, state.Selected, state.Swatch, animate);
    }

    /// <summary>A short message in place of the middle buttons for a moment (tap it to see them again).</summary>
    public void Note(string text, int milliseconds = 2600)
    {
        RemoveCallbacks(_hideNote);
        _note.Text = text;
        _note.Visibility = ViewStates.Visible;
        _note.Animate()?.Alpha(1f)?.SetDuration(160)?.Start();
        _middle.Animate()?.Alpha(0f)?.SetDuration(120)?.Start();
        PostDelayed(_hideNote, milliseconds);
    }

    private void HideNote()
    {
        RemoveCallbacks(_hideNote);
        _note.Animate()?.Alpha(0f)?.SetDuration(200)?.WithEndAction(new Java.Lang.Runnable(() => _note.Visibility = ViewStates.Gone))?.Start();
        _middle.Animate()?.Alpha(1f)?.SetDuration(220)?.Start();
    }

    private static void Put(SlotView slot, BarItem? old, BarItem item, BarState state, bool animate)
    {
        bool selected = item.Id == state.Selected || item.Id == state.Stamp;
        if (animate && old is not null && old != item)
        {
            slot.Flip(item, selected, state.Swatch);
        }
        else
        {
            slot.Bind(item, selected, state.Swatch);
        }
    }

    private SlotView AddSlot(Context context, int width, int height)
    {
        var slot = new SlotView(context);
        slot.Click += (_, _) =>
        {
            if (slot.Item is { Enabled: true } item)
            {
                Tapped?.Invoke(item, slot);
            }
        };
        AddView(slot, new LayoutParams(width, height));
        return slot;
    }

    private static View Divider(Context context)
    {
        var line = new View(context);
        line.SetBackgroundColor(new Color(QShotUi.BarBorder));
        line.LayoutParameters = new LayoutParams(DividerWidth(context), QShotUi.Dp(context, 30))
        {
            LeftMargin = DividerMargin(context),
            RightMargin = DividerMargin(context),
        };
        return line;
    }

    private static int Pad(Context context) => QShotUi.Dp(context, 6);

    private static int SlotHeight(Context context) => QShotUi.Dp(context, 54);

    private static int DividerWidth(Context context) => Math.Max(1, QShotUi.Dp(context, 1));

    private static int DividerMargin(Context context) => QShotUi.Dp(context, 4);

    private static int DividerRoom(Context context) => DividerWidth(context) + (2 * DividerMargin(context));
}

/// <summary>A button of the bar: the icon over its word. The tool in use is red, as on Windows.</summary>
internal sealed class SlotView : LinearLayout
{
    private readonly ImageView _icon;
    private readonly TextView _label;
    private ValueAnimator? _flip;
    private bool? _selected;

    public SlotView(Context context) : base(context)
    {
        Orientation = global::Android.Widget.Orientation.Vertical;
        SetGravity(GravityFlags.Center);
        Clickable = true;
        Focusable = true;
        _icon = new ImageView(context);
        _icon.SetScaleType(ImageView.ScaleType.FitCenter);
        AddView(_icon, new LayoutParams(QShotUi.Dp(context, 22), QShotUi.Dp(context, 22)));
        _label = new TextView(context) { Typeface = QShotUi.SemiBold, Gravity = GravityFlags.Center };
        _label.SetTextSize(ComplexUnitType.Sp, 10.5f);
        _label.SetSingleLine(true);
        _label.SetIncludeFontPadding(false);
        AddView(_label, new LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { TopMargin = QShotUi.Dp(context, 5) });
    }

    public BarItem? Item { get; private set; }

    public void Bind(BarItem item, bool selected, int swatch)
    {
        Item = item;
        ContentDescription = item.Label;
        _label.Text = item.Label;
        _label.SetTextColor(new Color(selected ? unchecked((int)0xFFFFFFFF) : LabelInk(item.Tone)));
        if (item.Id == "color")
        {
            _icon.SetImageDrawable(QShotUi.Swatch(Context!, swatch, 18));
        }
        else
        {
            var icon = Context!.GetDrawable(item.Icon)!.Mutate()!;
            icon.SetTint(selected ? unchecked((int)0xFFFFFFFF) : Ink(item.Tone));
            _icon.SetImageDrawable(icon);
        }

        Enabled = item.Enabled;
        if (_selected != selected)
        {
            _selected = selected;
            var fill = selected ? QShotUi.Rounded(Context!, QShotUi.Accent, 12) : null;
            Background = new RippleDrawable(ColorStateList.ValueOf(new Color(selected ? QShotUi.AccentPressed : QShotUi.BarBorder)), fill,
                QShotUi.Rounded(Context!, unchecked((int)0xFFFFFFFF), 12));
        }
    }

    /// <summary>Changes to another button with a quick flip: the old one shrinks away, the new one pops in.</summary>
    public void Flip(BarItem item, bool selected, int swatch)
    {
        _flip?.End();
        bool changed = false;
        var flip = ValueAnimator.OfFloat(0f, 1f)!;
        flip.SetDuration(300);
        flip.SetInterpolator(new LinearInterpolator());
        void Change()
        {
            if (!changed)
            {
                changed = true;
                Bind(item, selected, swatch);
            }
        }

        flip.Update += (_, e) =>
        {
            float f = e.Animation.AnimatedFraction;
            if (f < 0.3f)
            {
                Look(1f - (f / 0.3f));
                return;
            }

            Change();
            Look(Overshoot((f - 0.3f) / 0.7f));
        };
        flip.AnimationEnd += (_, _) =>
        {
            Change();
            Look(1f);
        };
        _flip = flip;
        flip.Start();
    }

    private void Look(float look)
    {
        float alpha = Math.Clamp(look, 0f, 1f);
        _icon.Alpha = alpha;
        _label.Alpha = alpha;
        _icon.ScaleX = _icon.ScaleY = 0.55f + (0.45f * look);
        _label.ScaleX = _label.ScaleY = 0.85f + (0.15f * look);
    }

    /// <summary>Eases from 0 to 1, going a little past 1 and back, like a button popping in.</summary>
    private static float Overshoot(float t)
    {
        const float Tension = 1.7f;
        t -= 1f;
        return (t * t * (((Tension + 1f) * t) + Tension)) + 1f;
    }

    private static int Ink(Tone tone) => tone switch
    {
        Tone.Locked => QShotUi.Orange,
        Tone.Disabled => QShotUi.Grey,
        _ => QShotUi.Text,
    };

    private static int LabelInk(Tone tone) => tone switch
    {
        Tone.Locked => QShotUi.Orange,
        Tone.Disabled => QShotUi.Grey,
        _ => QShotUi.Text,
    };
}

/// <summary>
/// The middle of the bar: four buttons at a time out of a longer row that goes round and round. A swipe drags the
/// row with the finger and it settles on whole buttons with an easing that slows down; a quick flick moves it one
/// button on. Each button that passes ticks, like a dial. When the row changes (the actions to the tools), the
/// buttons shown sink away and the new ones rise in one after another.
/// </summary>
internal sealed class CarouselView : ViewGroup
{
    public const int Shown = 4;

    private readonly int _slotWidth;
    private readonly int _slotHeight;
    private readonly int _slop;
    private readonly int _fling;
    private readonly int _fade;
    private readonly List<SlotView> _slots = [];
    private readonly Paint _fadeLeft;
    private Paint? _fadeRight;
    private IReadOnlyList<BarItem> _items = [];
    private string? _selected;
    private int _swatch = QShotUi.MarkRed;
    private float _position;   // the button at the left edge, in buttons (between two while it moves)
    private int _tick;
    private ValueAnimator? _settle;
    private VelocityTracker? _velocity;
    private bool _dragging;
    private float _downX;
    private float _downY;
    private float _lastX;
    private int _swap;         // counts row changes, so only the newest one lands

    public CarouselView(Context context, int slotWidth, int slotHeight) : base(context)
    {
        _slotWidth = slotWidth;
        _slotHeight = slotHeight;
        var config = ViewConfiguration.Get(context)!;
        _slop = config.ScaledTouchSlop;
        _fling = Math.Max(config.ScaledMinimumFlingVelocity * 4, QShotUi.Dp(context, 350));
        _fade = QShotUi.Dp(context, 5);
        _fadeLeft = FadePaint(0, _fade);
    }

    /// <summary>A button of the row was tapped.</summary>
    public event Action<BarItem, View>? Tapped;

    /// <summary>The first of the four buttons shown.</summary>
    public int Index => _items.Count == 0 ? 0 : Mod((int)MathF.Round(_position), _items.Count);

    public void SetItems(IReadOnlyList<BarItem> items, int index, string? selected, int swatch, bool animate)
    {
        _selected = selected;
        _swatch = swatch;
        bool same = _items.Count == items.Count && _items.Select(item => item.Id).SequenceEqual(items.Select(item => item.Id));
        _items = items;
        int swap = ++_swap;
        if (same && _slots.Count > 0)
        {
            foreach (var slot in _slots)
            {
                var item = items.First(i => i.Id == slot.Item!.Id);
                slot.Bind(item, item.Id == selected, swatch);
            }

            return;
        }

        var leaving = ShownSlots();
        if (!animate || leaving.Count == 0 || !IsLaidOut)
        {
            Build(index);
            return;
        }

        StopMoving();
        foreach (var slot in leaving)
        {
            slot.Animate()?.Alpha(0f)?.TranslationY(QShotUi.Dp(Context!, 9))?.SetStartDelay(0)?.SetDuration(110)?.SetInterpolator(new AccelerateInterpolator())?.Start();
        }

        PostDelayed(() =>
        {
            if (swap == _swap)
            {
                Build(index);
                Rise();
            }
        }, 120);
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        int width = MeasureSpec.MakeMeasureSpec(_slotWidth, MeasureSpecMode.Exactly);
        int height = MeasureSpec.MakeMeasureSpec(_slotHeight, MeasureSpecMode.Exactly);
        foreach (var slot in _slots)
        {
            slot.Measure(width, height);
        }

        SetMeasuredDimension(Shown * _slotWidth, _slotHeight);
    }

    protected override void OnLayout(bool changed, int l, int t, int r, int b)
    {
        foreach (var slot in _slots)
        {
            slot.Layout(0, 0, _slotWidth, _slotHeight);
        }

        Arrange();
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        _fadeRight = FadePaint(w, w - _fade);
    }

    /// <summary>The buttons at the ends fade into the bar as they slide out, instead of being cut off.</summary>
    protected override void DispatchDraw(Canvas canvas)
    {
        int layer = canvas.SaveLayer(0, 0, Width, Height, null);
        base.DispatchDraw(canvas);
        canvas.DrawRect(0, 0, _fade, Height, _fadeLeft);
        if (_fadeRight is not null)
        {
            canvas.DrawRect(Width - _fade, 0, Width, Height, _fadeRight);
        }

        canvas.RestoreToCount(layer);
    }

    public override bool OnInterceptTouchEvent(MotionEvent? e)
    {
        if (e is null || _slots.Count == 0)
        {
            return false;
        }

        Track(e);
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _downX = _lastX = e.GetX();
                _downY = e.GetY();
                if (_settle is { IsRunning: true })
                {
                    _settle.Cancel(); // caught while it moves: it stops under the finger
                    BeginDrag(e.GetX());
                    return true;
                }

                return false;
            case MotionEventActions.Move:
                float dx = e.GetX() - _downX, dy = e.GetY() - _downY;
                if (!_dragging && Math.Abs(dx) > _slop && Math.Abs(dx) > Math.Abs(dy))
                {
                    BeginDrag(e.GetX());
                    return true;
                }

                return _dragging;
            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                if (!_dragging)
                {
                    ForgetVelocity();
                }

                return false;
            default:
                return _dragging;
        }
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || _slots.Count == 0)
        {
            return false;
        }

        Track(e);
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _downX = _lastX = e.GetX();
                _downY = e.GetY();
                return true;
            case MotionEventActions.Move:
                if (!_dragging)
                {
                    if (Math.Abs(e.GetX() - _downX) <= _slop)
                    {
                        return true;
                    }

                    BeginDrag(e.GetX());
                }

                _position -= (e.GetX() - _lastX) / _slotWidth;
                _lastX = e.GetX();
                Arrange();
                return true;
            case MotionEventActions.Up:
                if (_dragging)
                {
                    _velocity?.ComputeCurrentVelocity(1000);
                    Settle(_velocity?.XVelocity ?? 0f);
                }

                _dragging = false;
                ForgetVelocity();
                return true;
            case MotionEventActions.Cancel:
                if (_dragging)
                {
                    Settle(0f);
                }

                _dragging = false;
                ForgetVelocity();
                return true;
            default:
                return true;
        }
    }

    private void BeginDrag(float x)
    {
        _dragging = true;
        _lastX = x;
        Parent?.RequestDisallowInterceptTouchEvent(true);
    }

    /// <summary>Lets go: a flick moves it one button on that way, else it settles on the nearest whole button.</summary>
    private void Settle(float velocityX)
    {
        float target = Math.Abs(velocityX) > _fling
            ? velocityX < 0 ? MathF.Floor(_position + 0.02f) + 1f : MathF.Ceiling(_position - 0.02f) - 1f
            : MathF.Round(_position);
        MoveTo(target);
    }

    private void MoveTo(float target)
    {
        _settle?.Cancel();
        float from = _position;
        if (Math.Abs(target - from) < 0.001f)
        {
            _position = target;
            Arrange();
            return;
        }

        var settle = ValueAnimator.OfFloat(0f, 1f)!;
        settle.SetDuration((long)Math.Clamp(170 + (90 * Math.Abs(target - from)), 170, 420));
        settle.SetInterpolator(new DecelerateInterpolator(1.7f));
        settle.Update += (_, e) =>
        {
            _position = from + ((target - from) * e.Animation.AnimatedFraction);
            Arrange();
        };
        _settle = settle;
        settle.Start();
    }

    private void StopMoving()
    {
        _settle?.Cancel();
        _settle = null;
        _position = MathF.Round(_position);
        _dragging = false;
    }

    /// <summary>Puts each button where the row is now; the ones off the ends are hidden.</summary>
    private void Arrange()
    {
        int total = _slots.Count;
        if (total == 0)
        {
            return;
        }

        _position = Mod(_position, total);
        for (int i = 0; i < total; i++)
        {
            float place = Mod(i - _position, total);
            if (place > total - 1)
            {
                place -= total; // coming in from the left
            }

            var slot = _slots[i];
            slot.TranslationX = place * _slotWidth;
            bool shown = place > -1f && place < Shown;
            var visibility = shown ? ViewStates.Visible : ViewStates.Invisible;
            if (slot.Visibility != visibility)
            {
                slot.Visibility = visibility;
            }

            bool whole = place > -0.01f && place < Shown - 0.99f;
            slot.ImportantForAccessibility = whole ? ImportantForAccessibility.Yes : ImportantForAccessibility.NoHideDescendants;
        }

        int tick = (int)MathF.Floor(_position + 0.5f);
        if (tick != _tick)
        {
            _tick = tick;
            if (_dragging || _settle is { IsRunning: true })
            {
                PerformHapticFeedback(FeedbackConstants.ClockTick);
            }
        }
    }

    /// <summary>Makes the row's buttons; a short row is put in twice, so the row is always full while it moves.</summary>
    private void Build(int index)
    {
        StopMoving();
        RemoveAllViews();
        _slots.Clear();
        int count = _items.Count;
        if (count == 0)
        {
            return;
        }

        int copies = count > Shown ? 1 : (Shown / count) + 1;
        for (int copy = 0; copy < copies; copy++)
        {
            foreach (var item in _items)
            {
                var slot = new SlotView(Context!);
                slot.Bind(item, item.Id == _selected, _swatch);
                slot.Click += (_, _) =>
                {
                    if (!_dragging && slot.Item is { Enabled: true } tapped)
                    {
                        Tapped?.Invoke(tapped, slot);
                    }
                };
                _slots.Add(slot);
                AddView(slot);
            }
        }

        _position = Mod(index, count);
        _tick = (int)_position;
        Arrange();
    }

    /// <summary>The new buttons rise into place one after another.</summary>
    private void Rise()
    {
        int order = 0;
        foreach (var slot in ShownSlots())
        {
            slot.Alpha = 0f;
            slot.TranslationY = QShotUi.Dp(Context!, 11);
            slot.Animate()?.Alpha(1f)?.TranslationY(0f)?.SetStartDelay(order++ * 38L)?.SetDuration(230)?.SetInterpolator(new DecelerateInterpolator(1.6f))?.Start();
        }
    }

    private List<SlotView> ShownSlots() =>
        _slots.Where(slot => slot.Visibility == ViewStates.Visible).OrderBy(slot => slot.TranslationX).ToList();

    private void Track(MotionEvent e)
    {
        _velocity ??= VelocityTracker.Obtain();
        _velocity?.AddMovement(e);
    }

    private void ForgetVelocity()
    {
        _velocity?.Recycle();
        _velocity = null;
    }

    private static Paint FadePaint(float from, float to)
    {
        var paint = new Paint();
        paint.SetShader(new LinearGradient(from, 0, to, 0, unchecked((int)0xFF000000), 0, Shader.TileMode.Clamp!));
        paint.SetXfermode(new PorterDuffXfermode(PorterDuff.Mode.DstOut!));
        return paint;
    }

    private static float Mod(float value, float count) => ((value % count) + count) % count;

    private static int Mod(int value, int count) => ((value % count) + count) % count;
}

/// <summary>
/// Where the bar goes for an area, as on Windows: under the area if there's room, else over it, else on the capture
/// screen inside it at its foot. A long screenshot keeps it outside instead, under an area made that much shorter
/// (anything over the page ends up in the picture). It stays clear of the status and navigation bars.
/// </summary>
internal static class BarPlacement
{
    public static (PixelRect Area, int X, int Y, bool Over) Place(Context context, PixelRect area, int width, int height,
        int statusBar, int navigationBar, int barWidth, int barHeight, bool keepOutside)
    {
        int gap = QShotUi.Dp(context, 10);
        int highest = statusBar + gap, lowest = height - navigationBar - gap;
        int y;
        bool over = false;
        if (area.Bottom + gap + barHeight <= lowest)
        {
            y = area.Bottom + gap;
        }
        else if (area.Y - gap - barHeight >= highest)
        {
            y = area.Y - gap - barHeight;
            over = true;
        }
        else if (keepOutside)
        {
            int end = Math.Min(area.Bottom, height - navigationBar) - barHeight - (2 * gap);
            area = PixelRect.FromEdges(area.X, area.Y, area.Right, Math.Max(area.Y + QShotUi.Dp(context, 48), end));
            y = area.Bottom + gap;
        }
        else
        {
            y = Math.Min(area.Bottom, lowest) - gap - barHeight;
        }

        y = QShotUi.Clamp(y, highest, lowest - barHeight);
        int x = QShotUi.Clamp(area.X + ((area.Width - barWidth) / 2), gap, width - barWidth - gap);
        return (area, x, y, over);
    }
}
