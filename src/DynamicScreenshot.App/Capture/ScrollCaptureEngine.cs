using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

internal enum EngineStatus
{
    Starting,
    Watching,
    Scrolling,
    Paused,
    EndReached,
    NeedsAttention,
    Failed,
}

/// <summary>The stitched screenshot, and where the area as it was when scrolling started ended up in it.</summary>
internal sealed record StitchedCapture(PixelBuffer Image, FramePlacement Placement);

/// <summary>Progress report from the engine (raised on the engine thread; the preview bitmap is frozen).</summary>
internal sealed record EngineSnapshot(
    EngineStatus Status,
    string Message,
    int Width,
    int Height,
    int Frames,
    BitmapSource? Preview,
    bool GrowingAtStart,
    bool IsAuto,
    bool IsPaused,
    PixelBuffer ViewFrame,
    int ViewOffset,
    bool CrossMotion,
    PreviewPlacement PreviewAt);

/// <summary>Where the preview sits in the long screenshot, and how a mark maps onto it.</summary>
/// <param name="Start">The output line (column, sideways) the preview starts at.</param>
/// <param name="Scale">Preview pixels per output pixel.</param>
/// <param name="BodyShift">How far the first frame's content moved in the output.</param>
/// <param name="CrossShift">The shift across the scroll axis (a trimmed scrollbar).</param>
internal sealed record PreviewPlacement(int Start, double Scale, int BodyShift, int CrossShift);

/// <summary>
/// Runs a scrolling capture on a dedicated thread: scrolls the target (automatic, drag-driven or one step),
/// waits for the content to settle, grabs the region and stitches it. It also watches for scrolling the user
/// does with their own mouse wheel. Failures pause instead of corrupting the image, and partial work is kept.
/// </summary>
internal sealed class ScrollCaptureEngine : IDisposable
{
    private const int StartupDelayMs = 120;
    private const int SettleDelayMs = 70;
    private const int StablePollMs = 45;
    private const int StableTimeoutMs = 1500;
    private const int ConfirmStillMs = 280;
    private const int PassivePollMs = 110;
    private const int PreviewIntervalMs = 180;
    private const int PreviewCrossPixels = 320;
    private const int MaxStalls = 2;
    private const int MaxFailures = 3;
    private const double SmallChangeFraction = 0.08;
    private const string IdleMessage = "Scroll with the mouse wheel or the arrow keys. Enter when done.";

    private readonly PixelRect _area;
    private readonly StitchAxis _axis;
    private readonly IntPtr _target;
    private readonly IntPtr _root;
    private readonly PixelBuffer? _firstView;
    private readonly Thread _thread;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly TaskCompletionSource<StitchedCapture?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Queue<ScrollDirection> _steps = new();

    // Commands from the UI thread (guarded by _gate).
    private ScrollDirection? _auto;
    private ScrollDirection _driveDirection;
    private double _driveSpeed;
    private bool _paused;
    private CaptureMarks _marks; // set before _stopRequested, read after it
    private volatile bool _stopRequested;
    private volatile bool _cancelRequested;
    private volatile bool _hasScrolled;
    private volatile bool _crossMotion;
    private volatile bool _keptFirstView = true;
    private int _previewStart;
    private double _previewScale = 1;

    // Loop state (engine thread only).
    private StitchSession? _session;
    private PixelBuffer? _lastFrame;
    private ScrollPacer _pacer = new();
    private ScrollMethod _method = ScrollMethod.PostToTarget;
    private bool _methodConfirmed;
    private int _stalls;
    private int _failures;
    private long _lastPreviewAt;
    private bool _growingAtStart;
    private EngineStatus _status = EngineStatus.Starting;
    private string _message = "Starting…";
    private string _lastPublishedKey = string.Empty;

    /// <param name="firstView">
    /// The area as it looked before the page moved this way, to begin the screenshot with (null: as it looks now).
    /// </param>
    public ScrollCaptureEngine(PixelRect area, StitchAxis axis, IntPtr target, IntPtr root, PixelBuffer? firstView = null)
    {
        if (area.Width < 16 || area.Height < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "The capture area is too small for scrolling capture.");
        }

        _area = area;
        _axis = axis;
        _firstView = firstView;
        _target = target;
        _root = root == IntPtr.Zero ? target : root;
        _thread = new Thread(Run) { IsBackground = true, Name = "Scrolling capture" };
    }

    public event Action<EngineSnapshot>? Updated;

    private enum ScrollMethod
    {
        PostToTarget,
        PostToRoot,
        ShiftWheel,
        SendInput,
    }

    /// <summary>True once the screenshot has grown beyond the first frame.</summary>
    public bool HasScrolled => _hasScrolled;

    /// <summary>False when the page had moved too far from the first view given, so the capture began with a new one.</summary>
    public bool KeptFirstView => _keptFirstView;

    public void Start() => _thread.Start();

    public void SetAuto(ScrollDirection? direction)
    {
        lock (_gate)
        {
            _auto = direction is { } d && d.Axis() == _axis ? d : null;
            if (_auto is not null)
            {
                _paused = false;
            }
        }

        _wake.Set();
    }

    /// <summary>Continuous scrolling while an extension handle is dragged; speed 0 stops.</summary>
    public void SetDrive(ScrollDirection direction, double speed)
    {
        if (direction.Axis() != _axis)
        {
            return;
        }

        lock (_gate)
        {
            _driveDirection = direction;
            _driveSpeed = Math.Clamp(speed, 0, 1);
        }

        _wake.Set();
    }

    public void RequestStep(ScrollDirection direction)
    {
        if (direction.Axis() != _axis)
        {
            return;
        }

        lock (_gate)
        {
            _steps.Enqueue(direction);
            _paused = false;
        }

        _wake.Set();
    }

    public void SetPaused(bool paused)
    {
        lock (_gate)
        {
            _paused = paused;
        }

        _wake.Set();
    }

    /// <summary>Stops and returns the stitched screenshot (or null if nothing could be captured).</summary>
    /// <param name="marks">The stamped start and stop: only what is between them is kept.</param>
    public Task<StitchedCapture?> FinishAsync(CaptureMarks marks = default)
    {
        _marks = marks;
        _stopRequested = true;
        _wake.Set();
        if (!_thread.IsAlive && !_result.Task.IsCompleted)
        {
            _result.TrySetResult(null);
        }

        return _result.Task;
    }

    public void Cancel()
    {
        _cancelRequested = true;
        _stopRequested = true;
        _wake.Set();
    }

    public void Dispose()
    {
        Cancel();
        if (_thread.IsAlive && Thread.CurrentThread != _thread && !_thread.Join(TimeSpan.FromSeconds(3)))
        {
            Log.Warn("The scrolling capture thread did not stop in time.");
            return; // leave the wait handle to the finalizer rather than pull it from under the thread
        }

        _wake.Dispose();
    }

    private void Run()
    {
        try
        {
            Thread.Sleep(StartupDelayMs); // let Windows apply the overlay's live-capture hole
            using var grabber = new RegionGrabber(_area.Width, _area.Height);
            Begin(grabber);
            SetStatus(EngineStatus.Watching, IdleMessage);
            Publish(force: true);

            while (!_stopRequested)
            {
                var command = TakeCommand(out bool paused);
                if (paused)
                {
                    SetStatus(EngineStatus.Paused, "Paused — press Resume, or Done to finish.");
                    Publish();
                    _wake.WaitOne(PassivePollMs * 3);
                }
                else if (command is null)
                {
                    WatchForManualScrolling(grabber);
                }
                else
                {
                    ScrollOnce(grabber, command.Value);
                }
            }

            if (_cancelRequested)
            {
                _result.TrySetResult(null);
                return;
            }

            AbsorbFinalChange(grabber);
            _result.TrySetResult(Compose(_session!));
        }
        catch (Exception ex)
        {
            // Last line of defense on this thread: keep whatever was captured so far.
            Log.Error("The scrolling capture stopped unexpectedly.", ex);
            SetStatus(EngineStatus.Failed, "Capture stopped unexpectedly. What was captured so far is kept.");
            Publish(force: true);
            _result.TrySetResult(_cancelRequested ? null : TryCompose());
        }
    }

    /// <summary>Starts from how the area looks now, or from the view before it moved when the two line up.</summary>
    private void Begin(RegionGrabber grabber)
    {
        var now = Grab(grabber);
        if (_firstView is { } first && !now.ContentEquals(first))
        {
            now = WaitForStable(grabber, now);
            _session = new StitchSession(first, _axis);
            var update = _session.AddFrame(now);
            if (update.LinesAdded > 0)
            {
                MarkGrowth(update);
            }

            _keptFirstView = update.Aligned || update.Kind == StitchUpdateKind.NoMovement || ChangedRowFraction(first, now) <= SmallChangeFraction;
        }

        if (_session is null || !_keptFirstView)
        {
            _session = new StitchSession(now, _axis);
        }

        _lastFrame = now;
    }

    private ScrollCommand? TakeCommand(out bool paused)
    {
        lock (_gate)
        {
            paused = _paused;
            if (_paused)
            {
                return null;
            }

            if (_steps.Count > 0)
            {
                return new ScrollCommand(_steps.Dequeue(), _pacer.Delta, IsDrag: false);
            }

            if (_driveSpeed > 0)
            {
                return new ScrollCommand(_driveDirection, _pacer.DeltaForSpeed(_driveSpeed), IsDrag: true);
            }

            return _auto is { } direction ? new ScrollCommand(direction, _pacer.Delta, IsDrag: false) : null;
        }
    }

    private void WatchForManualScrolling(RegionGrabber grabber)
    {
        if (_status is not (EngineStatus.EndReached or EngineStatus.NeedsAttention))
        {
            SetStatus(EngineStatus.Watching, IdleMessage);
        }

        Publish();
        _wake.WaitOne(PassivePollMs);
        if (_stopRequested || IsPaused())
        {
            return;
        }

        var frame = Grab(grabber);
        if (frame.ContentEquals(_lastFrame))
        {
            return;
        }

        var previous = _lastFrame!;
        SetStatus(EngineStatus.Scrolling, "Scrolling and stitching…"); // lets the overlay hide its tools at once
        Publish();
        frame = WaitForStable(grabber, frame);
        _lastFrame = frame;
        var update = _session!.AddFrame(frame);
        if (!_hasScrolled && !update.Aligned && CrossAxisMotion.Moved(previous, frame, _axis))
        {
            _crossMotion = true; // the user scrolled the other way before anything was captured: the overlay switches
            Publish(force: true);
            return;
        }
        if (update.LinesAdded > 0)
        {
            MarkGrowth(update);
            SetStatus(EngineStatus.Watching, IdleMessage);
            Publish(force: true);
        }
        else if (update.Aligned || update.Kind == StitchUpdateKind.NoMovement)
        {
            SetStatus(EngineStatus.Watching, IdleMessage); // scrolled back over captured content, or nothing moved
            Publish();
        }
        else if (update.Kind == StitchUpdateKind.Failed && ChangedRowFraction(previous, frame) > SmallChangeFraction)
        {
            string reason = update.Message ?? "That jump was too big to line up.";
            SetStatus(EngineStatus.NeedsAttention, $"{reason.TrimEnd('.')} — scroll back a little.");
            Publish(force: true);
        }
        else if (update.Kind == StitchUpdateKind.LimitReached)
        {
            SetStatus(EngineStatus.EndReached, "Maximum length reached — press Done.");
            Publish(force: true);
        }
        else
        {
            SetStatus(EngineStatus.Watching, IdleMessage); // a small change that didn't line up (an animation)
            Publish();
        }
    }

    /// <summary>
    /// One step. Until a way of scrolling this app is known, every way is tried within the same step, so a single key
    /// press either scrolls or ends with a clear "doesn't scroll this way" instead of silently waiting for more presses.
    /// </summary>
    private void ScrollOnce(RegionGrabber grabber, ScrollCommand command)
    {
        SetStatus(EngineStatus.Scrolling, "Scrolling and stitching…");
        Publish();
        while (!_stopRequested)
        {
            var before = _lastFrame!;
            var frame = ScrollAndSettle(grabber, command.Direction, command.Delta, before);
            var update = _session!.AddFrame(frame);
            if (!_methodConfirmed && update.Kind == StitchUpdateKind.Failed && CrossAxisMotion.Moved(before, frame, _axis))
            {
                // This way moves the content across the capture here (Shift + wheel often scrolls down instead of
                // sideways): put the view back and treat it as not scrolling.
                Log.Info($"Scrolling {command.Direction} via {_method} moved the content the other way; undoing it.");
                _lastFrame = ScrollAndSettle(grabber, command.Direction.Opposite(), command.Delta, frame);
                update = update with { Kind = StitchUpdateKind.NoMovement };
            }
            else
            {
                _lastFrame = frame;
            }

            if (update.Kind == StitchUpdateKind.NoMovement && !_methodConfirmed && TryNextMethod(command))
            {
                SetStatus(EngineStatus.Scrolling, "Trying another way to scroll this app…");
                Publish(force: true);
                continue; // the same step, another way
            }

            HandleScrollResult(grabber, command, update);
            return;
        }
    }

    private PixelBuffer ScrollAndSettle(RegionGrabber grabber, ScrollDirection direction, int delta, PixelBuffer before)
    {
        Inject(direction, delta);
        Thread.Sleep(SettleDelayMs);
        var frame = WaitForStable(grabber, Grab(grabber));
        if (frame.ContentEquals(before))
        {
            Thread.Sleep(ConfirmStillMs); // some apps start their smooth scroll late
            frame = WaitForStable(grabber, Grab(grabber));
        }

        return frame;
    }

    private void HandleScrollResult(RegionGrabber grabber, ScrollCommand command, StitchUpdate update)
    {
        switch (update.Kind)
        {
            case StitchUpdateKind.Appended or StitchUpdateKind.Prepended or StitchUpdateKind.NoNewContent:
                _methodConfirmed = true;
                _stalls = 0;
                _failures = 0;
                _pacer = _pacer.Learn(command.Delta, update.Displacement, _session!.LastMovingLength);
                if (update.LinesAdded > 0)
                {
                    MarkGrowth(update);
                }

                Publish();
                break;

            case StitchUpdateKind.NoMovement:
                _pacer = _pacer.AfterStall();
                if (!_methodConfirmed)
                {
                    CannotScrollThisWay(command.Direction); // every way of scrolling was tried for this step
                }
                else if (++_stalls >= MaxStalls)
                {
                    ReachedEnd();
                }

                break;

            case StitchUpdateKind.Failed:
                Log.Info($"Alignment failed after scrolling {command.Direction} by {command.Delta}: {update.Message} (confidence {update.Confidence:0.00}).");
                if (SettleAndRetry(grabber, command))
                {
                    break;
                }

                _pacer = _pacer.AfterOvershoot();
                if (++_failures >= MaxFailures)
                {
                    StopAutomaticScrolling();
                    SetStatus(EngineStatus.NeedsAttention, "Couldn't line up the new content. Scroll back a little, or press Done.");
                    Publish(force: true);
                }
                else
                {
                    Recover(grabber, command);
                }

                break;

            case StitchUpdateKind.LimitReached:
                StopAutomaticScrolling();
                SetStatus(EngineStatus.EndReached, "Maximum length reached — press Done.");
                Publish(force: true);
                break;
        }
    }

    /// <summary>
    /// Browsers ease the last pixels of a smooth scroll very slowly, so a frame can look settled while text is
    /// still drawn at a fractional position. Give the view time to finish, then try the alignment again.
    /// </summary>
    private bool SettleAndRetry(RegionGrabber grabber, ScrollCommand command)
    {
        const int LateSettleMs = 300;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            Thread.Sleep(LateSettleMs);
            var frame = WaitForStable(grabber, Grab(grabber));
            if (frame.ContentEquals(_lastFrame))
            {
                return false; // nothing moved since; waiting longer won't help
            }

            _lastFrame = frame;
            var update = _session!.AddFrame(frame);
            if (update.Aligned)
            {
                Log.Info("Aligned after letting the scroll animation finish.");
                HandleScrollResult(grabber, command, update);
                return true;
            }
        }

        return false;
    }

    /// <summary>After an overshoot, scroll back half a step so the view overlaps the stitched image again.</summary>
    private void Recover(RegionGrabber grabber, ScrollCommand command)
    {
        SetStatus(EngineStatus.Scrolling, "Re-aligning…");
        Publish();
        Inject(command.Direction.Opposite(), Math.Max(ScrollPacer.MinDelta, command.Delta / 2));
        Thread.Sleep(SettleDelayMs);
        var frame = WaitForStable(grabber, Grab(grabber));
        _lastFrame = frame;
        var update = _session!.AddFrame(frame);
        if (update.Aligned)
        {
            _failures = 0;
            Log.Info("Recovered alignment after an overshoot.");
        }
    }

    private void ReachedEnd()
    {
        StopAutomaticScrolling();
        _stalls = 0;
        SetStatus(EngineStatus.EndReached, "Reached the end — press Done to open the editor.");
        Publish(force: true);
    }

    /// <summary>
    /// No way of scrolling moved the area in that direction. Says so plainly and suggests the other directions (the
    /// overlay lets the capture change direction while nothing has been captured); the next try starts over.
    /// </summary>
    private void CannotScrollThisWay(ScrollDirection direction)
    {
        StopAutomaticScrolling(stopDrive: true);
        _method = ScrollMethod.PostToTarget;
        string message = _hasScrolled
            ? "Reached the end — press Done to open the editor."
            : direction switch
            {
                ScrollDirection.Right => "This area doesn't scroll sideways. Press ↓ or ↑ to capture up or down instead.",
                ScrollDirection.Left => "This area doesn't scroll left from here. Press → for right, or ↓ ↑ for up and down.",
                ScrollDirection.Up => "This area doesn't scroll up from here. Press ↓ for down, or ← → for sideways.",
                _ => "This area doesn't scroll down. Press → or ← to capture sideways instead.",
            };
        Log.Info($"No way of scrolling moved the area {direction}.");
        SetStatus(EngineStatus.NeedsAttention, message);
        Publish(force: true);
    }

    /// <summary>
    /// Stops auto-scrolling and queued steps. A held key or drag keeps going (at the end of an endless page it picks
    /// up new content) unless <paramref name="stopDrive"/>: then it stays stopped until pressed again or moved.
    /// </summary>
    private void StopAutomaticScrolling(bool stopDrive = false)
    {
        lock (_gate)
        {
            _auto = null;
            _steps.Clear();
            if (stopDrive)
            {
                _driveSpeed = 0;
            }
        }
    }

    private bool TryNextMethod(ScrollCommand command)
    {
        var order = new List<ScrollMethod> { ScrollMethod.PostToTarget };
        if (_root != _target)
        {
            order.Add(ScrollMethod.PostToRoot);
        }

        if (!command.IsDrag)
        {
            order.Add(ScrollMethod.SendInput); // moves the cursor briefly, so never while the user drags
        }

        if (_axis == StitchAxis.Horizontal && !command.IsDrag)
        {
            order.Add(ScrollMethod.ShiftWheel); // last, and not while dragging: many apps scroll down with it (that gets undone)
        }

        int index = order.IndexOf(_method);
        if (index < 0 || index + 1 >= order.Count)
        {
            return false;
        }

        _method = order[index + 1];
        Log.Info($"No movement detected; switching scroll method to {_method}.");
        return true;
    }

    private void Inject(ScrollDirection direction, int delta)
    {
        if (_stopRequested)
        {
            return; // finished, or replaced by a capture in another direction: this one scrolls no more
        }

        int x = _area.X + (_area.Width / 2);
        int y = _area.Y + (_area.Height / 2);
        bool delivered = _method switch
        {
            ScrollMethod.PostToTarget => ScrollInjector.Post(_target, x, y, direction, delta),
            ScrollMethod.PostToRoot => ScrollInjector.Post(_root, x, y, direction, delta),
            ScrollMethod.ShiftWheel => ScrollInjector.Post(_target, x, y, direction, delta, viaShift: true),
            _ => ScrollInjector.Send(x, y, direction, delta),
        };

        if (!delivered)
        {
            Log.Warn($"Scroll input via {_method} could not be delivered.");
        }
    }

    /// <summary>
    /// Waits until the region stops changing: three identical grabs in a row (~90 ms of stillness), so the
    /// slow sub-pixel tail of a browser's smooth-scroll animation is not mistaken for the final position.
    /// </summary>
    private PixelBuffer WaitForStable(RegionGrabber grabber, PixelBuffer current)
    {
        const int RequiredMatches = 2;
        long deadline = Environment.TickCount64 + StableTimeoutMs;
        var previous = current;
        int matches = 0;
        while (Environment.TickCount64 < deadline && !_cancelRequested)
        {
            Thread.Sleep(StablePollMs);
            var next = Grab(grabber);
            matches = next.ContentEquals(previous) ? matches + 1 : 0;
            if (matches >= RequiredMatches)
            {
                return next;
            }

            previous = next;
        }

        return previous;
    }

    private void AbsorbFinalChange(RegionGrabber grabber)
    {
        var frame = Grab(grabber);
        if (frame.ContentEquals(_lastFrame))
        {
            return;
        }

        frame = WaitForStable(grabber, frame);
        if (_session!.AddFrame(frame).LinesAdded > 0)
        {
            _hasScrolled = true;
        }
    }

    private PixelBuffer Grab(RegionGrabber grabber) => grabber.Grab(_area.X, _area.Y);

    private void MarkGrowth(StitchUpdate update)
    {
        _hasScrolled = true;
        _growingAtStart = update.Kind == StitchUpdateKind.Prepended;
    }

    private bool IsPaused()
    {
        lock (_gate)
        {
            return _paused;
        }
    }

    private void SetStatus(EngineStatus status, string message)
    {
        _status = status;
        _message = message;
    }

    private void Publish(bool force = false)
    {
        var handler = Updated;
        var session = _session;
        if (handler is null || session is null)
        {
            return;
        }

        bool auto;
        bool paused;
        lock (_gate)
        {
            auto = _auto is not null;
            paused = _paused;
        }

        long now = Environment.TickCount64;
        bool previewDue = _hasScrolled && (force || now - _lastPreviewAt >= PreviewIntervalMs);
        string key = $"{_status}|{_message}|{session.OutputLength}|{auto}|{paused}|{session.CurrentOffset}";
        if (!previewDue && !force && key == _lastPublishedKey)
        {
            return;
        }

        _lastPublishedKey = key;
        BitmapSource? preview = null;
        if (previewDue || force)
        {
            preview = BuildPreview(session);
            _lastPreviewAt = now;
        }

        handler(new EngineSnapshot(_status, _message, session.OutputWidth, session.OutputHeight, session.FramesAccepted, preview, _growingAtStart, auto, paused,
            session.CurrentFrameCanonical, session.CurrentOffset, _crossMotion,
            new PreviewPlacement(_previewStart, _previewScale, session.BodyShift, -session.LeadingTrim)));
    }

    /// <summary>
    /// The long screenshot around the current view (above and below it, or both sides), so scrolling back and forth
    /// shows everything captured there. Remembers where it starts and its scale, so the overlay can draw the marks in.
    /// </summary>
    private BitmapSource BuildPreview(StitchSession session)
    {
        int lines = Math.Min(session.OutputLength, Math.Max(session.FrameLength * 3, 1600));
        int center = session.CurrentOutputPosition + (session.FrameLength / 2);
        int start = Math.Clamp(center - (lines / 2), 0, Math.Max(0, session.OutputLength - lines));
        var part = session.ComposeRange(start, lines);
        int cross = session.Axis == StitchAxis.Vertical ? part.Width : part.Height;
        double scale = cross > PreviewCrossPixels ? (double)PreviewCrossPixels / cross : 1;
        var small = scale < 1 ? PixelScaler.Downscale(part, scale) : part;
        _previewStart = start;
        _previewScale = session.Axis == StitchAxis.Vertical ? (double)small.Width / part.Width : (double)small.Height / part.Height;
        return BitmapInterop.ToBitmapSource(small, opaque: true);
    }

    private StitchedCapture Compose(StitchSession session)
    {
        var (image, placement) = session.ComposeBetween(_marks);
        return new StitchedCapture(image, placement);
    }

    private StitchedCapture? TryCompose()
    {
        try
        {
            return _session is { } session ? Compose(session) : null;
        }
        catch (OutOfMemoryException ex)
        {
            Log.Error("Not enough memory to assemble the partial screenshot.", ex);
            return null;
        }
    }

    private static double ChangedRowFraction(PixelBuffer a, PixelBuffer b)
    {
        int changed = 0;
        for (int y = 0; y < a.Height; y++)
        {
            if (!a.GetRow(y).SequenceEqual(b.GetRow(y)))
            {
                changed++;
            }
        }

        return (double)changed / a.Height;
    }

    private readonly record struct ScrollCommand(ScrollDirection Direction, int Delta, bool IsDrag);
}
