using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>Positions the selection frame, handles, labels, extension tabs, controls and live preview.</summary>
public partial class CaptureOverlayWindow
{
    private const double TabGap = 7;
    private const double HudGap = 12;
    private const double EdgeMargin = 8;
    private const double HandleSize = 9;
    private const double PreviewWidth = 220;
    private const double InsetPreviewWidth = 170;

    private readonly List<Border> _handles = [];

    /// <summary>Controls that had to be placed over the selection; they stay visible during live capture.</summary>
    private readonly List<Rect> _insideChrome = [];

    private string _appliedRegionKey = string.Empty;

    private void CreateHandles()
    {
        for (int i = 0; i < 8; i++)
        {
            var handle = new Border
            {
                Width = HandleSize,
                Height = HandleSize,
                CornerRadius = new CornerRadius(HandleSize / 2),
                Background = Brushes.White,
                BorderBrush = (Brush)FindResource("Brush.Accent"),
                BorderThickness = new Thickness(2),
            };
            _handles.Add(handle);
            HandleLayer.Children.Add(handle);
        }
    }

    private void LayoutChrome()
    {
        if (!IsLoaded)
        {
            return;
        }

        bool live = _mode is OverlayMode.Live or OverlayMode.Finishing;
        bool adjusting = _mode is OverlayMode.Selected or OverlayMode.Moving or OverlayMode.Resizing;
        bool hasSelection = !_selection.IsEmpty && (adjusting || live || _mode == OverlayMode.Drawing);

        LayoutHint();
        SelectionFrame.Visibility = Show(hasSelection);
        SizeLabel.Visibility = Show(hasSelection && !live);
        HandleLayer.Visibility = Show(adjusting);
        Hud.Visibility = Show(_mode == OverlayMode.Selected || live);
        PreviewCard.Visibility = Show(live);
        _insideChrome.Clear();

        if (!hasSelection)
        {
            HideTabs();
            return;
        }

        var area = ToDip(_selection);
        var bounds = new Rect(0, 0, _snapshot.Width / _scale, _snapshot.Height / _scale);
        PlaceRect(SelectionFrame, new Rect(area.X - 1.5, area.Y - 1.5, area.Width + 3, area.Height + 3));
        LayoutHandles(area);
        LayoutSizeLabel(area);
        var downTab = LayoutTabs(area, bounds, live);
        if (Hud.Visibility == Visibility.Visible)
        {
            LayoutHud(area, bounds, downTab);
        }

        if (live)
        {
            LayoutPreview(area, bounds);
            ApplyLiveRegionIfChanged();
        }
    }

    private void LayoutHint()
    {
        HintPill.Visibility = Show(_mode is OverlayMode.Hover or OverlayMode.PendingClick or OverlayMode.Selected);
        if (HintPill.Visibility != Visibility.Visible)
        {
            return;
        }

        HintText.Text = _mode == OverlayMode.Selected
            ? "Enter to capture  ·  ↓ ↑ ← → or the mouse wheel to scroll-capture that way (Shift + wheel: sideways)  ·  Middle-click and move to auto-scroll  ·  Ctrl + arrows to move"
            : _candidates.Count > 1
                ? "Click to capture  ·  Scroll to switch between the content area and the whole window  ·  Drag to select  ·  Esc to cancel"
                : "Drag to select an area  ·  Click a window or panel  ·  Esc to cancel";
        HintPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double screenHeight = _snapshot.Height / _scale;
        bool selectionAtTop = _mode == OverlayMode.Selected && ToDip(_selection).Top < HintPill.DesiredSize.Height + 40;
        double top = selectionAtTop ? screenHeight - HintPill.DesiredSize.Height - 22 : 22;
        PlaceAt(HintPill, ((_snapshot.Width / _scale) - HintPill.DesiredSize.Width) / 2, top);
    }

    private void LayoutHandles(Rect area)
    {
        var points = new[]
        {
            area.TopLeft, new Point(area.X + (area.Width / 2), area.Y), area.TopRight,
            new Point(area.Right, area.Y + (area.Height / 2)), area.BottomRight,
            new Point(area.X + (area.Width / 2), area.Bottom), area.BottomLeft,
            new Point(area.X, area.Y + (area.Height / 2)),
        };
        for (int i = 0; i < _handles.Count; i++)
        {
            PlaceAt(_handles[i], points[i].X - (HandleSize / 2), points[i].Y - (HandleSize / 2));
        }
    }

    private void LayoutSizeLabel(Rect area)
    {
        SizeText.Text = $"{_selection.Width} × {_selection.Height}";
        SizeLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double height = SizeLabel.DesiredSize.Height;
        double top = area.Y - height - 8 >= 4 ? area.Y - height - 8 : area.Y + 8;
        PlaceAt(SizeLabel, Math.Max(4, area.X), top);
    }

    /// <summary>Places the extension tabs; returns the bottom tab's rectangle (or Rect.Empty).</summary>
    private Rect LayoutTabs(Rect area, Rect bounds, bool live)
    {
        bool selected = _mode == OverlayMode.Selected;
        bool vertical = selected || (live && _liveAxis == StitchAxis.Vertical);
        bool horizontal = selected || (live && _liveAxis == StitchAxis.Horizontal);
        double cx = area.X + (area.Width / 2);
        double cy = area.Y + (area.Height / 2);

        PlaceTab(TabUp, vertical, new Point(cx - (TabUp.Width / 2), area.Y - TabGap - TabUp.Height), new Point(cx - (TabUp.Width / 2), area.Y + TabGap), bounds);
        var down = PlaceTab(TabDown, vertical, new Point(cx - (TabDown.Width / 2), area.Bottom + TabGap), new Point(cx - (TabDown.Width / 2), area.Bottom - TabGap - TabDown.Height), bounds);
        PlaceTab(TabLeft, horizontal, new Point(area.X - TabGap - TabLeft.Width, cy - (TabLeft.Height / 2)), new Point(area.X + TabGap, cy - (TabLeft.Height / 2)), bounds);
        PlaceTab(TabRight, horizontal, new Point(area.Right + TabGap, cy - (TabRight.Height / 2)), new Point(area.Right - TabGap - TabRight.Width, cy - (TabRight.Height / 2)), bounds);
        return down;
    }

    private Rect PlaceTab(Border tab, bool visible, Point outside, Point inside, Rect bounds)
    {
        tab.Visibility = Show(visible);
        if (!visible)
        {
            return Rect.Empty;
        }

        var rect = new Rect(outside, new Size(tab.Width, tab.Height));
        if (!Fits(rect, bounds))
        {
            rect = new Rect(inside, rect.Size);
            _insideChrome.Add(rect);
        }

        PlaceAt(tab, rect.X, rect.Y);
        return rect;
    }

    private void HideTabs()
    {
        foreach (var tab in new[] { TabUp, TabDown, TabLeft, TabRight })
        {
            tab.Visibility = Visibility.Collapsed;
        }
    }

    private void LayoutHud(Rect area, Rect bounds, Rect downTab)
    {
        Hud.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = Hud.DesiredSize;
        double x = Math.Clamp(area.X + (area.Width / 2) - (size.Width / 2), EdgeMargin, Math.Max(EdgeMargin, bounds.Width - size.Width - EdgeMargin));
        bool tabOutsideBelow = !downTab.IsEmpty && downTab.Top >= area.Bottom;
        double below = (tabOutsideBelow ? downTab.Bottom : area.Bottom) + HudGap;
        double above = area.Y - (TabUp.Visibility == Visibility.Visible ? TabUp.Height + TabGap : 0) - HudGap - size.Height;

        Rect rect;
        if (below + size.Height <= bounds.Height - EdgeMargin)
        {
            rect = new Rect(x, below, size.Width, size.Height);
        }
        else if (above >= EdgeMargin)
        {
            rect = new Rect(x, above, size.Width, size.Height);
        }
        else
        {
            // No room outside: float inside the bottom of the selection (kept visible over live content).
            double bottomLimit = !downTab.IsEmpty && !tabOutsideBelow ? downTab.Top : area.Bottom;
            rect = new Rect(x, bottomLimit - HudGap - size.Height, size.Width, size.Height);
            _insideChrome.Add(rect);
        }

        PlaceAt(Hud, rect.X, rect.Y);
    }

    private void LayoutPreview(Rect area, Rect bounds)
    {
        Rect rect;
        if (_liveAxis == StitchAxis.Vertical)
        {
            double right = bounds.Width - area.Right - (2 * EdgeMargin) - 8;
            double left = area.X - (2 * EdgeMargin) - 8;
            double height = Math.Min(Math.Max(area.Height, 240), Math.Min(560, bounds.Height - (2 * EdgeMargin)));
            double top = Math.Clamp(area.Y, EdgeMargin, Math.Max(EdgeMargin, bounds.Height - height - EdgeMargin));
            if (Math.Max(right, left) >= PreviewWidth)
            {
                double x = right >= left ? area.Right + 16 : area.X - 16 - PreviewWidth;
                rect = new Rect(x, top, PreviewWidth, height);
            }
            else
            {
                height = Math.Min(area.Height * 0.55, 380);
                rect = new Rect(area.Right - 12 - InsetPreviewWidth, area.Y + 12, InsetPreviewWidth, height);
                _insideChrome.Add(rect);
            }
        }
        else
        {
            double below = bounds.Height - area.Bottom - (2 * EdgeMargin) - 60;
            double above = area.Y - (2 * EdgeMargin);
            double width = Math.Min(Math.Max(area.Width, 320), bounds.Width - (2 * EdgeMargin));
            double left = Math.Clamp(area.X, EdgeMargin, Math.Max(EdgeMargin, bounds.Width - width - EdgeMargin));
            const double PreviewHeight = 150;
            if (above >= PreviewHeight)
            {
                rect = new Rect(left, area.Y - 16 - PreviewHeight, width, PreviewHeight);
            }
            else if (below >= PreviewHeight)
            {
                rect = new Rect(left, area.Bottom + 70, width, PreviewHeight);
            }
            else
            {
                rect = new Rect(area.X + 12, area.Y + 12, Math.Min(area.Width - 24, 420), 120);
                _insideChrome.Add(rect);
            }
        }

        PreviewCard.Width = rect.Width;
        PreviewCard.Height = rect.Height;
        PlaceAt(PreviewCard, rect.X, rect.Y);
    }

    private static bool Fits(Rect rect, Rect bounds) =>
        rect.Left >= EdgeMargin / 2 && rect.Top >= EdgeMargin / 2 &&
        rect.Right <= bounds.Width - (EdgeMargin / 2) && rect.Bottom <= bounds.Height - (EdgeMargin / 2);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static void PlaceAt(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
    }

    private static void PlaceRect(FrameworkElement element, Rect rect)
    {
        PlaceAt(element, rect.X, rect.Y);
        element.Width = Math.Max(0, rect.Width);
        element.Height = Math.Max(0, rect.Height);
    }

    /// <summary>During live capture the selection is a real hole in the window, except where controls float over it.</summary>
    private void ApplyLiveRegionIfChanged()
    {
        if (_hwnd == IntPtr.Zero || _mode is not (OverlayMode.Live or OverlayMode.Finishing))
        {
            return;
        }

        var keep = _insideChrome.Select(ToPixels).ToList();
        string key = string.Join(";", keep.Select(r => r.ToString())) + "|" + _selection;
        if (key == _appliedRegionKey)
        {
            return;
        }

        _appliedRegionKey = key;
        WindowRegion.SetHole(_hwnd, _snapshot.Width, _snapshot.Height, _selection, keep, (int)Math.Round(8 * _scale));
    }
}
