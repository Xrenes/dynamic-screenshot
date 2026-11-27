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
/// Live scrolling capture, started by the mouse wheel or an arrow key on the selected area. The selection becomes a
/// real hole in the overlay so the actual app shows through and still receives the user's own mouse wheel. The engine
/// scrolls, watches for changes and stitches; the overlay shows progress and a live preview (only now, not before).
/// The drawing tools pause meanwhile: what was drawn is kept, and the tool comes back when the capture stops — on the
/// area if nothing was captured, or in the editor, on the long screenshot, after "Done".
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

    private void StartLive(ScrollDirection direction)
    {
        if (_mode is OverlayMode.Live or OverlayMode.Finishing)
        {
            return;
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
        _livePaused = false;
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
        var engine = new ScrollCaptureEngine(area, _liveAxis, target, root);
        engine.Updated += snapshot => Dispatcher.InvokeAsync(() =>
        {
            if (ReferenceEquals(engine, _engine))
            {
                OnEngineUpdated(snapshot); // an engine replaced by a change of direction may still report once
            }
        });
        _engine = engine;
        engine.Start();
        // Chromium ignores wheel messages unless the window under the scroll point is its own, so make sure
        // the live hole really exposes the app there.
        var probe = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = area.X + (area.Width / 2), Y = area.Y + (area.Height / 2) });
        NativeMethods.GetWindowThreadProcessId(probe, out uint probeProcess);
        string under = probe == _hwnd
            ? "the overlay itself (hole missing)"
            : probeProcess == (uint)Environment.ProcessId ? "another Dynamic Screenshot window" : WindowLocator.GetClassName(probe);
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

        LiveSize.Text = $"{snapshot.Width:N0} × {snapshot.Height:N0} px";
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
            PreviewImage.Source = snapshot.Preview;
            if (_liveAxis == StitchAxis.Vertical)
            {
                PreviewImage.VerticalAlignment = snapshot.GrowingAtStart ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                PreviewImage.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                PreviewImage.HorizontalAlignment = snapshot.GrowingAtStart ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                PreviewImage.VerticalAlignment = VerticalAlignment.Center;
            }
        }

        UpdateLiveButtons();
        LayoutChrome();
    }

    private void UpdateLiveButtons()
    {
        PauseIcon.Data = (Geometry)FindResource(_livePaused ? "Icon.Play" : "Icon.Pause");
        PauseButton.ToolTip = _livePaused ? "Resume (P)" : "Pause (P)";
        LiveStopButton.ToolTip = _engine?.HasScrolled == true ? "Discard (Esc twice)" : "Back to the area (Esc)";
    }

    private void OnPauseClick(object sender, RoutedEventArgs e) => TogglePause();

    private void TogglePause()
    {
        _livePaused = !_livePaused;
        _engine?.SetPaused(_livePaused);
        UpdateLiveButtons();
    }

    private async void OnFinishClick(object sender, RoutedEventArgs e) => await FinishLiveAsync("the Done button");

    /// <summary>The bar's close button: back to the area while nothing was captured, otherwise discard.</summary>
    private void OnLiveStopClick(object sender, RoutedEventArgs e)
    {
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
                _ = FinishLiveAsync("Enter");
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
        switch (OverlayInput.ForEscape(InputState))
        {
            case EscapeAction.ReturnToSelection:
                ReturnToSelection();
                break;
            case EscapeAction.ArmDiscard:
                _escapeArmedUntil = DateTime.UtcNow + EscapeConfirmWindow;
                LiveStatus.Text = "Press Esc again to discard, or Enter to keep it.";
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

        _mode = OverlayMode.Selected;
        Log.Info("Scrolling capture stopped before anything was captured; back to the selected area.");
        ResumeTools();
        LayoutChrome();
    }

    /// <summary>Stops the engine without waiting for its thread; its result is not needed.</summary>
    private void StopEngineQuietly()
    {
        StopDirectInput();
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

    /// <param name="trigger">What finished it (Enter or the Done button), for the log.</param>
    private async Task FinishLiveAsync(string trigger)
    {
        if (_engine is not { } engine || _mode == OverlayMode.Finishing)
        {
            return;
        }

        Log.Info($"Finishing the scrolling capture ({trigger}).");
        StopDirectInput();
        _mode = OverlayMode.Finishing;
        LiveStatus.Text = "Finishing — putting the screenshot together…  (Esc cancels)";
        LiveDot.Visibility = Visibility.Collapsed;
        FinishSpinner.Visibility = Visibility.Visible;
        try
        {
            var capture = await engine.FinishAsync();
            if (_closed)
            {
                return; // cancelled meanwhile (Esc): the overlay is gone and nothing should open
            }

            if (capture is null)
            {
                _coordinator.Fail("Nothing was captured yet, so there was no screenshot to open.");
                return;
            }

            // What was drawn before scrolling moves onto the long screenshot with its content, and the editor picks
            // up the tool that was in use.
            var document = AnnotationTransfer.OntoStitched(Document, _selection, capture.Image, capture.Placement);
            var start = new EditorStart(_options, _pausedTool?.Tool ?? EditorTool.Select);
            _coordinator.Complete(new CaptureResult(document, CaptureAction.Edit, ToScreen(_selection), start));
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
