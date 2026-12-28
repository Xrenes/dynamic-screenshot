using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Live scrolling capture, started by a direction button (or arrow key) on the selected area. The selection becomes a
/// real hole in the overlay so the actual app shows through and receives the user's own mouse wheel. The engine
/// watches the scrolling (and scrolls one step per wheel turn outside the area) and stitches; the overlay shows
/// progress and a live preview (only now, not before). The drawing tool pauses, lit, while the page moves: what was
/// drawn stays on screen, and the tool comes back when the capture stops — on the area, or in the editor after Done.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const int MinLiveSize = 32; // pixels on each side
    private static readonly TimeSpan EscapeConfirmWindow = TimeSpan.FromSeconds(2.5);

    private ScrollCaptureEngine? _engine;
    private StitchAxis _liveAxis = StitchAxis.Vertical;
    private ScrollDirection _liveDirection = ScrollDirection.Down;
    private bool _livePaused;
    private DateTime _escapeArmedUntil;

    /// <summary>The tool that was in use when scrolling started; it comes back when scrolling stops.</summary>
    private OverlayToolInfo? _pausedTool;

    /// <summary>True while a scrolling capture runs (for the UI tests).</summary>
    internal bool IsCapturingLive => _mode == OverlayMode.Live;

    /// <summary>The tool waiting for the scrolling capture to stop (for the UI tests).</summary>
    internal EditorTool? PausedTool => _pausedTool?.Tool;

    /// <param name="firstView">The area before the page moved, when a sideways scroll turned the capture that way.</param>
    private void StartLive(ScrollDirection direction, DynamicScreenshot.Core.Imaging.PixelBuffer? firstView = null)
    {
        if (_mode is OverlayMode.Live or OverlayMode.Finishing)
        {
            return;
        }

        if (SpansDisplays)
        {
            return; // a scrolling capture stays on one display
        }

        if (_selection.Width < MinLiveSize || _selection.Height < MinLiveSize)
        {
            ShowNote("Select a larger area to scroll-capture", TimeSpan.FromSeconds(2));
            return;
        }

        PauseTools();
        _mode = OverlayMode.Live;
        _liveAxis = direction.Axis();
        _liveDirection = direction;
        _armedDirection = direction;
        _livePaused = false;
        _marksWindow?.HideMarks();
        SyncToolButtons(); // the paused tool stays lit, so it's clear what you were using
        SyncDirectionButtons();
        _escapeArmedUntil = default;
        Cursor = Cursors.Arrow;
        LiveStatus.Text = "Starting…";
        LiveSize.Text = "Starting…";
        LiveDot.Visibility = Visibility.Visible;
        FinishSpinner.Visibility = Visibility.Collapsed;
        UpdateLiveButtons();
        LayoutChrome();
        if (!_visibleToScreenshots)
        {
            WindowRegion.ExcludeFromCapture(_hwnd, true);
        }

        var area = ToScreen(_selection);
        var (target, root) = WindowLocator.FindScrollTarget(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        var engine = new ScrollCaptureEngine(area, _liveAxis, target, root, firstView);
        engine.Updated += snapshot => Dispatcher.InvokeAsync(() =>
        {
            if (ReferenceEquals(engine, _engine))
            {
                OnEngineUpdated(snapshot); // an engine replaced by a change of direction may still report once
            }
        });
        _engine = engine;
        StartLiveIdleWatch();
        engine.Start();
        // Chromium ignores wheel messages unless the window under the scroll point is its own, so make sure
        // the live hole really exposes the app there.
        var probe = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = area.X + (area.Width / 2), Y = area.Y + (area.Height / 2) });
        NativeMethods.GetWindowThreadProcessId(probe, out uint probeProcess);
        string under = probe == _hwnd
            ? "the overlay itself (hole missing)"
            : probeProcess == (uint)Environment.ProcessId ? "another QShot window" : WindowLocator.GetClassName(probe);
        Log.Info($"Scrolling capture started: {area}, {_liveAxis}, target {WindowLocator.GetClassName(target)} (0x{target:X}), window under scroll point: {under}; paused tool: {_pausedTool?.Name ?? "none"}.");
    }

    /// <summary>The tool (and any text being typed) is put aside while scrolling; what was drawn stays.</summary>
    private void PauseTools()
    {
        CommitTextEditing();
        CloseOptions();
        if (_toolInfo is { } info)
        {
            _pausedTool = info;
            DropTool();
        }
    }

    /// <summary>The tool that was put aside for scrolling is picked up again.</summary>
    private void ResumeTools()
    {
        if (_pausedTool is { } info)
        {
            _pausedTool = null;
            ActivateTool(info);
        }
    }

    private void OnEngineUpdated(EngineSnapshot snapshot)
    {
        if (_mode is not (OverlayMode.Live or OverlayMode.Finishing))
        {
            return;
        }

        if (_mode == OverlayMode.Live && snapshot.CrossMotion && _engine?.HasScrolled != true)
        {
            // Unlocked and scrolled sideways (or up and down on a sideways capture) first: follow that way instead.
            var other = _liveAxis == StitchAxis.Vertical ? ScrollDirection.Right : ScrollDirection.Down;
            TrySwitchAxis(other);
            return;
        }

        if (_mode == OverlayMode.Live)
        {
            OnLiveView(snapshot);
        }

        if (_engine is { KeptFirstView: false } && _startSpot is not null)
        {
            _startSpot = null; // the page jumped too far sideways to know where the start is now
            SetMark(StampKind.Start, null);
        }

        TrackMarks(snapshot);
        if (DateTime.UtcNow >= _escapeArmedUntil && DateTime.UtcNow >= _statusHeldUntil)
        {
            LiveStatus.Text = snapshot.Message;
        }

        _livePaused = snapshot.IsPaused;
        LiveDot.Fill = (Brush)FindResource(snapshot.Status switch
        {
            EngineStatus.Scrolling => "Brush.Danger",
            EngineStatus.Paused or EngineStatus.NeedsAttention => "Brush.Warning",
            EngineStatus.EndReached => "Brush.Success",
            EngineStatus.Failed => "Brush.Danger",
            _ => "Brush.Accent",
        });

        if (snapshot.Preview is not null)
        {
            // The long screenshot around where you are, with your edits drawn in where they belong.
            _lastPreview = (snapshot.Preview, snapshot.PreviewAt);
            PreviewImage.VerticalAlignment = VerticalAlignment.Center;
            PreviewImage.HorizontalAlignment = HorizontalAlignment.Center;
            ShowPreviewWithMarks();
        }

        UpdateLiveButtons();
        LayoutChrome();
    }

    private void UpdateLiveButtons()
    {
        bool stopped = _livePaused || IsLiveSuspended;
        PauseIcon.Data = (Geometry)FindResource(stopped ? "Icon.Play" : "Icon.Pause");
        PauseButton.ToolTip = stopped ? "Go on capturing (P)" : "Stop capturing (P)";
        LiveStopButton.ToolTip = _engine?.HasScrolled == true ? "Discard (Esc twice)" : "Back to the area (Esc)";
    }

    private void OnPauseClick(object sender, RoutedEventArgs e) => TogglePause();

    /// <summary>The capture bar's pause button: the same as pressing the lit direction (stop), or going on again.</summary>
    private void TogglePause()
    {
        if (IsLiveSuspended)
        {
            ResumeLiveCapture(null); // stopped with the tools out: go on the way it was going
            return;
        }

        if (_mode != OverlayMode.Live)
        {
            return;
        }

        if (_livePaused)
        {
            ResumeEngine(_liveDirection);
        }
        else
        {
            StopCapturing();
        }

        SyncDirectionButtons();
        UpdateLiveButtons();
    }

    /// <summary>Done: stops scrolling. The area then holds still for editing; save or copy from the action bar.</summary>
    private void OnFinishClick(object sender, RoutedEventArgs e)
    {
        if (_mode == OverlayMode.Live)
        {
            StopCapturing();
            SyncDirectionButtons();
            UpdateLiveButtons();
        }
    }

    /// <summary>The bar's close button: back to the area while nothing was captured, otherwise discard.</summary>
    private void OnLiveStopClick(object sender, RoutedEventArgs e)
    {
        if (IsLiveSuspended)
        {
            ResumeLiveCapture(null);
        }

        if (_engine?.HasScrolled == true)
        {
            _coordinator.Cancel();
        }
        else
        {
            ReturnToSelection();
        }
    }

    private bool HandleLiveKey(Key key, bool isRepeat)
    {
        switch (key)
        {
            case Key.Escape:
                HandleLiveEscape();
                return true;
            case Key.Enter:
                StopCapturing(); // stop scrolling, then save the long screenshot right away
                SyncDirectionButtons();
                UpdateLiveButtons();
                QuickSave();
                return true;
            case Key.P:
                TogglePause();
                return true;
            case Key.Up or Key.Down or Key.Left or Key.Right:
                return HandleLiveArrow(key, isRepeat);
            default:
                return false;
        }
    }

    private void HandleLiveEscape()
    {
        if (PutStampDown())
        {
            return; // Esc first puts down a stamp that is being placed
        }

        switch (OverlayInput.ForEscape(InputState))
        {
            case EscapeAction.ReturnToSelection:
                ReturnToSelection();
                break;
            case EscapeAction.ArmDiscard:
                _escapeArmedUntil = DateTime.UtcNow + EscapeConfirmWindow;
                LiveStatus.Text = "Press Esc again to discard, or Enter to keep it.";
                LayoutChrome();
                break;
            default:
                _coordinator.Cancel();
                break;
        }
    }

    /// <summary>
    /// Stops a scrolling capture that hasn't captured anything yet: the area, what was drawn on it and the tool
    /// all come back, as before scrolling.
    /// </summary>
    private void ReturnToSelection()
    {
        if (_mode != OverlayMode.Live)
        {
            return;
        }

        StopEngineQuietly();
        _escapeArmedUntil = default;
        _appliedRegionKey = string.Empty;
        if (_hwnd != IntPtr.Zero)
        {
            WindowRegion.Clear(_hwnd); // the frozen picture covers the area again
            if (!_visibleToScreenshots)
            {
                WindowRegion.ExcludeFromCapture(_hwnd, false);
            }
        }

        ClearCaptureMarks();
        _mode = OverlayMode.Selected;
        _armedDirection = null;
        _marksWindow?.HideMarks();
        Log.Info("Scrolling capture stopped before anything was captured; back to the selected area.");
        ResumeTools();
        SyncDirectionButtons();
        UpdateLiveButtons();
        LayoutChrome();
    }

    /// <summary>Stops the engine without waiting for its thread; its result is not needed.</summary>
    private void StopEngineQuietly()
    {
        var engine = _engine;
        _engine = null;
        PreviewImage.Source = null;
        _livePaused = false;
        if (engine is null)
        {
            return;
        }

        engine.Cancel();
        _ = Task.Run(engine.Dispose); // its thread may take a moment to notice; don't hold up the window
    }

    /// <param name="trigger">What finished it, for the log.</param>
    /// <param name="action">What happens to the long screenshot: copy, save, print or copy its text.</param>
    private async Task FinishLiveAsync(string trigger, CaptureAction action, string? savePath = null, CaptureExport? export = null)
    {
        if (_engine is not { } engine || _mode == OverlayMode.Finishing)
        {
            return;
        }

        Log.Info($"Finishing the scrolling capture ({trigger}).");
        _mode = OverlayMode.Finishing;
        _marksWindow?.HideMarks();
        SyncDirectionButtons();
        LiveStatus.Text = "Finishing — putting the screenshot together…  (Esc cancels)";
        LiveDot.Visibility = Visibility.Collapsed;
        FinishSpinner.Visibility = Visibility.Visible;
        LayoutChrome(); // the live preview is gone at once: only the capture bar's progress stays while it is put together
        try
        {
            var capture = await engine.FinishAsync(_captureMarks);
            if (_closed)
            {
                return; // cancelled meanwhile (Esc): the overlay is gone and nothing should open
            }

            if (capture is null)
            {
                _coordinator.Fail("Nothing was captured yet, so there was no screenshot to open.");
                return;
            }

            // What was drawn before scrolling moves onto the long screenshot with its content,.
            var document = AnnotationTransfer.OntoStitched(Document, _selection, capture.Image, PlacementForMarks(capture.Placement));
            _coordinator.Complete(new CaptureResult(document, action, ToScreen(_selection), savePath, export));
        }
        catch (Exception ex)
        {
            // Whatever went wrong while putting it together, the full-screen overlay must never stay stuck on top:
            // log it, close the overlay and tell the user.
            Log.Error("The scrolling capture could not be put together.", ex);
            if (!_closed)
            {
                _coordinator.Fail("The scrolling capture couldn't be put together. Details were written to the log.");
            }
        }
    }

    private void DisposeEngine()
    {
        var engine = _engine;
        _engine = null;
        if (engine is null)
        {
            return;
        }

        engine.Cancel();
        engine.Dispose();
    }
}
