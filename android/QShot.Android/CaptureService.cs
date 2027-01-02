using System.Diagnostics;
using System.Runtime.InteropServices;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware.Display;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Util;
using Android.Views;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace QShot.Android;

/// <summary>A finished long screenshot, with where its first frame (the area when Start was tapped) ended up in it.</summary>
internal sealed record LongResult(PixelBuffer Picture, FramePlacement Placement, PixelRect Area);

/// <summary>
/// QShot's capture session. Android asks once ("Start recording or casting…"), then the session stays open in the
/// background, so every later capture starts straight away with no question, until Turn off, a restart, or Android
/// ends it. Between captures the copy of the screen is paused (no frames are made), so an open session costs next to
/// nothing. For the capture screen it takes one frame (the screen as it is). For a long screenshot (from the Start
/// stamp) it keeps taking frames of the locked area while the page is scrolled, and stitches them with QShot's own
/// engine (the Windows app's) until the Stop stamp is placed; frames that don't line up (the shade pulled down, say)
/// are skipped. As on Windows, the result is exactly what lies between the Start and Stop lines.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaProjection)]
public sealed class CaptureService : Service
{
    public const string ActionScreen = "com.qrarg.qshot.SCREEN";
    public const string ActionLong = "com.qrarg.qshot.LONG";
    public const string ActionFinish = "com.qrarg.qshot.FINISH";
    public const string ActionDiscard = "com.qrarg.qshot.DISCARD";
    public const string ActionOff = "com.qrarg.qshot.OFF";
    private const string Tag = "QShot";
    private const string CodeExtra = "code";
    private const string DataExtra = "data";
    private const string AreaExtra = "area";
    private const string OverlayExtra = "overlay";
    private const string StartExtra = "start";
    private const int SettleMilliseconds = 450;   // the shade, Android's question or the capture screen finish closing
    private const int FrameMilliseconds = 120;    // how often a long screenshot takes a frame
    private const int MaxLines = 30_000;
    private const int MinMarkedLength = 8;        // pixels between the Start and Stop lines, as on Windows
    private const int HeldAfterMilliseconds = 250; // frames wait this long after the stamp layer goes (its line may still be in them)

    private static TaskCompletionSource<PixelBuffer?>? s_screen; // the capture screen, waiting for the screen as it is
    private static TaskCompletionSource<LongResult?>? s_long;    // the long screenshot, until the result screen has it

    private MediaProjection? _projection;
    private VirtualDisplay? _display;
    private ImageReader? _reader;
    private ScrollOverlay? _overlay;
    private CancellationTokenSource? _scrolling; // while a long screenshot is being taken
    private bool _discard;
    private bool _busy;
    private bool _ended;
    private int _width;
    private int _height;
    private OverlaySpec? _spec;
    private StitchSession? _session;
    private CaptureMarks _marks;                  // the Start and Stop lines, from the first frame's top
    private StampKind? _wanted;                   // the stamp tapped on the bar: its layer goes up once the page is still
    private long _wantedAt;
    private StitchUpdateKind _lastUpdate;
    private long _lastUpdateAt;
    private long _stillAt;                        // when no new frame came for a while (nothing on the screen changed)
    private long _framesFrom;                     // no frames are taken before this (System.Environment.TickCount64)

    /// <summary>Whether a session is open: Android allowed the capture, and QShot can capture without asking.</summary>
    internal static bool IsLive { get; private set; }

    /// <summary>Whether a long screenshot is being taken (the page is being scrolled).</summary>
    internal static bool IsScrolling { get; private set; }

    /// <summary>A tool tapped on the bar while QShot captured: the result opens with it, ready to draw.</summary>
    internal static string? PickedTool { get; private set; }

    /// <summary>Opens the session with the permission Android just gave; the task gets the screen as it is.</summary>
    internal static Task<PixelBuffer?> OpenAsync(Context context, int resultCode, Intent data)
    {
        var screen = WaitForScreen();
        context.StartForegroundService(new Intent(context, typeof(CaptureService)).PutExtra(CodeExtra, resultCode).PutExtra(DataExtra, data));
        return screen;
    }

    /// <summary>The screen as it is, in the open session: no question.</summary>
    internal static Task<PixelBuffer?> ScreenAsync(Context context)
    {
        var screen = WaitForScreen();
        context.StartService(new Intent(context, typeof(CaptureService)).SetAction(ActionScreen));
        return screen;
    }

    /// <summary>
    /// Starts a long screenshot of the area (in screen pixels): the Start stamp was put on <paramref name="startLine"/>
    /// (counted from the area's top). With <paramref name="overlay"/> the frame and the bar stay over the page where the
    /// capture screen had them; without, Stop is in the notification.
    /// </summary>
    internal static void StartLong(Context context, PixelRect area, OverlaySpec? overlay, int? startLine)
    {
        s_long?.TrySetResult(null);
        s_long = new TaskCompletionSource<LongResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        PickedTool = null;
        var start = new Intent(context, typeof(CaptureService)).SetAction(ActionLong)
            .PutExtra(AreaExtra, new[] { area.X, area.Y, area.Width, area.Height })
            .PutExtra(StartExtra, startLine ?? -1);
        if (overlay is not null)
        {
            start.PutExtra(OverlayExtra, new[] { overlay.BarX, overlay.BarY, overlay.SlotWidth, overlay.MiddleIndex, overlay.Swatch });
        }

        context.StartService(start);
    }

    /// <summary>Finishes the long screenshot (if it is still being taken) and gets it, stitched; null if there is none.</summary>
    internal static async Task<LongResult?> FinishLongAsync(Context context)
    {
        var result = s_long;
        if (result is null)
        {
            return null;
        }

        if (IsScrolling)
        {
            context.StartService(new Intent(context, typeof(CaptureService)).SetAction(ActionFinish));
        }

        var picture = await result.Task;
        if (ReferenceEquals(s_long, result))
        {
            s_long = null; // shown once
        }

        return picture;
    }

    private static Task<PixelBuffer?> WaitForScreen()
    {
        s_screen?.TrySetResult(null); // an earlier request still waiting gets nothing
        s_screen = new TaskCompletionSource<PixelBuffer?>(TaskCreationOptions.RunContinuationsAsynchronously);
        return s_screen.Task;
    }

    private static void GiveScreen(PixelBuffer? screen)
    {
        var waiting = s_screen;
        s_screen = null;
        waiting?.TrySetResult(screen);
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        switch (intent?.Action)
        {
            case ActionOff:
                _ended = true;
                _scrolling?.Cancel();
                if (!_busy)
                {
                    EndSession(null);
                }

                return StartCommandResult.NotSticky;
            case ActionScreen:
                if (_projection is null)
                {
                    Log.Warn(Tag, "The screen was asked for, but the session had ended.");
                    GiveScreen(null);
                    StopIfIdle();
                }
                else
                {
                    _ = TakeScreenAsync();
                }

                return StartCommandResult.NotSticky;
            case ActionLong:
                var area = intent.GetIntArrayExtra(AreaExtra);
                var bar = intent.GetIntArrayExtra(OverlayExtra);
                if (_projection is null || area is not { Length: 4 })
                {
                    s_long?.TrySetResult(null);
                    Problem("The screen capture had ended. Tap QShot to allow it again.");
                    StopIfIdle();
                }
                else
                {
                    var spec = bar is { Length: 5 } ? new OverlaySpec(bar[0], bar[1], bar[2], bar[3], bar[4]) : null;
                    int startLine = intent.GetIntExtra(StartExtra, -1);
                    _ = LongAsync(new PixelRect(area[0], area[1], area[2], area[3]), spec, startLine >= 0 ? startLine : null);
                }

                return StartCommandResult.NotSticky;
            case ActionFinish:
                _scrolling?.Cancel();
                return StartCommandResult.NotSticky;
            case ActionDiscard:
                _discard = true;
                _scrolling?.Cancel();
                return StartCommandResult.NotSticky;
        }

        if (intent is null)
        {
            return StartCommandResult.NotSticky;
        }

        if (_projection is not null)
        {
            _ = TakeScreenAsync(); // already open: just take it
            return StartCommandResult.NotSticky;
        }

        // Android wants the foreground notification up before the capture permission is used.
        StartForeground(QShotNotifications.ReadyId, QShotNotifications.Ready(this, live: true), ForegroundService.TypeMediaProjection);
        var data = (Intent)intent.GetParcelableExtra(DataExtra)!;
        var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
        var projection = manager.GetMediaProjection(intent.GetIntExtra(CodeExtra, 0), data);
        _projection = projection;
        if (projection is null)
        {
            GiveScreen(null);
            EndSession("Android didn't allow the screen capture.");
            return StartCommandResult.NotSticky;
        }

        _ended = false;
        projection.RegisterCallback(new ProjectionStopped(() => OnProjectionStopped(projection)), new Handler(Looper.MainLooper!));
        OpenDisplay();
        IsLive = true;
        Log.Info(Tag, "Session open: QShot captures without asking until Turn off.");
        _ = TakeScreenAsync();
        return StartCommandResult.NotSticky;
    }

    /// <summary>Android ended the session (from its own stop control, say): the next capture asks again.</summary>
    private void OnProjectionStopped(MediaProjection stopped)
    {
        if (!IsLive || !ReferenceEquals(stopped, _projection))
        {
            return; // QShot closed it itself (Turn off), or it belonged to an earlier session
        }

        Log.Info(Tag, "Android ended the capture session.");
        _ended = true;
        _projection = null; // already stopped
        _scrolling?.Cancel();
        if (!_busy)
        {
            EndSession(null);
        }
    }

    /// <summary>A copy of the screen that QShot reads frames from; it is paused (no surface) between captures.</summary>
    private void OpenDisplay()
    {
        (_width, _height) = ScreenSize();
        _reader = ImageReader.NewInstance(_width, _height, (ImageFormatType)(int)Format.Rgba8888, 3);
        _display = _projection!.CreateVirtualDisplay("QShot", _width, _height, (int)Resources!.DisplayMetrics!.DensityDpi,
            (DisplayFlags)16 /* VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR */, null, null, null);
    }

    private (int Width, int Height) ScreenSize()
    {
        var windows = GetSystemService(WindowService)!.JavaCast<IWindowManager>()!;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var bounds = windows.CurrentWindowMetrics.Bounds;
            return (bounds.Width(), bounds.Height());
        }

        var real = new DisplayMetrics();
#pragma warning disable CA1422 // the only way on Android 10
        windows.DefaultDisplay!.GetRealMetrics(real);
#pragma warning restore CA1422
        return (real.WidthPixels, real.HeightPixels);
    }

    /// <summary>The phone was turned since the last capture: the copy of the screen turns with it.</summary>
    private void FitDisplayToScreen()
    {
        var (width, height) = ScreenSize();
        if (_display is null || (width == _width && height == _height))
        {
            return;
        }

        var old = _reader;
        _width = width;
        _height = height;
        _reader = ImageReader.NewInstance(width, height, (ImageFormatType)(int)Format.Rgba8888, 3);
        _display.Resize(width, height, (int)Resources!.DisplayMetrics!.DensityDpi);
        old?.Close();
        Log.Info(Tag, $"The screen is now {width} × {height} px.");
    }

    /// <summary>Frames flow again; any left from before are thrown away, so the next one is the screen as it is now.</summary>
    private void Resume()
    {
        FitDisplayToScreen();
        Drain();
        _display!.Surface = _reader!.Surface;
    }

    /// <summary>No more frames until the next capture.</summary>
    private void Pause()
    {
        if (_display is not null)
        {
            _display.Surface = null;
        }

        Drain();
    }

    private void Drain()
    {
        var reader = _reader;
        for (int i = 0; reader is not null && i < 8; i++)
        {
            Image? image;
            try
            {
                image = reader.AcquireNextImage();
            }
            catch (Java.Lang.IllegalStateException)
            {
                return;
            }

            if (image is null)
            {
                return;
            }

            image.Close();
            image.Dispose();
        }
    }

    /// <summary>The screen as it is, for the capture screen.</summary>
    private async Task TakeScreenAsync()
    {
        if (_busy || _display is null || _reader is null)
        {
            GiveScreen(null);
            return;
        }

        _busy = true;
        PixelBuffer? screen = null;
        try
        {
            Resume();
            await Task.Delay(SettleMilliseconds);
            screen = await NextFrameAsync(null, CancellationToken.None);
            if (screen is null)
            {
                Log.Warn(Tag, "No picture came from the screen.");
            }
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
        }
        finally
        {
            Pause();
            _busy = false;
            GiveScreen(screen);
            AfterCapture();
        }
    }

    /// <summary>
    /// A long screenshot of the area: the page is scrolled by hand (nothing scrolls by itself), and each frame of the
    /// area that lines up with the last is stitched on, until the Stop stamp (or Stop in the notification, or Discard,
    /// which throws it away). The result is what lies between the Start and Stop lines.
    /// </summary>
    private async Task LongAsync(PixelRect chosen, OverlaySpec? spec, int? startLine)
    {
        var result = s_long;
        if (_busy || _display is null || _reader is null)
        {
            result?.TrySetResult(null);
            return;
        }

        _busy = true;
        IsScrolling = true;
        _discard = false;
        _spec = spec;
        _marks = new CaptureMarks(startLine, null);
        _wanted = null;
        _framesFrom = 0;
        var scrolling = _scrolling = new CancellationTokenSource();
        var stop = scrolling.Token;
        LongResult? picture = null;
        bool endedByItself = false;
        var notifications = (NotificationManager)GetSystemService(NotificationService)!;
        try
        {
            FitDisplayToScreen();
            var area = chosen.Intersect(new PixelRect(0, 0, _width, _height));
            if (area.IsEmpty)
            {
                return;
            }

            if (spec is not null && Settings.CanDrawOverlays(this))
            {
                _overlay = new ScrollOverlay(this, area, _width, _height, spec, OnOverlayTap);
                _overlay.StampPlaced += OnStampPlaced;
                ShowCaptureBar(); // Start ✓ once its line is placed
                if (QShotPrefs.TakeHint(this, "capturing-stamps"))
                {
                    _overlay.Bar.Note("Scroll the page, then tap Stop and the line where it ends.", 4200);
                }
            }

            notifications.Notify(QShotNotifications.ReadyId, QShotNotifications.Capturing(this, "Scroll the page, then tap Stop."));
            Resume();
            await Task.Delay(SettleMilliseconds, CancellationToken.None);
            var first = await NextFrameAsync(area, stop);
            if (first is null)
            {
                if (!stop.IsCancellationRequested)
                {
                    Problem("No picture came from the screen.");
                }

                return;
            }

            var session = _session = new StitchSession(first, StitchAxis.Vertical, StitchSessionOptions.Default with { MaxOutputLines = MaxLines });
            _lastUpdate = StitchUpdateKind.NoMovement;
            _lastUpdateAt = System.Environment.TickCount64;
            var stitching = new Stopwatch();
            int frames = 0, added = 0, sides = QShotUi.Dp(this, 12);
            Log.Info(Tag, $"Long screenshot started: the area is {area.Width} × {area.Height} px at {area.X}, {area.Y}" +
                          (startLine is int line ? $", from line {line}." : "."));
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(FrameMilliseconds, CancellationToken.None);
                CatchWhenStill();
                if (FramesHeld)
                {
                    continue; // the stamp layer is up: its line would be in the frame
                }

                var frame = await NextFrameAsync(area, stop);
                if (frame is null)
                {
                    // Android sends a frame only when something on the screen changes: none for a while, the page is still.
                    _stillAt = System.Environment.TickCount64;
                    continue;
                }

                if (FramesHeld)
                {
                    continue;
                }

                stitching.Start();
                var update = await Task.Run(() => session.AddFrame(frame), CancellationToken.None);
                var kind = update.Kind;
                if (kind == StitchUpdateKind.Failed && await Task.Run(() => SameButSides(session.CurrentFrameCanonical, frame, sides), CancellationToken.None))
                {
                    kind = StitchUpdateKind.NoMovement; // only the scroll bar faded away: the page is where it was
                }

                stitching.Stop();
                frames++;
                _lastUpdate = kind;
                _lastUpdateAt = System.Environment.TickCount64;
                if (_wanted is not null || kind == StitchUpdateKind.Failed)
                {
                    Log.Info(Tag, $"Frame: {kind}, {update.Displacement} px" + (kind == update.Kind && update.Message is not null ? $" ({update.Message})." : "."));
                }
                if (update.Kind is StitchUpdateKind.Appended or StitchUpdateKind.Prepended)
                {
                    added++;
                    notifications.Notify(QShotNotifications.ReadyId,
                        QShotNotifications.Capturing(this, $"{session.OutputHeight} px so far. Scroll, then tap Stop."));
                }

                if (update.Kind == StitchUpdateKind.LimitReached)
                {
                    endedByItself = true;
                    break;
                }
            }

            Pause();
            if (_discard)
            {
                Log.Info(Tag, "The long screenshot was thrown away.");
                return;
            }

            if (endedByItself)
            {
                OnDone(); // as long as a screenshot can be: show it, while the bar is still up
            }

            var marks = _marks;
            var (composed, placement) = await Task.Run(() => session.ComposeBetween(marks), CancellationToken.None);
            picture = new LongResult(composed, placement, area);
            double perFrame = frames == 0 ? 0 : stitching.Elapsed.TotalMilliseconds / frames;
            Log.Info(Tag, $"Long screenshot: {composed.Width} × {composed.Height} px from {frames} frames ({added} added), " +
                          $"between the stamps (start {marks.Start?.ToString() ?? "-"}, stop {marks.Stop?.ToString() ?? "-"}). " +
                          $"Stitching took {perFrame:0} ms a frame.");
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
            QShotNotifications.ShowProblem(this, ex.Message);
        }
        finally
        {
            _overlay?.Dispose();
            _overlay = null;
            Pause();
            _scrolling = null;
            scrolling.Dispose();
            _session = null;
            _spec = null;
            _wanted = null;
            IsScrolling = false;
            _busy = false;
            result?.TrySetResult(picture);
            AfterCapture();
        }
    }

    /// <summary>
    /// Whether a frame shows what the last frame that lined up showed, apart from a strip at each side. A page's scroll
    /// bar fades away after it stops: that frame lines up with nothing (only the strip changed), though the page is
    /// where it was, and a stamp can go on it.
    /// </summary>
    private static bool SameButSides(PixelBuffer reference, PixelBuffer frame, int sides)
    {
        if (reference.Width != frame.Width || reference.Height != frame.Height || frame.Width <= 4 * sides)
        {
            return false;
        }

        int width = frame.Width - (2 * sides);
        for (int y = 0; y < frame.Height; y++)
        {
            if (!reference.GetRow(y).Slice(sides, width).SequenceEqual(frame.GetRow(y).Slice(sides, width)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The stamp layer is up, or has only just gone (the last frames may still show its line).</summary>
    private bool FramesHeld => _overlay?.Catching == true || System.Environment.TickCount64 < _framesFrom;

    /// <summary>
    /// A stamp tapped on the bar: its layer goes over the area once the page is still, so the line goes on the content
    /// that is on the screen (QShot knows where that is in the picture). If QShot can't tell where the page is (it
    /// didn't line up), the stamp is put down.
    /// </summary>
    private void CatchWhenStill()
    {
        if (_wanted is not { } kind || _overlay is not { } overlay || overlay.Catching || _session is not { } session)
        {
            return;
        }

        long now = System.Environment.TickCount64;
        bool known = _lastUpdate is StitchUpdateKind.NoMovement or StitchUpdateKind.Appended or StitchUpdateKind.Prepended
            or StitchUpdateKind.NoNewContent;
        bool still = (_lastUpdateAt > _wantedAt && _lastUpdate == StitchUpdateKind.NoMovement) || (_stillAt > _wantedAt && known);
        if (still || (known && now - _wantedAt > 900))
        {
            overlay.Catch(kind, _marks.Start is int start ? start - session.CurrentOffset : null);
            overlay.Bar.Note(kind == StampKind.Start ? "Tap the line where it begins." : "Tap the line where it ends.", 4000);
            Log.Info(Tag, $"Stamp {kind}: tap a line (the view is {session.CurrentOffset} px down the page).");
            return;
        }

        if (now - _wantedAt > 3000)
        {
            _wanted = null;
            ShowCaptureBar();
            overlay.Bar.Note("QShot lost the page: scroll back a little, then try again.");
            Log.Info(Tag, $"Stamp {kind} put down: the page didn't line up ({_lastUpdate}).");
        }
    }

    /// <summary>
    /// A stamp was put on a line of the area: the line is where that content is in the picture (the view is this far
    /// from the first frame). Start moves the beginning there; Stop ends the screenshot on it.
    /// </summary>
    private void OnStampPlaced(StampKind kind, int line)
    {
        if (_session is not { } session || _overlay is not { } overlay || !IsScrolling)
        {
            return;
        }

        int mark = line + session.CurrentOffset; // no frame is being stitched while the layer is up
        int? other = kind == StampKind.Start ? _marks.Stop : _marks.Start;
        if (other is int at && Math.Abs(at - mark) < MinMarkedLength)
        {
            overlay.Bar.Note("Start and Stop are on the same line: place them further apart.");
            return; // the layer stays: another line can be tapped
        }

        _marks = kind == StampKind.Start ? _marks with { Start = mark } : _marks with { Stop = mark };
        _wanted = null;
        overlay.StopCatching();
        _framesFrom = System.Environment.TickCount64 + HeldAfterMilliseconds;
        Log.Info(Tag, $"Capture marks: start {_marks.Start?.ToString() ?? "-"}, stop {_marks.Stop?.ToString() ?? "-"}.");
        if (kind == StampKind.Stop)
        {
            OnDone(); // as on Windows, placing Stop finishes
            return;
        }

        ShowCaptureBar();
        overlay.Bar.Note("The screenshot now begins on that line.");
    }

    /// <summary>A stamp tapped: picked (its layer goes up once the page is still), or put down if it was in hand.</summary>
    private void PickStamp(StampKind kind)
    {
        bool again = _wanted == kind;
        if (_overlay?.Catching == true)
        {
            _overlay.StopCatching();
            _framesFrom = System.Environment.TickCount64 + HeldAfterMilliseconds;
        }

        _wanted = again ? null : kind;
        _wantedAt = System.Environment.TickCount64;
        ShowCaptureBar();
        Log.Info(Tag, $"Stamp {kind}: " + (again ? "put down." : $"picked (last frame: {_lastUpdate})."));
        if (again)
        {
            _overlay?.Bar.Note(kind == StampKind.Start ? "Start put down: it stays where it was." : "Stop put down: keep scrolling.");
        }
    }

    private void ShowCaptureBar()
    {
        if (_overlay?.Bar is not { } bar || _spec is not { } spec)
        {
            return;
        }

        string? stamp = _wanted is { } kind ? StampPainter.Id(kind) : null;
        bar.Show(ScrollOverlay.Capturing(spec with { MiddleIndex = bar.MiddleIndex }, PickedTool, stamp, _marks.Start is not null), animate: false);
    }

    /// <summary>
    /// The bar over the page. Stop, then a line on the page, finishes there; Start, then a line, moves the beginning.
    /// The tools can't draw on the page while it is captured (anything drawn over it would end up in the picture): a
    /// tool tapped now is picked for the result, which opens with it, ready to draw.
    /// </summary>
    private void OnOverlayTap(BarItem item)
    {
        var bar = _overlay?.Bar;
        switch (item.Id)
        {
            case "start":
                PickStamp(StampKind.Start);
                return;
            case "stop":
                PickStamp(StampKind.Stop);
                return;
            case "locked":
                bar?.Note("The area stays locked. Tap Stop, then the line where it ends.");
                return;
            case "undo":
                bar?.Note(CaptureActivity.UndoCarried() ? "Your last mark was taken off." : "Nothing to undo yet.");
                return;
            case "color":
                bar?.Note("You can choose a color when the screenshot is done.");
                return;
        }

        if (BarItems.IsTool(item.Id))
        {
            PickedTool = PickedTool == item.Id ? null : item.Id;
            ShowCaptureBar();
            bar?.Note(PickedTool is null ? $"{item.Label} put away." : $"{item.Label} is ready: draw with it when the screenshot is done.");
        }
    }

    /// <summary>Stop on the capture bar: no more frames, then the result screen shows it once it is stitched.</summary>
    private void OnDone()
    {
        if (!IsScrolling)
        {
            return;
        }

        _scrolling?.Cancel(); // nothing that comes after this gets into the picture
        if (_overlay is not null)
        {
            StartActivity(CaptureActivity.Done(this)); // allowed from here: QShot's bar is on the screen
        }
        else
        {
            QShotNotifications.ShowLongReady(this); // with no bar on the screen Android won't let QShot open it by itself
        }
    }

    private void AfterCapture()
    {
        if (_ended)
        {
            EndSession(null);
        }
        else
        {
            QShotNotifications.ShowLive(this);
        }
    }

    private void StopIfIdle()
    {
        if (_projection is null && !_busy)
        {
            StopSelf();
        }
    }

    /// <summary>The newest frame of the screen (or of an area of it), as QShot's pixels (0xAARRGGBB, like on Windows).</summary>
    private async Task<PixelBuffer?> NextFrameAsync(PixelRect? area, CancellationToken stop)
    {
        for (int tries = 0; tries < 40 && !stop.IsCancellationRequested; tries++)
        {
            var frame = await Task.Run(() => TryTakeFrame(area), CancellationToken.None); // copied off the main thread
            if (frame is not null)
            {
                return frame;
            }

            await Task.Delay(25, CancellationToken.None);
        }

        return null;
    }

    /// <summary>
    /// Copies the newest frame, then hands it back to Android straight away: it lends only a few at a time, and
    /// disposing the C# object alone does not give it back (Close does).
    /// </summary>
    private PixelBuffer? TryTakeFrame(PixelRect? area)
    {
        var image = _reader?.AcquireLatestImage();
        if (image is null)
        {
            return null;
        }

        try
        {
            if (image.Width != _width || image.Height != _height)
            {
                return null; // from before the phone was turned
            }

            return ToPixels(image, area ?? new PixelRect(0, 0, _width, _height));
        }
        finally
        {
            image.Close();
            image.Dispose();
        }
    }

    /// <summary>Only the area's pixels are copied out (the rest of the screen isn't needed).</summary>
    private static PixelBuffer ToPixels(Image image, PixelRect area)
    {
        var plane = image.GetPlanes()![0];
        int rowStride = plane.RowStride, pixelStride = plane.PixelStride;
        var buffer = plane.Buffer!;
        int first = area.Y * rowStride;
        int count = Math.Min(((area.Height - 1) * rowStride) + (area.Right * pixelStride), buffer.Capacity() - first);
        var bytes = new byte[count];
        Marshal.Copy(buffer.GetDirectBufferAddress() + first, bytes, 0, count);
        var pixels = new int[area.Width * area.Height];
        for (int y = 0; y < area.Height; y++)
        {
            int row = (y * rowStride) + (area.X * pixelStride), to = y * area.Width;
            for (int x = 0; x < area.Width; x++)
            {
                int i = row + (x * pixelStride); // RGBA in memory
                pixels[to + x] = unchecked((int)0xFF000000) | (bytes[i] << 16) | (bytes[i + 1] << 8) | bytes[i + 2];
            }
        }

        return PixelBuffer.Wrap(area.Width, area.Height, pixels);
    }

    private void Problem(string text)
    {
        Log.Warn(Tag, text);
        QShotNotifications.ShowProblem(this, text);
    }

    /// <summary>Closes the session: the next capture asks Android again.</summary>
    private void EndSession(string? problem)
    {
        IsLive = false;
        IsScrolling = false;
        _overlay?.Dispose();
        _overlay = null;
        _display?.Release();
        _reader?.Close();
        _projection?.Stop();
        _display = null;
        _reader = null;
        _projection = null;
        GiveScreen(null);
        StopForeground(StopForegroundFlags.Remove);
        if (problem is not null)
        {
            Problem(problem);
        }

        Log.Info(Tag, "Session closed.");
        QShotNotifications.ShowReady(this); // the shade button stays, and asks again next time
        StopSelf();
    }

    public override void OnDestroy()
    {
        IsLive = false;
        IsScrolling = false;
        _overlay?.Dispose();
        _overlay = null;
        base.OnDestroy();
    }

    private sealed class ProjectionStopped(Action stopped) : MediaProjection.Callback
    {
        public override void OnStop() => stopped();
    }
}
