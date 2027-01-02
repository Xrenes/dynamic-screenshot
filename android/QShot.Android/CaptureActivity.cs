using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Media.Projection;
using Android.OS;
using Android.Provider;
using Android.Util;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using DynamicScreenshot.Core.Imaging;

namespace QShot.Android;

/// <summary>
/// QShot's capture screen and its result, with one bar that changes with what you're doing:
/// <list type="bullet">
/// <item>Preview: the screen frozen, the area in a frame (drag its red dots or edges, drag inside to move it, outside
/// to draw a new one). Pen, Close | Copy, Save, Share, Print | Lock.</item>
/// <item>Edit (Pen): draw on the area. Done keeps the marks, Close drops them | the tools | Lock.</item>
/// <item>After Lock: the area is fixed (made shorter if the bar needs room outside it). Start, Stop (not yet) | the
/// tools | Locked (tap it to unlock). Start and Stop are stamps, as on Windows: tap Start, then the line where the
/// long screenshot begins.</item>
/// <item>Capturing (the Start stamp placed): this screen closes and the page scrolls under the frame; the bar stays
/// over it. Tap Stop, then the line on the page where the screenshot ends.</item>
/// <item>After Stop: the long screenshot, joined. Pen, Close | Copy, Save, Share, Print | Lock (another one).</item>
/// </list>
/// The first time, it asks Android to allow the screen capture ("Start now"); the session then stays open, so it
/// doesn't ask again.
/// </summary>
[Activity(Theme = "@android:style/Theme.Translucent.NoTitleBar", ExcludeFromRecents = true, LaunchMode = LaunchMode.SingleTask,
    TaskAffinity = "com.qrarg.qshot.capture", Exported = false,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode)]
public sealed class CaptureActivity : Activity
{
    private enum Stage
    {
        Preview,
        Edit,
        Locked,
        Result,
        ResultEdit,
    }

    private const int ConsentRequest = 7;
    private const string DoneAction = "com.qrarg.qshot.SHOW_LONG";
    private const string Tag = "QShot";

    private Stage _stage;
    private PixelBuffer? _screen;      // the screen as it was (the capture screen)
    private LongResult? _long;         // the long screenshot (the result screen)
    private Bitmap? _screenBitmap;
    private FrameLayout? _root;
    private ChooserView? _chooser;
    private ResultView? _result;
    private ToolBarView? _bar;
    private TextView? _hint;
    private Java.Lang.Runnable? _hideHint;
    private (View Scrim, View Row)? _palette;
    private MarkBoard? _board;
    private List<Mark>? _beforeEdit;   // the marks when Pen was tapped: Close goes back to them
    private string? _tool;             // the tool in use
    private int _toolsIndex;           // where the row of tools was last
    private int _slotWidth;
    private int[] _bars = [0, 0];      // the status bar's and the navigation bar's heights, in pixels
    private (int X, int Y) _barAt;     // the bar, in screen pixels (where the bar over the page goes too)
    private float _barX;
    private float _barY;
    private PixelRect _unlocked;       // the area before Lock made it shorter
    private PixelRect _locked;         // the area a long screenshot takes
    private PixelRect? _lockWith;      // Lock on a result: the next capture screen locks this area straight away
    private bool _stamping;            // the Start stamp is in hand: a finger puts its line on the area
    private int? _startLine;           // where the Start stamp was put, in screen pixels
    private bool _overlay;             // the frame and the bar can stay over the page while it scrolls
    private bool _started;
    private bool _working;             // an action is being done: other taps wait
    private bool _waitingForOverlay;   // Android's "Display over other apps" page is open
    private bool _kept;                // the picture was saved, copied, shared or printed
    private long _closeArmedUntil;     // Close on an unsaved result was tapped once
    private int _orientation;

    /// <summary>Marks drawn on the screen before Start; the result puts them where their content ended up.</summary>
    internal static CarriedMarks? Carried { get; private set; }

    /// <summary>Opens the capture screen (asking Android first if no session is open).</summary>
    internal static Intent Start(Context context) => new Intent(context, typeof(CaptureActivity)).AddFlags(ActivityFlags.NewTask);

    /// <summary>Stops the long screenshot being taken and shows it.</summary>
    internal static Intent Done(Context context) =>
        new Intent(context, typeof(CaptureActivity)).SetAction(DoneAction).AddFlags(ActivityFlags.NewTask);

    /// <summary>Undo on the bar over the page: takes the last mark drawn before Start off; false if there was none.</summary>
    internal static bool UndoCarried()
    {
        if (Carried is not { Marks.Count: > 0 } carried)
        {
            return false;
        }

        carried.Marks.RemoveAt(carried.Marks.Count - 1);
        return true;
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        OverridePendingTransition(0, 0);
        _orientation = (int)Resources!.Configuration!.Orientation;
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackCallback(OnBack));
        }

        Begin(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (!_started)
        {
            Begin(intent);
        }
    }

    private async void Begin(Intent? intent)
    {
        _started = true;
        try
        {
            if (intent?.Action == DoneAction || CaptureService.IsScrolling)
            {
                var result = await CaptureService.FinishLongAsync(this);
                if (result is null)
                {
                    Close();
                }
                else
                {
                    ShowResult(result);
                }

                return;
            }

            if (CaptureService.IsLive)
            {
                ShowChooser(await CaptureService.ScreenAsync(this));
                return;
            }

            var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
            var ask = OperatingSystem.IsAndroidVersionAtLeast(34)
                ? manager.CreateScreenCaptureIntent(MediaProjectionConfig.CreateConfigForDefaultDisplay()) // the whole screen: it's what scrolls
                : manager.CreateScreenCaptureIntent();
            StartActivityForResult(ask, ConsentRequest);
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
            Close();
        }
    }

    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ConsentRequest)
        {
            return;
        }

        if (resultCode != Result.Ok || data is null)
        {
            Log.Info(Tag, "The screen capture wasn't allowed (Cancel).");
            Close();
            return;
        }

        try
        {
            ShowChooser(await CaptureService.OpenAsync(this, (int)resultCode, data));
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
            Close();
        }
    }

    // ---------------------------------------------------------------- the capture screen

    private void ShowChooser(PixelBuffer? screen)
    {
        if (IsFinishing || IsDestroyed)
        {
            return;
        }

        if (screen is null)
        {
            QShotUi.Toast(this, "No picture came from the screen. Try again.");
            Close();
            return;
        }

        ClearViews();
        _screen = screen;
        _long = null;
        _kept = false;
        _bars = SystemBars();
        GoFullScreen();
        var whole = new PixelRect(0, 0, screen.Width, screen.Height);
        var area = QShotPrefs.WholeScreen(this) ? whole : PixelRect.FromEdges(0, _bars[0], screen.Width, screen.Height - _bars[1]);
        var lockWith = _lockWith;
        _lockWith = null;
        if (lockWith is PixelRect again && !again.Intersect(whole).IsEmpty)
        {
            area = again.Intersect(whole);
        }

        _root = new FrameLayout(this);
        _root.SetBackgroundColor(Color.Black);
        _screenBitmap = QShotUi.ToBitmap(screen);
        _board = NewBoard(screen);
        _stamping = false;
        _startLine = null;
        var chooser = _chooser = new ChooserView(this, _screenBitmap, area) { Board = _board };
        chooser.DragStarted += () => ShowBar(false);
        chooser.AreaChanged += () => PlaceBar(chooser.Area, keepOutside: false, animate: false);
        chooser.StampPlaced += OnStampPlaced;
        _root.AddView(chooser, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _slotWidth = ToolBarView.SlotWidthFor(this, screen.Width);
        AddBarAndHint();
        SetContentView(_root);
        _stage = Stage.Preview;
        _root.Post(() =>
        {
            if (_chooser is null)
            {
                return;
            }

            ShowStage(animate: false);
            PlaceBar(_chooser.Area, keepOutside: false, animate: false);
            if (lockWith is not null)
            {
                Lock(); // Lock on the last result: the same area, locked again
            }
        });
        Log.Info(Tag, $"Capture screen: {screen.Width} × {screen.Height} px; the area starts at {area.Width} × {area.Height} px.");
    }

    private void AddBarAndHint()
    {
        _bar = new ToolBarView(this, _slotWidth) { Alpha = 0f };
        _bar.Tapped += OnBarTapped;
        _root!.AddView(_bar, TopLeft());
        _hint = QShotUi.Pill(this, "");
        _hint.SetTextSize(ComplexUnitType.Sp, 12.5f);
        _hint.SetMaxWidth(Resources!.DisplayMetrics!.WidthPixels - Dp(40));
        _hint.Gravity = GravityFlags.Center;
        _hint.Alpha = 0f;
        _hint.Visibility = ViewStates.Gone;
        _root.AddView(_hint, TopLeft());
        _hideHint = new Java.Lang.Runnable(HideHint);
    }

    private MarkBoard NewBoard(PixelBuffer picture) => new(this, picture) { AskForText = AskForText };

    /// <summary>The bar for each stage, as in the design.</summary>
    private BarState BarFor(Stage stage)
    {
        int swatch = _board?.ColorForTool ?? QShotUi.MarkRed;
        return stage switch
        {
            Stage.Edit or Stage.ResultEdit => new BarState(BarItems.Done, BarItems.Close, BarItems.Tools, BarItems.Lock)
            {
                MiddleIndex = _toolsIndex,
                Selected = _tool,
                Swatch = swatch,
            },
            Stage.Locked => new BarState(_startLine is null ? BarItems.Start : BarItems.StartPlaced, BarItems.StopUnused, BarItems.Tools, BarItems.Locked)
            {
                MiddleIndex = _toolsIndex,
                Selected = _stamping ? null : _tool,
                Stamp = _stamping ? "start" : null,
                Swatch = swatch,
            },
            _ => new BarState(BarItems.Pen, BarItems.Close, BarItems.Actions, BarItems.Lock),
        };
    }

    /// <summary>Shows the stage: its bar (the buttons that change flip over, the row swaps in), what a finger does, its hint.</summary>
    private void ShowStage(bool animate)
    {
        if (_bar is null || _board is null)
        {
            return;
        }

        if (ReferenceEquals(_bar.State?.Middle, BarItems.Tools))
        {
            _toolsIndex = _bar.MiddleIndex;
        }

        bool drawing = _stage is Stage.Edit or Stage.ResultEdit or Stage.Locked;
        _stamping &= _stage == Stage.Locked;
        _board.Tool = drawing && !_stamping ? ToolFor(_tool) : null;
        _bar.Show(BarFor(_stage), animate);
        if (_chooser is not null)
        {
            _chooser.AreaLocked = _stage is Stage.Edit or Stage.Locked;
            _chooser.LikeCapture = _stage == Stage.Locked && _overlay;
            _chooser.Stamping = _stamping ? StampKind.Start : null;
        }

        if (_result is not null)
        {
            _result.Drawing = _stage == Stage.ResultEdit;
        }

        string? hint = _stage switch
        {
            Stage.Preview => "Tap Pen to draw on it, or Lock to take a long screenshot of the area.",
            Stage.Edit => "Draw on the area. Tap Done to keep your marks.",
            Stage.Locked => "The area is fixed. Tap Start, then the line where the long screenshot begins.",
            Stage.Result => "QShot joined the captured parts. Copy, save or share the result.",
            Stage.ResultEdit => "Draw with one finger, scroll with two. Tap Done to keep your marks.",
            _ => null,
        };
        string key = _stage == Stage.Locked ? "locked-stamps" : _stage.ToString().ToLowerInvariant(); // its words changed
        if (hint is not null && !_stamping && QShotPrefs.TakeHint(this, key))
        {
            Say(hint);
        }
    }

    /// <summary>
    /// The bar, as on Windows: under the area if there's room, else over it, else inside it at its foot; for a long
    /// screenshot always outside, under an area made shorter. Gives the area that leaves (the same, or shorter).
    /// </summary>
    private (PixelRect Area, int X, int Y, bool Over) PlaceBar(PixelRect area, bool keepOutside, bool animate)
    {
        var (width, height) = ToolBarView.SizeFor(this, _slotWidth);
        var placed = BarPlacement.Place(this, area, _screen!.Width, _screen.Height, _bars[0], _bars[1], width, height, keepOutside);
        _barAt = (placed.X, placed.Y);
        if (_chooser is not null)
        {
            _chooser.SizeInside = placed.Over;
        }

        PutBar(placed.X - (_chooser?.OffsetX ?? 0), placed.Y - (_chooser?.OffsetY ?? 0), animate);
        return placed;
    }

    /// <summary>Puts the bar (in the screen's view), gliding there if it is already showing.</summary>
    private void PutBar(float x, float y, bool animate)
    {
        if (_bar is null)
        {
            return;
        }

        _barX = x;
        _barY = y;
        if (animate && _bar.Visibility == ViewStates.Visible && _bar.Alpha > 0.5f)
        {
            _bar.Animate()?.TranslationX(x)?.TranslationY(y)?.SetDuration(260)?.SetInterpolator(new DecelerateInterpolator(1.6f))?.Start();
        }
        else
        {
            _bar.TranslationX = x;
            _bar.TranslationY = y;
        }

        ShowBar(true);
        PlaceHint();
    }

    private void ShowBar(bool show)
    {
        var bar = _bar;
        if (bar is null)
        {
            return;
        }

        if (show)
        {
            bar.Visibility = ViewStates.Visible;
            bar.Animate()?.Alpha(1f)?.SetDuration(160)?.Start();
            return;
        }

        HideHint();
        bar.Animate()?.Alpha(0f)?.SetDuration(90)?.WithEndAction(new Java.Lang.Runnable(() =>
        {
            if (bar.Alpha < 0.01f)
            {
                bar.Visibility = ViewStates.Invisible;
            }
        }))?.Start();
    }

    private void OnBarTapped(BarItem item, View view)
    {
        if (_working)
        {
            return;
        }

        HidePalette();
        switch (item.Id)
        {
            case "pen":
                EnterEdit();
                break;
            case "done":
                LeaveEdit(keep: true);
                break;
            case "close":
                OnBack();
                break;
            case "lock":
                Lock();
                break;
            case "locked":
                Unlock();
                break;
            case "start":
                PickStart();
                break;
            case "copy":
            case "save":
            case "share":
            case "print":
                Act(item.Id);
                break;
            case "undo":
                if (_board?.Undo() != true)
                {
                    Say("Nothing to undo.", 1800);
                }

                break;
            case "color":
                ShowPalette(view);
                break;
            default:
                if (BarItems.IsTool(item.Id))
                {
                    ChooseTool(item.Id);
                }

                break;
        }
    }

    // ---------------------------------------------------------------- drawing

    private void EnterEdit()
    {
        if (_board is null)
        {
            return;
        }

        _beforeEdit = _board.Snapshot();
        _tool ??= QShotPrefs.LastTool(this);
        _stage = _stage == Stage.Result ? Stage.ResultEdit : Stage.Edit;
        ShowStage(animate: true);
    }

    /// <summary>Done keeps the marks; Close (or Back) puts them back as they were when Pen was tapped.</summary>
    private void LeaveEdit(bool keep)
    {
        if (_board is null)
        {
            return;
        }

        _board.Cancel();
        if (!keep && _beforeEdit is not null)
        {
            _board.Restore(_beforeEdit);
        }

        _beforeEdit = null;
        _stage = _stage == Stage.ResultEdit ? Stage.Result : Stage.Preview;
        ShowStage(animate: true);
    }

    /// <summary>Picks a tool (tapping the one in use puts it away). A stamp in hand is put down.</summary>
    private void ChooseTool(string id)
    {
        if (_stamping)
        {
            _stamping = false;
            if (_chooser is not null)
            {
                _chooser.Stamping = null;
            }

            HideHint();
            _tool = id;
        }
        else
        {
            _tool = _tool == id ? null : id;
        }

        if (_tool is not null)
        {
            QShotPrefs.SetLastTool(this, _tool);
        }

        if (_board is not null)
        {
            _board.Tool = ToolFor(_tool);
        }

        _bar?.Show(BarFor(_stage), animate: false);
    }

    private static MarkTool? ToolFor(string? id) => id switch
    {
        "arrow" => MarkTool.Arrow,
        "text" => MarkTool.Text,
        "box" => MarkTool.Box,
        "circle" => MarkTool.Circle,
        "draw" => MarkTool.Pen,
        "line" => MarkTool.Line,
        "marker" => MarkTool.Marker,
        "steps" => MarkTool.Steps,
        "blur" => MarkTool.Blur,
        "redact" => MarkTool.Redact,
        _ => null,
    };

    /// <summary>The Windows editor's colours in a row over the Color button.</summary>
    private void ShowPalette(View anchor)
    {
        if (_root is null || _board is null)
        {
            return;
        }

        HidePalette();
        var scrim = new View(this) { Clickable = true };
        scrim.Click += (_, _) => HidePalette();
        var row = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal, Elevation = Dp(10) };
        row.Background = QShotUi.Rounded(this, QShotUi.BarFill, 16, QShotUi.BarBorder);
        row.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
        int current = _board.ColorForTool;
        string[] names = ["Red", "Orange", "Yellow", "Green", "Blue", "Purple", "White", "Black"];
        for (int i = 0; i < QShotUi.MarkColors.Length; i++)
        {
            int color = QShotUi.MarkColors[i];
            var swatch = new View(this) { Clickable = true, ContentDescription = names[i] };
            swatch.Background = QShotUi.Swatch(this, color, 28, color == current);
            swatch.Click += (_, _) =>
            {
                _board?.SetColorForTool(color);
                HidePalette();
                _bar?.Show(BarFor(_stage), animate: false);
            };
            row.AddView(swatch, new LinearLayout.LayoutParams(Dp(30), Dp(30)) { LeftMargin = Dp(4), RightMargin = Dp(4) });
        }

        _root.AddView(scrim, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _root.AddView(row, TopLeft());
        var unbounded = View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
        row.Measure(unbounded, unbounded);
        int[] at = new int[2], rootAt = new int[2];
        anchor.GetLocationInWindow(at);
        _root.GetLocationInWindow(rootAt);
        int x = QShotUi.Clamp(at[0] - rootAt[0] + ((anchor.Width - row.MeasuredWidth) / 2), Dp(8), _root.Width - row.MeasuredWidth - Dp(8));
        int y = at[1] - rootAt[1] - row.MeasuredHeight - Dp(12);
        if (y < Dp(8))
        {
            y = at[1] - rootAt[1] + anchor.Height + Dp(12);
        }

        row.TranslationX = x;
        row.TranslationY = y;
        row.PivotX = row.MeasuredWidth / 2f;
        row.PivotY = row.MeasuredHeight;
        row.Alpha = 0f;
        row.ScaleX = row.ScaleY = 0.9f;
        row.Animate()?.Alpha(1f)?.ScaleX(1f)?.ScaleY(1f)?.SetDuration(170)?.SetInterpolator(new DecelerateInterpolator(1.5f))?.Start();
        _palette = (scrim, row);
    }

    private void HidePalette()
    {
        if (_palette is not { } palette)
        {
            return;
        }

        _palette = null;
        _root?.RemoveView(palette.Scrim);
        _root?.RemoveView(palette.Row);
    }

    /// <summary>The Text tool: asks for the words; they go where the screen was tapped.</summary>
    private void AskForText(PointF at, Action<string> add)
    {
        var field = new EditText(this) { Hint = "Text" };
        field.SetMaxLines(4);
        var box = new FrameLayout(this);
        box.SetPadding(Dp(20), Dp(8), Dp(20), 0);
        box.AddView(field);
        var dialog = new AlertDialog.Builder(this, global::Android.Resource.Style.ThemeDeviceDefaultDialogAlert)!
            .SetTitle("Add text")!
            .SetView(box)!
            .SetPositiveButton("Add", (_, _) => add(field.Text ?? ""))!
            .SetNegativeButton("Cancel", (_, _) => { })!
            .Create()!;
        dialog.Window?.SetSoftInputMode(SoftInput.StateVisible);
        dialog.Show();
        field.RequestFocus();
    }

    // ---------------------------------------------------------------- a long screenshot

    /// <summary>Lock: fixes the area for a long screenshot (on a result: another long screenshot of the same area).</summary>
    private void Lock()
    {
        if (_stage is Stage.Result or Stage.ResultEdit)
        {
            AnotherLongScreenshot();
            return;
        }

        if (_chooser is null)
        {
            return;
        }

        _beforeEdit = null; // the marks stay
        if (!Settings.CanDrawOverlays(this))
        {
            AskForOverlay();
            return;
        }

        LockArea(overlay: true);
    }

    /// <summary>
    /// After Lock: the area can't move, and it is made as it will be taken: the bar must stay outside it while the page
    /// scrolls (it would be in every frame), so the area gets shorter if the bar has no room under or over it.
    /// </summary>
    private void LockArea(bool overlay)
    {
        if (_chooser is null || _screen is null)
        {
            return;
        }

        _overlay = overlay;
        _unlocked = _chooser.Area;
        _stage = Stage.Locked;
        _stamping = false;
        _startLine = null;
        var placed = PlaceBar(_unlocked, keepOutside: overlay, animate: true);
        _locked = placed.Area;
        _chooser.AnimateArea(_locked);
        ShowStage(animate: true);
        Log.Info(Tag, $"Area locked: {_locked.Width} × {_locked.Height} px at {_locked.X}, {_locked.Y}" + (overlay ? "." : " (no bar over the page)."));
    }

    /// <summary>Locked, tapped: the area can be moved again, as it was.</summary>
    private void Unlock()
    {
        if (_chooser is null || _stage != Stage.Locked)
        {
            return;
        }

        _stage = Stage.Preview;
        _stamping = false;
        _startLine = null;
        _chooser.StartLine = null;
        _chooser.AnimateArea(_unlocked);
        PlaceBar(_unlocked, keepOutside: false, animate: true);
        ShowStage(animate: true);
    }

    /// <summary>
    /// Start, as on Windows: the Start stamp is picked (tapped again, it is put down). A finger then puts its line on the
    /// area: the long screenshot begins there.
    /// </summary>
    private void PickStart()
    {
        if (_chooser is null || _stage != Stage.Locked)
        {
            return;
        }

        _stamping = !_stamping;
        _board?.Cancel();
        if (_board is not null)
        {
            _board.Tool = _stamping ? null : ToolFor(_tool);
        }

        _chooser.Stamping = _stamping ? StampKind.Start : null;
        _bar?.Show(BarFor(_stage), animate: false);
        if (_stamping)
        {
            Say("Tap the line where the long screenshot begins.", 4000);
        }
        else
        {
            HideHint();
        }
    }

    /// <summary>The Start stamp is on its line: it shows there for a moment, then the long screenshot begins.</summary>
    private void OnStampPlaced(StampKind kind, int line)
    {
        if (kind != StampKind.Start || _chooser is null || _stage != Stage.Locked || _working)
        {
            return;
        }

        _stamping = false;
        _startLine = line;
        _chooser.Stamping = null;
        _chooser.StartLine = line;
        HideHint();
        _bar?.Show(BarFor(_stage), animate: true); // Start ✓
        _working = true; // other taps wait
        Log.Info(Tag, $"Start stamp: line {line - _locked.Y} of the area.");
        _root?.PostDelayed(StartCapture, 420);
    }

    /// <summary>The Start stamp is placed: this screen goes, the page shows under the frame, and QShot takes frames while it scrolls.</summary>
    private void StartCapture()
    {
        if (_chooser is null || _bar is null || _stage != Stage.Locked || IsFinishing)
        {
            return;
        }

        _working = true;
        int? start = _startLine is int line ? Math.Clamp(line - _locked.Y, 0, Math.Max(0, _locked.Height - 1)) : null;
        Carried = _board is { Items.Count: > 0 } board ? new CarriedMarks(board.Snapshot(), _locked) : null;
        var spec = _overlay ? new OverlaySpec(_barAt.X, _barAt.Y, _slotWidth, _bar.MiddleIndex, _board?.ColorForTool ?? QShotUi.MarkRed) : null;
        CaptureService.StartLong(this, _locked, spec, start);
        Log.Info(Tag, $"Start: a long screenshot of {_locked.Width} × {_locked.Height} px" + (Carried is null ? "." : $", with {Carried.Marks.Count} mark(s)."));
        Close();
    }

    /// <summary>
    /// For a long screenshot QShot keeps its frame and its bar over the page while it scrolls: Android asks the person
    /// once to let QShot show over other apps. Without it, a long screenshot still works, stopped from the notification.
    /// </summary>
    private void AskForOverlay()
    {
        new AlertDialog.Builder(this, global::Android.Resource.Style.ThemeDeviceDefaultDialogAlert)!
            .SetTitle("Keep the bar on the screen while you scroll")!
            .SetMessage("For a long screenshot, QShot keeps the frame and its Start and Stop buttons over the page while you scroll. " +
                        "Android asks you to allow this once: turn on \"Allow display over other apps\" for QShot, then come back.\n\n" +
                        "Without it, you stop the long screenshot from QShot's notification.")!
            .SetPositiveButton("Allow", (_, _) =>
            {
                _waitingForOverlay = true;
                StartActivity(new Intent(Settings.ActionManageOverlayPermission, global::Android.Net.Uri.Parse("package:" + PackageName)));
            })!
            .SetNegativeButton("Not now", (_, _) => LockArea(overlay: false))!
            .Show();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (_waitingForOverlay && _chooser is not null)
        {
            _waitingForOverlay = false;
            GoFullScreen();
            if (Settings.CanDrawOverlays(this))
            {
                LockArea(overlay: true);
            }
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus && _chooser is not null && _long is null)
        {
            GoFullScreen(); // a dialog or Android's page brought the system bars back
        }
    }

    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        bool turned = (int)newConfig.Orientation != _orientation;
        _orientation = (int)newConfig.Orientation;
        if (turned && _chooser is not null)
        {
            Close(); // the frozen screen no longer matches the screen
        }
        else if (turned && _long is not null)
        {
            _root?.Post(RebuildResultBar);
        }
    }

    // ---------------------------------------------------------------- the result of a long screenshot

    private void ShowResult(LongResult result)
    {
        if (IsFinishing || IsDestroyed)
        {
            return;
        }

        ClearViews();
        _long = result;
        _screen = null;
        _kept = false;
        _board = NewBoard(result.Picture);
        if (Carried is { } carried)
        {
            foreach (var mark in MarkBoard.Place(carried, result.Placement))
            {
                _board.Add(mark); // where its content ended up
            }

            Carried = null;
        }

        Window!.SetBackgroundDrawable(new ColorDrawable(new Color(QShotUi.Canvas)));
        _root = new FrameLayout(this);
        _root.SetFitsSystemWindows(true);
        _root.SetBackgroundColor(new Color(QShotUi.Canvas));
        _slotWidth = ToolBarView.SlotWidthFor(this, Resources!.DisplayMetrics!.WidthPixels);
        var (_, barHeight) = ToolBarView.SizeFor(this, _slotWidth);
        _result = new ResultView(this, result.Picture, _board, barHeight + Dp(40));
        _root.AddView(_result, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        var size = QShotUi.Pill(this, $"{result.Picture.Width} × {result.Picture.Height}");
        _root.AddView(size, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.Start)
        {
            LeftMargin = Dp(16),
            TopMargin = Dp(12),
        });
        AddBarAndHint();
        SetContentView(_root);
        _stage = Stage.Result;
        if (CaptureService.PickedTool is { } picked)
        {
            _tool = picked; // tapped on the bar while QShot captured: ready to draw with it
            _beforeEdit = _board.Snapshot();
            _stage = Stage.ResultEdit;
        }

        _root.Post(() =>
        {
            PutResultBar();
            ShowStage(animate: false);
        });
        Log.Info(Tag, $"Result screen: {result.Picture.Width} × {result.Picture.Height} px" + (_board.Items.Count > 0 ? $", {_board.Items.Count} mark(s) carried over." : "."));
    }

    /// <summary>The result's bar, at the bottom in the middle.</summary>
    private void PutResultBar()
    {
        if (_root is null)
        {
            return;
        }

        var (width, height) = ToolBarView.SizeFor(this, _slotWidth);
        PutBar((_root.Width - width) / 2f, _root.Height - _root.PaddingBottom - height - Dp(14), animate: false);
    }

    /// <summary>The phone was turned on the result screen: a bar that fits across the new width.</summary>
    private void RebuildResultBar()
    {
        if (_root is null || _bar is null || _long is null)
        {
            return;
        }

        if (ReferenceEquals(_bar.State?.Middle, BarItems.Tools))
        {
            _toolsIndex = _bar.MiddleIndex;
        }

        HidePalette();
        _root.RemoveView(_bar);
        _root.RemoveView(_hint);
        _slotWidth = ToolBarView.SlotWidthFor(this, _root.Width);
        AddBarAndHint();
        _bar!.Show(BarFor(_stage), animate: false);
        PutResultBar();
    }

    /// <summary>Lock on the result: another long screenshot of the same area (asks first if this one isn't kept).</summary>
    private void AnotherLongScreenshot()
    {
        if (_kept)
        {
            Recapture();
            return;
        }

        new AlertDialog.Builder(this, global::Android.Resource.Style.ThemeDeviceDefaultDialogAlert)!
            .SetTitle("Take another long screenshot?")!
            .SetMessage("This one isn't saved, copied, shared or printed yet, and will be thrown away.")!
            .SetPositiveButton("Take another", (_, _) => Recapture())!
            .SetNegativeButton("Keep this one", (_, _) => { })!
            .Show();
    }

    /// <summary>This screen gets out of the way, the screen is taken again, and the capture screen locks the same area.</summary>
    private void Recapture()
    {
        _lockWith = _long?.Area;
        ClearViews();
        _long = null;
        SetContentView(new FrameLayout(this));
        Window!.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
        Begin(null);
    }

    /// <summary>Close on the result: it takes two taps while the long screenshot isn't kept, so it isn't lost by a slip.</summary>
    private void CloseResult()
    {
        if (!_kept)
        {
            long now = SystemClock.ElapsedRealtime();
            if (now > _closeArmedUntil)
            {
                _closeArmedUntil = now + 3000;
                Say("Tap Close again to throw this long screenshot away.", 3000);
                return;
            }

            Log.Info(Tag, "The long screenshot was closed without keeping it.");
        }

        Close();
    }

    // ---------------------------------------------------------------- the actions

    /// <summary>Copy, Save, Share and Print, with the marks drawn in.</summary>
    private async void Act(string action)
    {
        if (_working || _board is null)
        {
            return;
        }

        PixelBuffer picture;
        int x = 0, y = 0;
        if (_long is not null)
        {
            picture = _long.Picture;
        }
        else if (_screen is not null && _chooser is not null)
        {
            var area = _chooser.Area;
            picture = _screen.Crop(area);
            (x, y) = (area.X, area.Y);
        }
        else
        {
            return;
        }

        _working = true;
        SetBarEnabled(false);
        Bitmap? flat = null;
        string kind = _long is null ? "Screenshot" : "Long screenshot";
        try
        {
            flat = await _board.FlattenAsync(picture, x, y);
            var bitmap = flat;
            string size = $"{bitmap.Width} × {bitmap.Height} px";
            switch (action)
            {
                case "save":
                    var saved = await Task.Run(() => ShotFiles.SaveToPictures(this, bitmap, kind));
                    Log.Info(Tag, $"{kind} saved: {size}, {_board.Items.Count} mark(s).");
                    if (QShotPrefs.SavedNotice(this))
                    {
                        QShotNotifications.ShowSaved(this, saved, $"{size}, in Pictures/QShot.");
                    }

                    QShotUi.Toast(this, "Saved to Pictures/QShot.");
                    break;
                case "copy":
                    ShotFiles.Copy(this, await Task.Run(() => ShotFiles.CacheCopy(this, bitmap, kind)));
                    Log.Info(Tag, $"{kind} copied: {size}, {_board.Items.Count} mark(s).");
                    if (!OperatingSystem.IsAndroidVersionAtLeast(33))
                    {
                        QShotUi.Toast(this, "Copied."); // newer Androids show their own
                    }

                    break;
                case "share":
                    ShotFiles.Share(this, await Task.Run(() => ShotFiles.CacheCopy(this, bitmap, kind)));
                    Log.Info(Tag, $"{kind} shared: {size}, {_board.Items.Count} mark(s).");
                    break;
                case "print":
                    flat = null; // the print screen has it until it closes
                    _kept = true;
                    Log.Info(Tag, $"{kind} sent to the print screen: {size}.");
                    PicturePrinter.Print(this, bitmap, $"QShot {kind}", () =>
                    {
                        bitmap.Recycle();
                        _working = false;
                        SetBarEnabled(true); // back on this screen: it can still be saved or shared
                    });
                    return;
            }

            _kept = true;
            Close();
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
            QShotUi.Toast(this, "QShot couldn't do that: " + ex.Message);
            _working = false;
            SetBarEnabled(true);
        }
        finally
        {
            if (action != "print")
            {
                flat?.Recycle();
            }
        }
    }

    private void SetBarEnabled(bool enabled)
    {
        if (_bar is not null)
        {
            _bar.Animate()?.Alpha(enabled ? 1f : 0.55f)?.SetDuration(120)?.Start();
        }
    }

    /// <summary>Close, or Back: leaves drawing (dropping its marks), unlocks, or closes.</summary>
    private void OnBack()
    {
        if (_working)
        {
            return;
        }

        if (_palette is not null)
        {
            HidePalette();
            return;
        }

        if (_stamping)
        {
            PickStart(); // puts the stamp down, as Esc does on Windows
            return;
        }

        switch (_stage)
        {
            case Stage.Edit:
            case Stage.ResultEdit:
                LeaveEdit(keep: false);
                break;
            case Stage.Locked:
                Unlock();
                break;
            case Stage.Result:
                CloseResult();
                break;
            default:
                Close();
                break;
        }
    }

#pragma warning disable CS0672, CA1422 // before Android 13 Back arrives here
    public override void OnBackPressed() => OnBack();
#pragma warning restore CS0672, CA1422

    private void Close()
    {
        if (!IsFinishing)
        {
            Finish();
            OverridePendingTransition(0, 0); // no animation: the screen looks as it was
        }
    }

    // ---------------------------------------------------------------- the hint

    /// <summary>A short line over the bar for a few seconds.</summary>
    private void Say(string text, int milliseconds = 3400)
    {
        if (_hint is null || _hideHint is null)
        {
            return;
        }

        _hint.RemoveCallbacks(_hideHint);
        _hint.Text = text;
        _hint.Visibility = ViewStates.Visible;
        PlaceHint();
        _hint.Animate()?.Alpha(1f)?.SetDuration(180)?.Start();
        _hint.PostDelayed(_hideHint, milliseconds);
    }

    private void HideHint()
    {
        if (_hint is not { Visibility: ViewStates.Visible } hint)
        {
            return;
        }

        hint.Animate()?.Alpha(0f)?.SetDuration(260)?.WithEndAction(new Java.Lang.Runnable(() => hint.Visibility = ViewStates.Gone))?.Start();
    }

    /// <summary>The hint goes over the bar, or under it when the bar is at the top.</summary>
    private void PlaceHint()
    {
        if (_hint is not { Visibility: ViewStates.Visible } hint || _root is null)
        {
            return;
        }

        var (width, height) = ToolBarView.SizeFor(this, _slotWidth);
        var unbounded = View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
        hint.Measure(View.MeasureSpec.MakeMeasureSpec(_root.Width - Dp(40), MeasureSpecMode.AtMost), unbounded);
        float x = _barX + ((width - hint.MeasuredWidth) / 2f);
        float y = _barY - hint.MeasuredHeight - Dp(10);
        if (y < _bars[0] + Dp(8) - (_chooser?.OffsetY ?? 0))
        {
            y = _barY + height + Dp(10);
        }

        hint.TranslationX = Math.Max(Dp(16), Math.Min(x, _root.Width - hint.MeasuredWidth - Dp(16)));
        hint.TranslationY = y;
    }

    // ---------------------------------------------------------------- the window

    private void ClearViews()
    {
        HidePalette();
        _hint?.RemoveCallbacks(_hideHint);
        _result?.Recycle();
        _screenBitmap?.Recycle();
        _result = null;
        _screenBitmap = null;
        _chooser = null;
        _bar = null;
        _hint = null;
        _root = null;
        _board = null;
        _beforeEdit = null;
    }

    protected override void OnDestroy()
    {
        ClearViews();
        base.OnDestroy();
    }

    /// <summary>The status bar's and the navigation bar's heights, measured before they are hidden.</summary>
    private int[] SystemBars()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var insets = WindowManager!.CurrentWindowMetrics.WindowInsets.GetInsetsIgnoringVisibility(
                WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
            return [insets.Top, insets.Bottom];
        }

#pragma warning disable CA1422 // Android 10
        var root = Window?.DecorView.RootWindowInsets;
        return root is null ? [0, 0] : [root.SystemWindowInsetTop, root.SystemWindowInsetBottom];
#pragma warning restore CA1422
    }

    /// <summary>The whole screen, over the system bars and the camera, so the frozen screen lies exactly on the real one.</summary>
    private void GoFullScreen()
    {
        var window = Window!;
        var attributes = window.Attributes!;
        attributes.LayoutInDisplayCutoutMode = OperatingSystem.IsAndroidVersionAtLeast(30) ? LayoutInDisplayCutoutMode.Always : LayoutInDisplayCutoutMode.ShortEdges;
        window.Attributes = attributes;
        // Android paints the bars' backgrounds (black) over the window even while the bars are hidden: see-through here,
        // or the frozen screen's status bar and navigation bar (and the frame's lower dots) are covered.
        window.AddFlags(WindowManagerFlags.DrawsSystemBarBackgrounds | WindowManagerFlags.LayoutNoLimits);
        window.ClearFlags(WindowManagerFlags.TranslucentStatus | WindowManagerFlags.TranslucentNavigation);
#pragma warning disable CA1422 // the bars are see-through by themselves from Android 15
        window.SetStatusBarColor(Color.Transparent);
        window.SetNavigationBarColor(Color.Transparent);
#pragma warning restore CA1422
        window.StatusBarContrastEnforced = false;
        window.NavigationBarContrastEnforced = false;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            window.SetDecorFitsSystemWindows(false);
            var controller = window.InsetsController!;
            controller.Hide(WindowInsets.Type.SystemBars());
            controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
        }
        else
        {
#pragma warning disable CA1422 // Android 10
            window.DecorView.SystemUiFlags = SystemUiFlags.ImmersiveSticky | SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation |
                SystemUiFlags.LayoutStable | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation;
#pragma warning restore CA1422
        }
    }

    private static FrameLayout.LayoutParams TopLeft() =>
        new(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.Left);

    private int Dp(float dp) => QShotUi.Dp(this, dp);

    private sealed class BackCallback(Action back) : Java.Lang.Object, global::Android.Window.IOnBackInvokedCallback
    {
        public void OnBackInvoked() => back();
    }
}

/// <summary>
/// The long screenshot across the width, with its marks over it. While drawing, one finger draws and two scroll
/// (the margins scroll with one finger too).
/// </summary>
internal sealed class ResultView : ScrollView
{
    private readonly PictureView _picture;

    public ResultView(Context context, PixelBuffer picture, MarkBoard board, int bottomRoom) : base(context)
    {
        var page = new FrameLayout(context);
        int side = QShotUi.Dp(context, 16);
        page.SetPadding(side, QShotUi.Dp(context, 52), side, bottomRoom);
        var holder = new FrameLayout(context);
        _picture = new PictureView(context, picture);
        holder.AddView(_picture, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        var marks = new MarkLayer(context, board, picture.Width, () => Drawing);
        holder.AddView(marks, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        page.AddView(holder, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        AddView(page);
        board.Changed += marks.Invalidate;
    }

    /// <summary>A finger draws on the picture (Edit on the result).</summary>
    public bool Drawing { get; set; }

    public override bool OnInterceptTouchEvent(MotionEvent? e)
    {
        bool scroll = base.OnInterceptTouchEvent(e);
        return Drawing ? scroll && e is { PointerCount: >= 2 } : scroll;
    }

    public void Recycle() => _picture.Recycle();
}

/// <summary>The marks over the long screenshot, drawn at its scale; with a tool in use a finger draws.</summary>
internal sealed class MarkLayer(Context context, MarkBoard board, int pictureWidth, Func<bool> drawing) : View(context)
{
    private bool _down;

    protected override void OnDraw(Canvas canvas)
    {
        if (Width == 0)
        {
            return;
        }

        float scale = (float)Width / pictureWidth;
        canvas.Save();
        canvas.Scale(scale, scale);
        board.Draw(canvas);
        canvas.Restore();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || !drawing() || Width == 0)
        {
            return false;
        }

        float scale = (float)Width / pictureWidth, x = e.GetX() / scale, y = e.GetY() / scale;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _down = board.Down(x, y);
                return _down;
            case MotionEventActions.Move when _down:
                board.Move(x, y);
                return true;
            case MotionEventActions.Up when _down:
                _down = false;
                board.Up(x, y);
                return true;
            case MotionEventActions.PointerDown:
            case MotionEventActions.Cancel:
                if (_down)
                {
                    _down = false;
                    board.Cancel();
                }

                return true;
            default:
                return true;
        }
    }
}

/// <summary>A long picture across the width. It is drawn in strips: a phone can't draw a very tall picture in one piece.</summary>
internal sealed class PictureView : View
{
    private const int Strip = 2048;
    private readonly List<Bitmap> _strips = [];
    private readonly int _pictureWidth;
    private readonly int _pictureHeight;
    private readonly Paint _paint = new(PaintFlags.FilterBitmap | PaintFlags.AntiAlias);

    public PictureView(Context context, PixelBuffer picture) : base(context)
    {
        _pictureWidth = picture.Width;
        _pictureHeight = picture.Height;
        for (int y = 0; y < picture.Height; y += Strip)
        {
            _strips.Add(QShotUi.ToBitmap(picture, y, Math.Min(Strip, picture.Height - y)));
        }
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        int width = MeasureSpec.GetSize(widthMeasureSpec);
        SetMeasuredDimension(width, (int)Math.Round((double)width * _pictureHeight / _pictureWidth));
    }

    protected override void OnDraw(Canvas canvas)
    {
        float scale = (float)Width / _pictureWidth, y = 0;
        foreach (var strip in _strips)
        {
            canvas.DrawBitmap(strip, null, new RectF(0, y * scale, Width, (y + strip.Height) * scale), _paint);
            y += strip.Height;
        }
    }

    public void Recycle()
    {
        foreach (var strip in _strips)
        {
            strip.Recycle();
        }
    }
}
