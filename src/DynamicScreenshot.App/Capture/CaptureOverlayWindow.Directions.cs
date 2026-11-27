using System.Windows.Input;
using System.Windows.Interop;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Choosing the scrolling direction, with the mouse wheel or the arrow keys only. With an area selected, an arrow key
/// or the mouse wheel (Shift + wheel or a tilt wheel for sideways) starts the scrolling capture that way. Until
/// anything has been captured another direction simply starts over that way (the first choice couldn't scroll, or was
/// a slip); after that the axis stays fixed. Holding an arrow key keeps scrolling.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const double HeldKeySpeed = 0.6; // pages per second while an arrow key is held
    private static readonly TimeSpan StatusHold = TimeSpan.FromSeconds(3);

    private ScrollDirection? _keyDrive;
    private DateTime _statusHeldUntil;
    private WheelNotches _wheel;
    private WheelNotches _tilt;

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
        StartLive(direction);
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
        if (_mode != OverlayMode.Live || direction.Axis() == _liveAxis || _engine is not { HasScrolled: false })
        {
            return false;
        }

        Log.Info($"Nothing captured yet; the scrolling capture now goes {direction}.");
        StopEngineQuietly();
        _mode = OverlayMode.Selected; // the paused tool stays paused: the capture goes on, only the other way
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
    /// Mouse wheel on the overlay. With an area selected it starts the capture in the wheel's direction (unless text
    /// is being typed); during a capture (outside the area, where the app doesn't get the wheel itself) it scrolls one step.
    /// </summary>
    private bool HandleWheel(ScrollDirection requested, bool plainWheel)
    {
        if (_mode == OverlayMode.Selected)
        {
            if (!OverlayInput.StartsScroll(InputState))
            {
                return false;
            }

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

    /// <summary>Stops anything the keyboard is driving (before finishing or closing).</summary>
    private void StopDirectInput()
    {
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
