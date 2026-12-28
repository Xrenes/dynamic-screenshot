using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// The Start and Stop stamps, in the capture bar while scrolling is unlocked. Pick one, then click the line on the page
/// where the screenshot should begin (or end). The stamps show only in the live preview, never over the page (just a line
/// under the mouse while placing one). They stay on their content while the page scrolls, and only what is between them is kept. Everything captured is held on to until the end, so a stamp can
/// be placed again elsewhere, or removed with a right-click on its button.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const int MinMarkedLength = 8; // pixels between the two stamps
    private static readonly TimeSpan WheelPassThrough = TimeSpan.FromMilliseconds(300);

    private CaptureMarks _captureMarks;
    private StampKind? _armedStamp;
    private (int X, int Y)? _startSpot; // where Start was clicked, in the area, while nothing had scrolled yet
    private Point? _stampMouse; // in the area, in WPF units
    private DateTime _passWheelUntil;
    private EngineStatus _liveEngineStatus;
    private (int Width, int Height, int BodyShift) _capturedExtent;
    private StampWindow? _stampWindow;

    /// <summary>The stamped start and stop lines (for the UI tests).</summary>
    internal CaptureMarks Marks => _captureMarks;

    /// <summary>The stamp waiting for a click on the page (for the UI tests).</summary>
    internal StampKind? ArmedStamp => _armedStamp;

    private void OnMarkStartClick(object sender, RoutedEventArgs e) => ToggleStamp(StampKind.Start);

    private void OnMarkStopClick(object sender, RoutedEventArgs e) => ToggleStamp(StampKind.Stop);

    private void OnMarkStartRightClick(object sender, MouseButtonEventArgs e) => RemoveStamp(StampKind.Start, e);

    private void OnMarkStopRightClick(object sender, MouseButtonEventArgs e) => RemoveStamp(StampKind.Stop, e);

    private void ToggleStamp(StampKind kind)
    {
        _armedStamp = _mode == OverlayMode.Live && _armedStamp != kind ? kind : null;
        _stampMouse = null;
        UpdateStamps();
        FocusOverlay(); // Esc puts the stamp down again
        Log.Info($"Stamp button {kind}: picked {_armedStamp?.ToString() ?? "none"}.");
    }

    private void RemoveStamp(StampKind kind, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SetMark(kind, null);
    }

    private void SetMark(StampKind kind, int? line)
    {
        _armedStamp = null;
        _captureMarks = kind == StampKind.Start ? _captureMarks with { Start = line } : _captureMarks with { Stop = line };
        Log.Info($"Capture marks: start {_captureMarks.Start?.ToString() ?? "-"}, stop {_captureMarks.Stop?.ToString() ?? "-"}.");
        ShowMarkedSize();
        ShowPreviewWithMarks();
        UpdateStamps();
    }

    /// <summary>A click on the page with a stamp picked: it goes on exactly that line.</summary>
    private void PlaceStamp(Point at)
    {
        if (_mode != OverlayMode.Live || _armedStamp is not { } kind || _viewFrame is null || _liveEngineStatus == EngineStatus.Scrolling)
        {
            return;
        }

        if (_engine?.HasScrolled == true && _liveEngineStatus == EngineStatus.NeedsAttention)
        {
            // What is on screen isn't connected to the capture, so its position isn't known.
            ShowLiveStatus("This spot isn't captured yet: scroll back a little first.");
            LayoutChrome();
            return;
        }

        bool vertical = _liveAxis == StitchAxis.Vertical;
        int length = vertical ? _selection.Height : _selection.Width;
        int line = _viewOffset + Math.Clamp((int)Math.Round((vertical ? at.Y : at.X) * _scale), 0, length);
        int? other = kind == StampKind.Start ? _captureMarks.Stop : _captureMarks.Start;
        if (other is { } mark && Math.Abs(mark - line) < MinMarkedLength)
        {
            ShowLiveStatus("Start and Stop are on the same line: place them further apart.");
            LayoutChrome();
            return;
        }

        SetMark(kind, line);
        _startSpot = kind == StampKind.Start && _engine?.HasScrolled == false
            ? ((int)Math.Round(at.X * _scale), (int)Math.Round(at.Y * _scale))
            : null;
        if (kind == StampKind.Stop)
        {
            StopCapturing(); // locks scrolling: the marked part is ready to edit and save
            SyncDirectionButtons();
            UpdateLiveButtons();
        }
    }

    /// <summary>
    /// The page went sideways (or up and down) first, so the capture now goes that way: a Start placed before that
    /// stays on the spot that was clicked, now as a line across the new direction.
    /// </summary>
    private void KeepStampsOnNewAxis((int X, int Y)? spot, StampKind? armed)
    {
        if (_mode != OverlayMode.Live)
        {
            return;
        }

        if (spot is { } clicked)
        {
            SetMark(StampKind.Start, _liveAxis == StitchAxis.Vertical ? clicked.Y : clicked.X);
            _startSpot = clicked;
        }

        _armedStamp = armed;
        UpdateStamps();
    }

    private void ClearCaptureMarks()
    {
        _startSpot = null;
        _captureMarks = default;
        _armedStamp = null;
        _stampMouse = null;
        _liveEngineStatus = EngineStatus.Starting;
        _capturedExtent = default;
    }

    private void TrackMarks(EngineSnapshot snapshot)
    {
        _liveEngineStatus = snapshot.Status;
        _capturedExtent = (snapshot.Width, snapshot.Height, snapshot.PreviewAt.BodyShift);
        ShowMarkedSize();
    }

    /// <summary>The size of the result: all that was captured, or the marked part of it.</summary>
    private void ShowMarkedSize()
    {
        var (width, height, shift) = _capturedExtent;
        bool vertical = _liveAxis == StitchAxis.Vertical;
        var (from, to) = _captureMarks.Within(shift, vertical ? height : width);
        LiveSize.Text = $"{(vertical ? width : to - from):N0} × {(vertical ? to - from : height):N0} px";
    }

    /// <summary>Shows the buttons, and the line under the mouse while a stamp is being placed, as things are now.</summary>
    private void UpdateStamps()
    {
        bool unlocked = _mode == OverlayMode.Live && !_livePaused;
        if (!unlocked)
        {
            _armedStamp = null;
        }

        StampButtons.Visibility = Show(unlocked);
        MarkStopButton.IsEnabled = _engine?.HasScrolled == true;
        SyncStampButton(MarkStartButton, MarkStartText, StampKind.Start, _captureMarks.Start);
        SyncStampButton(MarkStopButton, MarkStopText, StampKind.Stop, _captureMarks.Stop);

        bool moving = _liveEngineStatus == EngineStatus.Scrolling;
        if (_armedStamp is null)
        {
            _stampWindow?.HideStamps();
            return;
        }

        var window = _stampWindow ??= CreateStampWindow();
        bool vertical = _liveAxis == StitchAxis.Vertical;

        // Turning the wheel with a stamp in hand scrolls the page: the window lets go of the mouse until it is still.
        bool catching = !moving && DateTime.UtcNow >= _passWheelUntil;
        double? at = catching && _stampMouse is { } mouse ? (vertical ? mouse.Y : mouse.X) : null;
        window.Layer.Update(new StampLayer.State(_armedStamp.Value, at, vertical, catching));
        if (!window.ShowOver(ToScreen(_selection), catching, _hwnd))
        {
            _armedStamp = null;
            ShowLiveStatus("Start and Stop aren't available on this version of Windows.");
        }
    }

    private StampWindow CreateStampWindow()
    {
        var window = new StampWindow();
        System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(window).Handle)?.AddHook(OnWindowMessage); // the tilt wheel
        window.MouseMove += (_, e) => TrackStampMouse(e.GetPosition(window));
        window.MouseLeave += (_, _) => TrackStampMouse(null);
        window.MouseLeftButtonDown += (_, e) => PlaceStamp(e.GetPosition(window));
        window.MouseRightButtonDown += (_, _) => PutStampDown();
        window.MouseWheel += OnStampWheel;
        return window;
    }

    private void SyncStampButton(System.Windows.Controls.Primitives.ToggleButton button, System.Windows.Controls.TextBlock label, StampKind kind, int? line)
    {
        string name = kind == StampKind.Start ? "Start" : "Stop";
        string where = kind == StampKind.Start ? "begin" : "end";
        bool picked = _armedStamp == kind;
        button.IsChecked = picked;
        label.Text = line is null ? name : name + " ✓";
        button.ToolTip = picked
            ? $"Click the page where the screenshot should {where} (Esc: put it down)"
            : line is null
                ? $"{name} stamp: click here, then the line on the page where the screenshot should {where}"
                : $"{name} is stamped. Click to place it again, right-click to remove it";
    }

    private void TrackStampMouse(Point? mouse)
    {
        _stampMouse = mouse;
        UpdateStamps();
    }

    /// <summary>Puts a picked stamp down without placing it. Returns false when none is picked.</summary>
    private bool PutStampDown()
    {
        if (_armedStamp is null)
        {
            return false;
        }

        _armedStamp = null;
        UpdateStamps();
        return true;
    }

    private void OnStampWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        (int notch, _wheel) = _wheel.Add(e.Delta);
        if (notch == 0)
        {
            return;
        }

        _passWheelUntil = DateTime.UtcNow + WheelPassThrough;
        UpdateStamps(); // the app must be the window under the mouse before it is asked to scroll
        bool sideways = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        HandleWheel(
            sideways
                ? (notch > 0 ? ScrollDirection.Left : ScrollDirection.Right)
                : (notch > 0 ? ScrollDirection.Up : ScrollDirection.Down),
            plainWheel: !sideways);
    }

    private void CloseStamps()
    {
        _stampWindow?.Close();
        _stampWindow = null;
    }

    /// <summary>The stamps in the live preview.</summary>
    private void DrawMarkedRange(DrawingContext dc, BitmapSource picture, PreviewPlacement at)
    {
        if (_captureMarks.IsEmpty)
        {
            return;
        }

        bool vertical = _liveAxis == StitchAxis.Vertical;
        double length = vertical ? picture.PixelHeight : picture.PixelWidth;
        double cross = vertical ? picture.PixelWidth : picture.PixelHeight;
        double Place(int output) => (output - at.Start) * at.Scale;
        foreach (var (kind, mark) in new[] { (StampKind.Start, _captureMarks.Start), (StampKind.Stop, _captureMarks.Stop) })
        {
            if (mark is not { } line)
            {
                continue;
            }

            double spot = Place(line + at.BodyShift);
            if (spot >= 0 && spot <= length)
            {
                StampLayer.Draw(dc, kind, spot, cross, length, vertical, fontSize: Math.Clamp(cross / 14, 8, 24));
            }
        }
    }
}
