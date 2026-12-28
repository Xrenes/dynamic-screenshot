using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// The scrolling capture's directions: the ↑ ↓ ← → buttons above the tool bar, and the arrow keys, which do the same.
/// Pressing one gives the capture permission to follow scrolling that way. Nothing scrolls by itself: the page moves
/// when you scroll it (the mouse wheel over the area goes straight to the app; a wheel turn elsewhere on the screen
/// scrolls it one step), and holding a key does not repeat. The lit button follows the way the page last moved, and
/// pressing it again stops: before anything was captured the area comes back as it was; after that the capture pauses
/// with the tools ready, and a direction goes on while Done finishes. Until something has been captured another axis
/// simply starts over that way; after that the axis stays fixed (the other axis's buttons dim).
/// </summary>
internal partial class CaptureOverlayWindow
{
    private static readonly TimeSpan StatusHold = TimeSpan.FromSeconds(3);

    private ScrollDirection? _armedDirection;
    private DateTime _statusHeldUntil;
    private WheelNotches _wheel;
    private WheelNotches _tilt;

    /// <summary>The axis the scrolling capture is fixed to.</summary>
    internal StitchAxis CaptureAxis => _liveAxis;

    /// <summary>Whether Scan is lit, i.e. scrolling is unlocked (for the UI tests).</summary>
    internal bool IsScanLit => ScanButton.IsChecked == true;

    private static ScrollDirection DirectionForKey(Key key) => key switch
    {
        Key.Up => ScrollDirection.Up,
        Key.Down => ScrollDirection.Down,
        Key.Left => ScrollDirection.Left,
        _ => ScrollDirection.Right,
    };

    /// <summary>
    /// Scan: unlocks scrolling (up and down; a Shift + wheel turn beside the area switches to sideways while nothing
    /// has been captured). Pressed while scanning it stops, as Done does; while stopped it goes on.
    /// </summary>
    private void OnScanClick(object sender, RoutedEventArgs e)
    {
        if (IsLiveSuspended)
        {
            ResumeLiveCapture(null);
        }
        else if (_mode == OverlayMode.Live)
        {
            StopCapturing();
        }
        else if (_mode == OverlayMode.Selected && OverlayInput.StartsScroll(InputState))
        {
            StartLive(ScrollDirection.Down);
        }

        SyncDirectionButtons(); // the button toggled itself; show the real state
        UpdateLiveButtons();
        FocusOverlay(); // keys (Enter, Esc) keep working after a click
    }

    /// <summary>A direction button or an arrow key (each press once; a held key does not repeat).</summary>
    private void ToggleDirection(ScrollDirection direction)
    {
        if (IsLiveSuspended)
        {
            // Paused with the tools out: a direction on the capture's axis goes on capturing.
            if (direction.Axis() == _liveAxis)
            {
                ResumeLiveCapture(direction);
            }
            else
            {
                ShowLiveStatus(AxisHint());
            }
        }
        else if (_mode == OverlayMode.Selected)
        {
            if (OverlayInput.StartsScroll(InputState))
            {
                StartLive(direction); // no step: the capture follows your own scrolling from here
            }
        }
        else if (_mode == OverlayMode.Live)
        {
            if (_livePaused)
            {
                ResumeEngine(direction);
            }
            else if (direction == _armedDirection)
            {
                StopCapturing(); // the lit button again: stop
            }
            else if (direction.Axis() == _liveAxis)
            {
                _armedDirection = direction;
                _liveDirection = direction;
            }
            else if (!TrySwitchAxis(direction))
            {
                ShowLiveStatus(AxisHint());
            }
        }

        SyncDirectionButtons();
        UpdateLiveButtons();
    }

    /// <summary>
    /// Stops following the scrolling. With nothing captured yet the area comes back as it was; otherwise the capture
    /// pauses on the view as it is now, with the tool that was in use picked up again for drawing.
    /// </summary>
    private void StopCapturing()
    {
        if (_engine?.HasScrolled != true)
        {
            ReturnToSelection();
            return;
        }

        if (SuspendLiveForEditing())
        {
            ResumeTools();
        }
        else if (_engine is { } engine)
        {
            _livePaused = true; // couldn't freeze the view: at least stop following the scrolling
            engine.SetPaused(true);
        }

        _armedDirection = null;
    }

    /// <summary>Goes on after a pause that couldn't freeze the view.</summary>
    private void ResumeEngine(ScrollDirection direction)
    {
        if (direction.Axis() != _liveAxis)
        {
            ShowLiveStatus(AxisHint());
            return;
        }

        _livePaused = false;
        _engine?.SetPaused(false);
        _armedDirection = direction;
        _liveDirection = direction;
        MarkLiveActivity();
    }

    /// <summary>
    /// A direction on the other axis during the capture. While nothing has been captured the capture starts over that
    /// way; returns false once it has grown (the axis then stays fixed).
    /// </summary>
    private bool TrySwitchAxis(ScrollDirection direction)
    {
        if (_mode != OverlayMode.Live || direction.Axis() == _liveAxis || _engine is not { HasScrolled: false })
        {
            return false;
        }

        Log.Info($"Nothing captured yet; the scrolling capture now goes {direction}.");
        var firstView = ViewFrameOriented();
        var (spot, stamp) = (_startSpot, _armedStamp);
        StopEngineQuietly();
        _mode = OverlayMode.Selected; // the paused tool stays paused: the capture goes on, only the other way
        StartLive(direction, firstView);
        KeepStampsOnNewAxis(spot, stamp);
        return true;
    }

    /// <summary>An arrow key during the capture: the same as its button, once per press.</summary>
    private bool HandleLiveArrow(Key key, bool isRepeat)
    {
        if (!isRepeat)
        {
            ToggleDirection(DirectionForKey(key));
        }

        return true;
    }

    /// <summary>Scan is lit while scrolling is unlocked.</summary>
    private void SyncDirectionButtons()
    {
        bool scanning = _mode == OverlayMode.Live && !_livePaused;
        ScanButton.IsChecked = scanning;
        ScanButton.IsEnabled = _mode != OverlayMode.Finishing && !SpansDisplays; // a scrolling capture stays on one display
        ScanIcon.Data = (System.Windows.Media.Geometry)FindResource(scanning ? "Icon.Unlock" : "Icon.Lock");
        ScanText.Text = scanning ? "Unlocked" : "Locked";
        ScanButton.ToolTip = scanning
            ? "Scrolling is unlocked: scroll the page. Click (or Done) to lock it and edit"
            : "Scrolling is locked: click to unlock it";
    }

    /// <summary>
    /// Mouse wheel on the overlay. It never starts a capture by itself (a direction does). During a capture, a turn
    /// outside the area (over it, the app gets the wheel itself) scrolls the page one step that way.
    /// </summary>
    private bool HandleWheel(ScrollDirection requested, bool plainWheel)
    {
        if (_mode != OverlayMode.Live)
        {
            return false;
        }

        if (requested.Axis() != _liveAxis)
        {
            if (!plainWheel)
            {
                if (TrySwitchAxis(requested))
                {
                    _engine?.RequestStep(requested); // nothing captured yet: Scan goes sideways from here
                }
                else
                {
                    ShowLiveStatus(AxisHint());
                }

                return true;
            }

            requested = requested == ScrollDirection.Down ? ScrollDirection.Right : ScrollDirection.Left; // the plain wheel moves a sideways capture
        }

        _livePaused = false;
        _liveDirection = requested;
        _armedDirection = requested; // the lit button follows the way you scroll
        MarkLiveActivity();
        _engine?.RequestStep(requested);
        SyncDirectionButtons();
        UpdateLiveButtons();
        return true;
    }

    /// <summary>The tilt wheel (WM_MOUSEHWHEEL) has no WPF event, so it is read from the window messages.</summary>
    private void HookTiltWheel() => HwndSource.FromHwnd(_hwnd)?.AddHook(OnWindowMessage);

    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WM_MOUSEHWHEEL)
        {
            int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            (int notch, _tilt) = _tilt.Add(delta);
            if (notch != 0 && HandleWheel(notch > 0 ? ScrollDirection.Right : ScrollDirection.Left, plainWheel: false))
            {
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private string AxisHint() => _liveAxis == StitchAxis.Vertical
        ? "This capture scrolls up and down. For sideways, start again and Shift + wheel beside the area first."
        : "This capture scrolls sideways. For up and down, start again and turn the wheel beside the area first.";

    /// <summary>Shows a message in the capture bar for a few seconds, ahead of the engine's own status.</summary>
    private void ShowLiveStatus(string message)
    {
        LiveStatus.Text = message;
        _statusHeldUntil = DateTime.UtcNow + StatusHold;
    }
}
