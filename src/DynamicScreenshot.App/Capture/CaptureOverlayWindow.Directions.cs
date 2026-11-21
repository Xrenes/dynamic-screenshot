using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Choosing the scrolling direction with the keyboard or the mouse. With an area selected, an arrow key, the mouse
/// wheel (Shift + wheel or a tilt wheel for sideways) or a middle-click drag starts the scrolling capture that way.
/// Until anything has been captured another direction simply starts over that way (the first choice couldn't scroll,
/// or was a slip); after that the axis stays fixed. Holding an arrow key keeps scrolling; middle-click and move
/// scrolls faster the further the mouse goes (a middle-click without moving keeps it going until the next click).
/// </summary>
public partial class CaptureOverlayWindow
{
    private const double HeldKeySpeed = 0.6;
    private static readonly TimeSpan StatusHold = TimeSpan.FromSeconds(3);

    private ScrollDirection? _keyDrive;
    private Point? _panAnchor;
    private ScrollDirection? _panDirection;
    private bool _panMoved;
    private DateTime _statusHeldUntil;
    private WheelNotches _wheel;
    private WheelNotches _tilt;

    /// <summary>True while a scrolling capture runs (for the UI tests).</summary>
    internal bool IsCapturingLive => _mode == OverlayMode.Live;

    /// <summary>The axis the scrolling capture is fixed to.</summary>
    internal StitchAxis CaptureAxis => _liveAxis;

    private static ScrollDirection DirectionForKey(Key key) => key switch
    {
        Key.Up => ScrollDirection.Up,
        Key.Down => ScrollDirection.Down,
        Key.Left => ScrollDirection.Left,
        _ => ScrollDirection.Right,
    };

    private static bool IsArrow(Key key) => key is Key.Up or Key.Down or Key.Left or Key.Right;

    /// <summary>Starts a scrolling capture of the selected area that way, beginning with one step.</summary>
    private void StartTowards(ScrollDirection direction)
    {
        EndPan(); // a waiting middle-click auto-scroll must not keep the mouse captured
        StartLive(direction, autoStart: false);
        if (_mode == OverlayMode.Live)
        {
            _engine?.RequestStep(direction);
        }
    }

    /// <summary>
    /// A direction on the other axis during the capture. While nothing has been captured the capture starts over that
    /// way; returns false once it has grown (the axis then stays fixed).
    /// </summary>
    private bool TrySwitchAxis(ScrollDirection direction)
    {
        if (_mode != OverlayMode.Live || direction.Axis() == _liveAxis || _engine is not { HasScrolled: false } engine)
        {
            return false;
        }

        Log.Info($"Nothing captured yet; the scrolling capture now goes {direction}.");
        StopDirectInput();
        _dragTab?.ReleaseMouseCapture(); // an arrow handle held on the old axis lets go
        EndTabDrag();
        _engine = null;
        engine.Cancel();
        _ = Task.Run(engine.Dispose); // its thread may take a moment to notice; don't hold up the window
        PreviewImage.Source = null;
        _liveAuto = false;
        _livePaused = false;
        _mode = OverlayMode.Selected;
        StartTowards(direction);
        return true;
    }

    /// <summary>An arrow key during the capture: one step per press, continuous while held.</summary>
    private bool HandleLiveArrow(Key key, bool isRepeat)
    {
        var direction = DirectionForKey(key);
        if (direction.Axis() != _liveAxis)
        {
            if (!TrySwitchAxis(direction))
            {
                ShowLiveStatus(AxisHint());
            }

            return true;
        }

        _liveDirection = direction;
        if (isRepeat)
        {
            if (_keyDrive != direction)
            {
                _keyDrive = direction;
                _engine?.SetDrive(direction, HeldKeySpeed);
            }
        }
        else
        {
            _engine?.RequestStep(direction);
        }

        UpdateLiveButtons();
        return true;
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (_keyDrive is { } direction && IsArrow(e.Key))
        {
            _keyDrive = null;
            _engine?.SetDrive(direction, 0);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Mouse wheel on the overlay. With an area selected it starts the capture in the wheel's direction; during a
    /// capture (outside the area, where the app doesn't get the wheel itself) it scrolls one step.
    /// </summary>
    private bool HandleWheel(ScrollDirection requested, bool plainWheel)
    {
        if (_mode == OverlayMode.Selected)
        {
            StartTowards(requested);
            return true;
        }

        if (_mode != OverlayMode.Live)
        {
            return false;
        }

        if (requested.Axis() != _liveAxis)
        {
            if (TrySwitchAxis(requested))
            {
                return true; // nothing captured yet: go that way instead
            }

            if (!plainWheel)
            {
                ShowLiveStatus(AxisHint());
                return true;
            }

            requested = requested == ScrollDirection.Down ? ScrollDirection.Right : ScrollDirection.Left; // the plain wheel moves a sideways capture
        }

        _liveDirection = requested;
        _engine?.RequestStep(requested);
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

    // ---- middle-click auto-scroll ----

    private void OnRootPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_panAnchor is not null)
        {
            EndPan(); // any click ends auto-scrolling
            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Middle || _mode != OverlayMode.Selected)
        {
            return;
        }

        var position = e.GetPosition(this);
        if (!ToDip(_selection).Contains(position))
        {
            return;
        }

        _panAnchor = position;
        _panMoved = false;
        _panDirection = null;
        PlaceAt(PanMarker, position.X - (PanMarker.Width / 2), position.Y - (PanMarker.Height / 2));
        PanMarker.Visibility = Visibility.Visible;
        Mouse.OverrideCursor = Cursors.ScrollAll;
        Root.CaptureMouse();
        e.Handled = true;
    }

    private void OnRootPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_panAnchor is null || e.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        if (_panMoved)
        {
            EndPan(); // held and moved: letting go stops
        }

        // Otherwise it was a click: keep scrolling with the mouse until the next click.
        e.Handled = true;
    }

    /// <summary>
    /// Further from where the middle button was pressed = faster. The direction is picked by the first move that is
    /// clearly up/down or sideways; a hand's diagonal start doesn't count yet.
    /// </summary>
    private void UpdatePan(Point position, Point anchor)
    {
        var offset = position - anchor;
        if (_mode == OverlayMode.Selected)
        {
            if (AxisPicker.FromDrag(offset.X, offset.Y) is not { } axis)
            {
                return;
            }

            var first = axis == StitchAxis.Horizontal
                ? (offset.X > 0 ? ScrollDirection.Right : ScrollDirection.Left)
                : (offset.Y > 0 ? ScrollDirection.Down : ScrollDirection.Up);
            PanMarker.Visibility = Visibility.Collapsed; // the area becomes a live view of the app
            StartLive(first, autoStart: false);
            if (_mode != OverlayMode.Live)
            {
                EndPan();
                return;
            }
        }

        if (_mode != OverlayMode.Live)
        {
            return;
        }

        _panMoved = true;
        double along = _liveAxis == StitchAxis.Vertical ? offset.Y : offset.X;
        var direction = _liveAxis == StitchAxis.Vertical
            ? (along >= 0 ? ScrollDirection.Down : ScrollDirection.Up)
            : (along >= 0 ? ScrollDirection.Right : ScrollDirection.Left);
        _panDirection = direction;
        _liveDirection = direction;
        _engine?.SetDrive(direction, ScrollPacer.SpeedFromDrag(Math.Abs(along)));
        Mouse.OverrideCursor = direction switch
        {
            ScrollDirection.Up => Cursors.ScrollN,
            ScrollDirection.Down => Cursors.ScrollS,
            ScrollDirection.Left => Cursors.ScrollW,
            _ => Cursors.ScrollE,
        };
        UpdateLiveButtons();
    }

    private void EndPan()
    {
        if (_panAnchor is null)
        {
            return;
        }

        if (_panDirection is { } direction)
        {
            _engine?.SetDrive(direction, 0);
        }

        _panAnchor = null;
        _panDirection = null;
        _panMoved = false;
        PanMarker.Visibility = Visibility.Collapsed;
        Mouse.OverrideCursor = null;
        if (Root.IsMouseCaptured)
        {
            Root.ReleaseMouseCapture();
        }
    }

    /// <summary>Stops anything the keyboard or mouse is driving (before finishing or closing).</summary>
    private void StopDirectInput()
    {
        EndPan();
        if (_keyDrive is { } direction)
        {
            _keyDrive = null;
            _engine?.SetDrive(direction, 0);
        }
    }

    private string AxisHint() => _liveAxis == StitchAxis.Vertical
        ? "This capture scrolls up and down. For sideways, press Esc twice and start again with ← or →."
        : "This capture scrolls sideways. For up and down, press Esc twice and start again with ↑ or ↓.";

    /// <summary>Shows a message in the capture bar for a few seconds, ahead of the engine's own status.</summary>
    private void ShowLiveStatus(string message)
    {
        LiveStatus.Text = message;
        _statusHeldUntil = DateTime.UtcNow + StatusHold;
    }
}
