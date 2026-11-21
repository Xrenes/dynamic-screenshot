using System.Windows;
using System.Windows.Input;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>Picking a window/panel, drawing, moving and resizing the selection.</summary>
public partial class CaptureOverlayWindow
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
        Root.PreviewMouseDown += OnRootPreviewMouseDown;
        Root.PreviewMouseUp += OnRootPreviewMouseUp;
        Root.LostMouseCapture += (_, _) => EndPan();
        Hud.MouseLeftButtonDown += (_, e) => e.Handled = true;
    }

    private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_mode is OverlayMode.Live or OverlayMode.Finishing)
        {
            return;
        }

        var position = e.GetPosition(this);
        var handle = _mode == OverlayMode.Selected ? HitHandle(position) : SelectionHandle.None;
        if (e.ClickCount == 2 && handle == SelectionHandle.Inside)
        {
            CaptureSelection(copyOnly: false);
            e.Handled = true;
            return;
        }

        _pressPoint = position;
        _pressSelection = _selection;
        _anchor = ToPixel(position);
        switch (handle)
        {
            case SelectionHandle.Inside:
                _mode = OverlayMode.Moving;
                break;
            case SelectionHandle.None:
                if (_mode == OverlayMode.Selected)
                {
                    UpdateHover(position); // a plain click outside may pick another window
                }

                _mode = OverlayMode.PendingClick;
                break;
            default:
                _mode = OverlayMode.Resizing;
                _activeHandle = handle;
                break;
        }

        Root.CaptureMouse();
        e.Handled = true;
    }

    private void OnRootMouseMove(object sender, MouseEventArgs e)
    {
        var position = e.GetPosition(this);
        if (_panAnchor is { } anchor)
        {
            UpdatePan(position, anchor);
            return;
        }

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
                UpdateDrawing(position);
                break;
            case OverlayMode.Moving:
                MoveSelection(position);
                break;
            case OverlayMode.Resizing:
                ResizeSelection(position);
                break;
            case OverlayMode.Selected:
                Cursor = CursorFor(HitHandle(position));
                break;
        }
    }

    private void OnRootMouseUp(object sender, MouseButtonEventArgs e)
    {
        Root.ReleaseMouseCapture();
        switch (_mode)
        {
            case OverlayMode.PendingClick:
                SelectHoveredCandidate();
                break;
            case OverlayMode.Drawing:
                if (_selection.Width >= MinSelectionSize && _selection.Height >= MinSelectionSize)
                {
                    EnterSelected();
                }
                else
                {
                    ResetToHover();
                }

                break;
            case OverlayMode.Moving or OverlayMode.Resizing:
                EnterSelected();
                break;
        }
    }

    private void OnRootRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_mode == OverlayMode.Selected)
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
    /// Mouse wheel: with an area selected (or capturing), scrolls that way (Shift = sideways); while hovering,
    /// switches between an inner panel and its whole window.
    /// </summary>
    private void OnRootWheel(object sender, MouseWheelEventArgs e)
    {
        if (_mode is OverlayMode.Selected or OverlayMode.Live && e.Delta != 0)
        {
            e.Handled = true;
            (int notch, _wheel) = _wheel.Add(e.Delta);
            if (notch == 0)
            {
                return; // part of a notch (high-resolution wheel or touchpad): wait for the rest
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
