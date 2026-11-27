using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Stitching;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Positions the selection frame, handles and size label, the Lightshot-style tool and action bars (with the option
/// panel), and — only while a scrolling capture runs — the scrolling bar and the live preview.
/// </summary>
internal partial class CaptureOverlayWindow
{
    private const double BarGap = 8;
    private const double HudGap = 12;
    private const double EdgeMargin = 8;
    private const double HandleSize = 9;
    private const double ActionBarAllowance = 70; // the action bar plus its gap, kept free under the tool bar
    private const double MinToolColumn = 160;
    private const double PreviewWidth = 220;
    private const double InsetPreviewWidth = 170;
    private static readonly Size Unbounded = new(double.PositiveInfinity, double.PositiveInfinity);

    private readonly List<Border> _handles = [];

    /// <summary>Controls that had to be placed over the selection; they stay visible during live capture.</summary>
    private readonly List<Rect> _insideChrome = [];

    private string _appliedRegionKey = string.Empty;
    private string? _hintOverride;
    private DateTime _hintUntil;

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
        bool adjusting = _mode is OverlayMode.Selected or OverlayMode.Moving or OverlayMode.Resizing or OverlayMode.Annotating;
        bool hasSelection = !_selection.IsEmpty && (adjusting || live || _mode == OverlayMode.Drawing);
        bool bars = hasSelection && _mode is OverlayMode.Selected or OverlayMode.Annotating; // hidden while dragging the area

        LayoutHint();
        SelectionFrame.Visibility = Show(hasSelection);
        SizeLabel.Visibility = Show(hasSelection && !live);
        HandleLayer.Visibility = Show(adjusting);
        ToolPanel.Visibility = Show(bars);
        ActionPanel.Visibility = Show(bars);
        if (!bars)
        {
            CloseOptions();
        }

        Hud.Visibility = Show(live);
        PreviewCard.Visibility = Show(live); // the preview appears only once scrolling has started
        AnnotationLayer.Clip = hasSelection
            ? new RectangleGeometry(new Rect(_selection.X, _selection.Y, _selection.Width, _selection.Height))
            : Geometry.Empty;
        _insideChrome.Clear();

        if (!hasSelection)
        {
            return;
        }

        var area = ToDip(_selection);
        var bounds = new Rect(0, 0, _snapshot.Width / _scale, _snapshot.Height / _scale);
        PlaceRect(SelectionFrame, new Rect(area.X - 1.5, area.Y - 1.5, area.Width + 3, area.Height + 3));
        LayoutHandles(area);
        LayoutSizeLabel(area);
        if (bars)
        {
            LayoutBars(area, bounds);
        }

        if (live)
        {
            LayoutHud(area, bounds);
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

        HintText.Text = HintFor();
        HintPill.Measure(Unbounded);
        double screenHeight = _snapshot.Height / _scale;
        bool selectionAtTop = _mode == OverlayMode.Selected && ToDip(_selection).Top < HintPill.DesiredSize.Height + 40;
        double top = selectionAtTop ? screenHeight - HintPill.DesiredSize.Height - 22 : 22;
        PlaceAt(HintPill, ((_snapshot.Width / _scale) - HintPill.DesiredSize.Width) / 2, top);
    }

    private string HintFor()
    {
        if (_hintOverride is { } note && DateTime.UtcNow < _hintUntil)
        {
            return note;
        }

        if (_mode == OverlayMode.Selected)
        {
            return _toolInfo is { } tool
                ? $"{tool.Name}: draw inside the area  ·  Ctrl + wheel: size  ·  Esc puts the tool down  ·  Wheel or ↓ ↑ ← → scroll-capture"
                : "Pick a tool to draw  ·  Mouse wheel or ↓ ↑ ← → for a scrolling capture  ·  Enter: editor  ·  Ctrl + C: copy  ·  Ctrl + S: save  ·  Esc: close";
        }

        return _candidates.Count > 1
            ? "Click to select  ·  Scroll to switch between the content area and the whole window  ·  Drag to select  ·  Esc to cancel"
            : "Drag to select an area  ·  Click a window or panel  ·  Esc to cancel";
    }

    /// <summary>Shows a short note in the hint pill for a moment (e.g. the new pen size).</summary>
    private void ShowNote(string note, TimeSpan duration)
    {
        _hintOverride = note;
        _hintUntil = DateTime.UtcNow + duration;
        LayoutHint();
        _ = RestoreHintAsync(duration);
    }

    private async Task RestoreHintAsync(TimeSpan duration)
    {
        await Task.Delay(duration + TimeSpan.FromMilliseconds(50));
        LayoutHint();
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
        SizeLabel.Measure(Unbounded);
        double height = SizeLabel.DesiredSize.Height;
        double top = area.Y - height - 8 >= 4 ? area.Y - height - 8 : area.Y + 8;
        PlaceAt(SizeLabel, Math.Max(4, area.X), top);
    }

    /// <summary>The tool bar beside the area and the action bar under it, as Lightshot places them.</summary>
    private void LayoutBars(Rect area, Rect bounds)
    {
        // On a short screen the tool bar wraps into a second column instead of running off the screen.
        ToolStrip.MaxHeight = Math.Max(MinToolColumn, bounds.Height - (2 * EdgeMargin) - ActionBarAllowance);
        ToolPanel.Measure(Unbounded);
        ActionPanel.Measure(Unbounded);
        var placement = OverlayToolbarLayout.Place(
            new RectD(area.X, area.Y, area.Width, area.Height),
            new BarSize(ToolPanel.DesiredSize.Width, ToolPanel.DesiredSize.Height),
            new BarSize(ActionPanel.DesiredSize.Width, ActionPanel.DesiredSize.Height),
            new RectD(0, 0, bounds.Width, bounds.Height),
            BarGap,
            EdgeMargin);
        PlaceAt(ToolPanel, placement.Tools.X, placement.Tools.Y);
        PlaceAt(ActionPanel, placement.Actions.X, placement.Actions.Y);
        if (OptionsCard.Visibility == Visibility.Visible)
        {
            LayoutOptionsCard(new Rect(placement.Tools.X, placement.Tools.Y, placement.Tools.Width, placement.Tools.Height), bounds);
        }
    }

    /// <summary>The option panel opens beside the tool bar, level with the button that opened it.</summary>
    private void LayoutOptionsCard(Rect toolBar, Rect bounds)
    {
        OptionsCard.Measure(Unbounded);
        var size = OptionsCard.DesiredSize;
        double anchorTop = _optionsAnchor is { } anchor && anchor.IsVisible
            ? toolBar.Y + anchor.TranslatePoint(new Point(0, 0), ToolPanel).Y
            : toolBar.Y;
        double x = toolBar.Right + BarGap + size.Width <= bounds.Width - EdgeMargin
            ? toolBar.Right + BarGap
            : toolBar.X - BarGap - size.Width;
        x = Math.Clamp(x, EdgeMargin, Math.Max(EdgeMargin, bounds.Width - size.Width - EdgeMargin));
        double y = Math.Clamp(anchorTop, EdgeMargin, Math.Max(EdgeMargin, bounds.Height - size.Height - EdgeMargin));
        PlaceAt(OptionsCard, x, y);
    }

    /// <summary>The scrolling bar sits under the area (or above it, or inside it when there is no room).</summary>
    private void LayoutHud(Rect area, Rect bounds)
    {
        Hud.Measure(Unbounded);
        var size = Hud.DesiredSize;
        double x = Math.Clamp(area.X + (area.Width / 2) - (size.Width / 2), EdgeMargin, Math.Max(EdgeMargin, bounds.Width - size.Width - EdgeMargin));
        double below = area.Bottom + HudGap;
        double above = area.Y - HudGap - size.Height;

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
            rect = new Rect(x, area.Bottom - HudGap - size.Height, size.Width, size.Height);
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
