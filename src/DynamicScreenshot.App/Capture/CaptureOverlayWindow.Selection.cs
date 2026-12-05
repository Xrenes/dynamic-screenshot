using System.Windows;
using System.Windows.Input;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Picking a window/panel, drawing, moving and resizing the selection, and routing presses to the drawing tools.
/// Like Lightshot, the area stays adjustable the whole time: its edges resize it even while a tool is picked.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const double DragThreshold = 4;
    private const double HandleHitRadius = 9;
    private const int MinSelectionSize = 4;

    private Point _pressPoint;
    private PixelRect _pressSelection;
    private (int X, int Y) _anchor;
    private SelectionHandle _activeHandle;
    private IReadOnlyList<WindowCandidate> _candidates = [];
    private int _candidateLevel;
    private PixelRect? _hoverArea;
    private bool _releasingCapture;

    /// <summary>The selected area, in this monitor's pixels (for the UI tests).</summary>
    internal PixelRect SelectedArea => _selection;

    private enum SelectionHandle
    {
        None,
        Inside,
        TopLeft,
        Top,
        TopRight,
        Right,
        BottomRight,
        Bottom,
        BottomLeft,
        Left,
    }

    internal void ResetToHover()
    {
        if (_mode is OverlayMode.Live or OverlayMode.Finishing)
        {
            return;
        }

        DropTool();
        _mode = OverlayMode.Hover;
        _selection = default;
        _hoverArea = null;
        _candidates = [];
        Cursor = Cursors.Cross;
        SetVeilHole(null);
        HoverFrame.Visibility = Visibility.Collapsed;
        HoverLabel.Visibility = Visibility.Collapsed;
        LayoutChrome();
    }

    private void HookSelectionEvents()
    {
        Root.MouseLeftButtonDown += OnRootMouseDown;
        Root.MouseMove += OnRootMouseMove;
        Root.MouseLeftButtonUp += OnRootMouseUp;
        Root.MouseRightButtonUp += OnRootRightClick;
        Root.MouseWheel += OnRootWheel;
        Root.LostMouseCapture += (_, _) =>
        {
            if (!_releasingCapture)
            {
                CancelPointerGesture(); // the press ended somewhere we never heard about
            }
        };

        // Clicks, right-clicks and wheel turns on the bars belong to the bars, never to the area behind them.
        foreach (var bar in new FrameworkElement[] { ToolPanel, ActionPanel, OptionsCard, Hud })
        {
            bar.MouseLeftButtonDown += (_, e) => e.Handled = true;
            bar.MouseRightButtonUp += (_, e) => e.Handled = true;
        }

        foreach (var bar in new FrameworkElement[] { ToolPanel, ActionPanel, OptionsCard, DirectionPanel, OutputCard })
        {
            bar.MouseWheel += (_, e) => e.Handled = true;
        }
    }

    private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_mode is OverlayMode.Live or OverlayMode.Finishing)
        {
            return;
        }

        HideSizePreview(); // the size sample at the mouse makes way for the drawing
        if (TryBeginTextGrab(e))
        {
            return;
        }

        CloseOptions(); // a click anywhere else closes the option panel (the tool stays)
        CloseOutputPanel();
        var position = e.GetPosition(this);
        var handle = _mode == OverlayMode.Selected ? HitHandle(position) : SelectionHandle.None;
        var action = OverlayInput.ForPress(InputState, SpotFor(handle));
        e.Handled = true;
        if (IsLiveSuspended && action is not (PressAction.Draw or PressAction.FinishText))
        {
            return; // mid-capture the area stays put: only drawing works on it
        }
        switch (action)
        {
            case PressAction.FinishText:
                CommitTextEditing();
                return;
            case PressAction.Ignore:
                return;
            case PressAction.Draw:
                BeginGesture(e);
                return;
        }

        _pressPoint = position;
        _pressSelection = _selection;
        _anchor = ToPixel(position);
        switch (action)
        {
            case PressAction.MoveSelection:
                _mode = OverlayMode.Moving;
                break;
            case PressAction.ResizeSelection:
                _mode = OverlayMode.Resizing;
                _activeHandle = handle;
                UpdateLoupe(position); // the magnifier shows the grabbed corner or edge at once
                break;
            default:
                if (_mode == OverlayMode.Selected)
                {
                    UpdateHover(position); // a plain click outside may pick another window
                }

                _mode = OverlayMode.PendingClick;
                break;
        }

        Root.CaptureMouse();
        LayoutChrome();
    }

    private static SelectionSpot SpotFor(SelectionHandle handle) => handle switch
    {
        SelectionHandle.None => SelectionSpot.Outside,
        SelectionHandle.Inside => SelectionSpot.Inside,
        _ => SelectionSpot.Edge,
    };

    private void OnRootMouseMove(object sender, MouseEventArgs e)
    {
        if (TryMoveTextGrab(e))
        {
            return;
        }

        if (IsPressGesture(_mode) && e.LeftButton != MouseButtonState.Pressed)
        {
            CancelPointerGesture(); // the button was released without us hearing about it
            return;
        }

        var position = e.GetPosition(this);
        FollowWithSizePreview(position);
        switch (_mode)
        {
            case OverlayMode.Hover:
                UpdateHover(position);
                break;
            case OverlayMode.PendingClick when (position - _pressPoint).Length > DragThreshold:
                BeginDrawing();
                UpdateDrawing(position);
                break;
            case OverlayMode.Drawing:
                UpdateDrawing(position); // no magnifier while a new area is drawn: only while adjusting one
                break;
            case OverlayMode.Moving:
                MoveSelection(position);
                break;
            case OverlayMode.Resizing:
                ResizeSelection(position);
                UpdateLoupe(position);
                break;
            case OverlayMode.Annotating:
                _tool?.OnPointerMove(ImagePoint(e), e);
                break;
            case OverlayMode.Selected:
                UpdateSelectedCursor(position, e);
                break;
        }
    }

    /// <summary>Resize arrows on the edges; inside, the tool's own cursor (or the move cursor without a tool).</summary>
    private void UpdateSelectedCursor(Point position, MouseEventArgs e)
    {
        var handle = HitHandle(position);
        if (_tool is null || handle != SelectionHandle.Inside)
        {
            Cursor = _tool is not null && handle == SelectionHandle.None ? Cursors.Arrow : CursorFor(handle);
            return;
        }

        Cursor = _tool.Cursor;
        _tool.OnPointerMove(ImagePoint(e), e); // Select shows its own cursor over marks and their handles
    }

    private void OnRootMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (TryEndTextGrab())
        {
            return;
        }

        var mode = _mode;
        HideLoupe();
        if (mode == OverlayMode.Annotating)
        {
            _mode = OverlayMode.Selected;
        }

        ReleaseRootCapture();
        switch (mode)
        {
            case OverlayMode.Annotating:
                _tool?.OnPointerUp(ImagePoint(e), e);
                LayoutChrome();
                break;
            case OverlayMode.PendingClick:
                SelectHoveredCandidate();
                break;
            case OverlayMode.Drawing:
                FinishNewSelection();
                break;
            case OverlayMode.Moving or OverlayMode.Resizing:
                EnterSelected();
                break;
        }
    }

    private static bool IsPressGesture(OverlayMode mode) =>
        mode is OverlayMode.PendingClick or OverlayMode.Drawing or OverlayMode.Moving or OverlayMode.Resizing or OverlayMode.Annotating;

    /// <summary>
    /// The mouse button was let go where this window never heard about it (the capture was taken away, or another
    /// window got the focus mid-drag). The press ends cleanly instead of leaving the area following the mouse: a move
    /// or resize keeps the area where it got to, a new area is kept if it is big enough (otherwise the previous one
    /// comes back), and an unfinished mark is dropped.
    /// </summary>
    private void CancelPointerGesture()
    {
        HideLoupe();
        var mode = _mode;
        if (!IsPressGesture(mode))
        {
            return;
        }

        if (mode == OverlayMode.Annotating)
        {
            _mode = OverlayMode.Selected;
            ShowPreview(null);
        }

        ReleaseRootCapture();
        switch (mode)
        {
            case OverlayMode.Moving or OverlayMode.Resizing:
                EnterSelected();
                break;
            case OverlayMode.Drawing:
                FinishNewSelection();
                break;
            case OverlayMode.PendingClick:
                RestorePressSelection();
                break;
            default:
                LayoutChrome();
                break;
        }
    }

    /// <summary>Lets go of the mouse on purpose (not a lost capture).</summary>
    private void ReleaseRootCapture()
    {
        if (!Root.IsMouseCaptured)
        {
            return;
        }

        _releasingCapture = true;
        try
        {
            Root.ReleaseMouseCapture();
        }
        finally
        {
            _releasingCapture = false;
        }
    }

    /// <summary>A dragged-out area is kept if it is big enough; a slip of a few pixels brings the previous area back.</summary>
    private void FinishNewSelection()
    {
        if (_selection.Width >= MinSelectionSize && _selection.Height >= MinSelectionSize)
        {
            EnterSelected();
        }
        else
        {
            RestorePressSelection();
        }
    }

    private void RestorePressSelection()
    {
        if (_pressSelection.IsEmpty)
        {
            ResetToHover();
            return;
        }

        _selection = _pressSelection;
        EnterSelected();
    }

    /// <summary>Right-click puts a picked tool down; without one it lets go of the area (and, with no area, closes).</summary>
    private void OnRootRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_mode == OverlayMode.Selected && _tool is not null)
        {
            DropTool();
        }
        else if (_mode == OverlayMode.Selected)
        {
            ResetToHover();
            UpdateHover(e.GetPosition(this));
        }
        else if (_mode == OverlayMode.Hover)
        {
            _coordinator.Cancel();
        }

        e.Handled = true;
    }

    /// <summary>
    /// Mouse wheel. With an area selected (scrolling locked) a turn sizes what you draw with: the tool, the text being
    /// typed, or the mark picked with Select (see <see cref="ResizeWithWheel"/>). During a scrolling capture, a turn
    /// outside the area scrolls the page one step (Shift = sideways); it never starts a capture by itself (the lock
    /// does). While hovering, switches between an inner panel and its whole window.
    /// </summary>
    private void OnRootWheel(object sender, MouseWheelEventArgs e)
    {
        if (_mode is OverlayMode.Selected or OverlayMode.Annotating or OverlayMode.Live && e.Delta != 0)
        {
            e.Handled = true;
            (int notch, _wheel) = _wheel.Add(e.Delta);
            if (notch == 0)
            {
                return; // part of a notch (high-resolution wheel or touchpad): wait for the rest
            }

            if (_mode != OverlayMode.Live)
            {
                ResizeWithWheel(notch, e.GetPosition(this));
                if (_mode == OverlayMode.Annotating && _tool is { Kind: not EditorTool.Select } tool)
                {
                    tool.OnPointerMove(ImagePoint(e), e); // the mark being drawn takes the new size at once
                }

                return;
            }

            bool sideways = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            var requested = sideways
                ? (notch < 0 ? ScrollDirection.Right : ScrollDirection.Left)
                : (notch < 0 ? ScrollDirection.Down : ScrollDirection.Up);
            HandleWheel(requested, plainWheel: !sideways);
            return;
        }

        if (_mode != OverlayMode.Hover || _candidates.Count < 2)
        {
            return;
        }

        _candidateLevel = Math.Clamp(_candidateLevel + (e.Delta > 0 ? 1 : -1), 0, _candidates.Count - 1);
        ShowHoverCandidate();
        e.Handled = true;
    }

    private void UpdateHover(Point position)
    {
        var (x, y) = ToPixel(position);
        var candidates = _locator.CandidatesAt(Monitor.Bounds.X + x, Monitor.Bounds.Y + y);
        if (!SameCandidates(candidates, _candidates))
        {
            _candidates = candidates;
            _candidateLevel = 0;
        }

        ShowHoverCandidate();
    }

    private void ShowHoverCandidate()
    {
        var area = _candidates.Count == 0
            ? default
            : ToLocal(_candidates[Math.Clamp(_candidateLevel, 0, _candidates.Count - 1)].Bounds).Intersect(MonitorArea);
        if (area.IsEmpty)
        {
            _hoverArea = null;
            HoverFrame.Visibility = Visibility.Collapsed;
            HoverLabel.Visibility = Visibility.Collapsed;
            SetVeilHole(null);
            LayoutHint();
            return;
        }

        var candidate = _candidates[Math.Clamp(_candidateLevel, 0, _candidates.Count - 1)];
        _hoverArea = area;
        SetVeilHole(area);
        var dip = ToDip(area);
        PlaceRect(HoverFrame, new Rect(dip.X + 1, dip.Y + 1, Math.Max(0, dip.Width - 2), Math.Max(0, dip.Height - 2)));
        HoverFrame.Visibility = Visibility.Visible;

        string title = string.IsNullOrWhiteSpace(candidate.Title) ? "Window" : candidate.Title;
        HoverTitle.Text = candidate.IsTopLevel ? title : $"{title} — content area";
        HoverSize.Text = $"{area.Width} × {area.Height}";
        HoverLabel.Visibility = Visibility.Visible;
        HoverLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double labelTop = dip.Y - HoverLabel.DesiredSize.Height - 6 >= 4 ? dip.Y - HoverLabel.DesiredSize.Height - 6 : dip.Y + 8;
        PlaceAt(HoverLabel, Math.Max(4, dip.X + 2), labelTop);
        LayoutHint();
    }

    private void SelectHoveredCandidate()
    {
        if (_hoverArea is { IsEmpty: false } area)
        {
            _selection = area;
            EnterSelected();
            return;
        }

        if (!_pressSelection.IsEmpty)
        {
            _selection = _pressSelection; // clicked empty space: keep the existing selection
            EnterSelected();
        }
        else
        {
            ResetToHover();
        }
    }

    private void BeginDrawing()
    {
        _mode = OverlayMode.Drawing;
        Cursor = Cursors.Cross;
        HoverFrame.Visibility = Visibility.Collapsed;
        HoverLabel.Visibility = Visibility.Collapsed;
        _coordinator.OnSelectionStarted(this);
    }

    private void UpdateDrawing(Point position)
    {
        var (x, y) = ToPixel(position);
        _selection = PixelRect.FromCorners(_anchor.X, _anchor.Y, x, y);
        SetVeilHole(_selection);
        LayoutChrome();
    }

    private void MoveSelection(Point position)
    {
        int dx = (int)Math.Round((position.X - _pressPoint.X) * _scale);
        int dy = (int)Math.Round((position.Y - _pressPoint.Y) * _scale);
        int x = Math.Clamp(_pressSelection.X + dx, 0, _snapshot.Width - _pressSelection.Width);
        int y = Math.Clamp(_pressSelection.Y + dy, 0, _snapshot.Height - _pressSelection.Height);
        _selection = _pressSelection with { X = x, Y = y };
        SetVeilHole(_selection);
        LayoutChrome();
    }

    private void ResizeSelection(Point position)
    {
        var (x, y) = ToPixel(position);
        var start = _pressSelection;
        int left = start.X, top = start.Y, right = start.Right, bottom = start.Bottom;
        switch (_activeHandle)
        {
            case SelectionHandle.TopLeft: left = x; top = y; break;
            case SelectionHandle.Top: top = y; break;
            case SelectionHandle.TopRight: right = x; top = y; break;
            case SelectionHandle.Right: right = x; break;
            case SelectionHandle.BottomRight: right = x; bottom = y; break;
            case SelectionHandle.Bottom: bottom = y; break;
            case SelectionHandle.BottomLeft: left = x; bottom = y; break;
            case SelectionHandle.Left: left = x; break;
        }

        var resized = PixelRect.FromCorners(left, top, right, bottom).Intersect(MonitorArea);
        if (resized.Width < 1 || resized.Height < 1)
        {
            return;
        }

        _selection = resized;
        SetVeilHole(_selection);
        LayoutChrome();
    }

    private void NudgeSelection(Key key, int step)
    {
        int dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
        int dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
        _selection = _selection with
        {
            X = Math.Clamp(_selection.X + dx, 0, _snapshot.Width - _selection.Width),
            Y = Math.Clamp(_selection.Y + dy, 0, _snapshot.Height - _selection.Height),
        };
        SetVeilHole(_selection);
        LayoutChrome();
    }

    private void EnterSelected()
    {
        _mode = OverlayMode.Selected;
        HoverFrame.Visibility = Visibility.Collapsed;
        HoverLabel.Visibility = Visibility.Collapsed;
        SetVeilHole(_selection);
        _coordinator.OnSelectionStarted(this);
        LayoutChrome();
    }

    private SelectionHandle HitHandle(Point position)
    {
        if (_selection.IsEmpty)
        {
            return SelectionHandle.None;
        }

        var area = ToDip(_selection);
        bool nearLeft = Math.Abs(position.X - area.Left) <= HandleHitRadius;
        bool nearRight = Math.Abs(position.X - area.Right) <= HandleHitRadius;
        bool nearTop = Math.Abs(position.Y - area.Top) <= HandleHitRadius;
        bool nearBottom = Math.Abs(position.Y - area.Bottom) <= HandleHitRadius;
        bool withinX = position.X >= area.Left - HandleHitRadius && position.X <= area.Right + HandleHitRadius;
        bool withinY = position.Y >= area.Top - HandleHitRadius && position.Y <= area.Bottom + HandleHitRadius;

        if (nearLeft && nearTop) return SelectionHandle.TopLeft;
        if (nearRight && nearTop) return SelectionHandle.TopRight;
        if (nearLeft && nearBottom) return SelectionHandle.BottomLeft;
        if (nearRight && nearBottom) return SelectionHandle.BottomRight;
        if (nearTop && withinX) return SelectionHandle.Top;
        if (nearBottom && withinX) return SelectionHandle.Bottom;
        if (nearLeft && withinY) return SelectionHandle.Left;
        if (nearRight && withinY) return SelectionHandle.Right;
        return area.Contains(position) ? SelectionHandle.Inside : SelectionHandle.None;
    }

    private static Cursor CursorFor(SelectionHandle handle) => handle switch
    {
        SelectionHandle.TopLeft or SelectionHandle.BottomRight => Cursors.SizeNWSE,
        SelectionHandle.TopRight or SelectionHandle.BottomLeft => Cursors.SizeNESW,
        SelectionHandle.Top or SelectionHandle.Bottom => Cursors.SizeNS,
        SelectionHandle.Left or SelectionHandle.Right => Cursors.SizeWE,
        SelectionHandle.Inside => Cursors.SizeAll,
        _ => Cursors.Cross,
    };

    private static bool SameCandidates(IReadOnlyList<WindowCandidate> a, IReadOnlyList<WindowCandidate> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => pair.First.Handle == pair.Second.Handle && pair.First.Bounds == pair.Second.Bounds);
}
