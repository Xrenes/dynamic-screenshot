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
    private const double MinPreviewWidth = 130; // narrower than this outside the area, it goes inside instead
    private const double PreviewGap = 16;
    private const double InsetPreviewWidth = 170;
    private const double DirectionGap = 6; // between the direction keys and the tool bar under them
    private static readonly Size Unbounded = new(double.PositiveInfinity, double.PositiveInfinity);

    private Size _toolBarSize;
    private Size _actionBarSize;
    private Rect _directionBarRect;
    private Rect _toolBarRect;
    private Rect _actionBarRect;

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
                Background = (Brush)FindResource("Brush.Accent"), // red measuring dots on the white frame
                BorderBrush = Brushes.White,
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

        if (_mode is not (OverlayMode.Selected or OverlayMode.Annotating))
        {
            HideSizePreview(); // the wheel's size preview belongs to drawing
        }

        bool live = _mode is OverlayMode.Live or OverlayMode.Finishing;
        bool adjusting = _mode is OverlayMode.Selected or OverlayMode.Moving or OverlayMode.Resizing or OverlayMode.Annotating;
        bool hasSelection = !_selection.IsEmpty && (adjusting || live || _mode == OverlayMode.Drawing);
        bool bars = hasSelection && _mode is OverlayMode.Selected or OverlayMode.Annotating; // hidden while dragging the area
        bool suspended = IsLiveSuspended; // drawing in the middle of a scrolling capture
        bool showHud = live || suspended;
        bool liveTools = false; // nothing can be changed while scrolling: the tools come back once it stops
        bool directions = bars || (hasSelection && _mode == OverlayMode.Live); // Scan is always there
        _liveToolsShown = liveTools;

        LayoutHint();
        bool fullScreen = OffersFullScreen;
        bool shared = _sharedArea is { IsEmpty: false } && _selectedElsewhere;
        SelectionFrame.Visibility = Show(hasSelection || fullScreen || shared);
        SelectionHalo.Visibility = Show(hasSelection);
        SizeLabel.Visibility = Show(hasSelection && _mode is OverlayMode.Drawing or OverlayMode.Moving or OverlayMode.Resizing);
        HandleLayer.Visibility = Show(adjusting && !suspended); // the area can't be moved or resized mid-capture
        ToolPanel.Visibility = Show(bars || liveTools);
        ActionPanel.Visibility = Show(bars); // stopped mid-capture, save and copy take the whole long screenshot
        DirectionPanel.Visibility = Show(directions);
        if (!bars)
        {
            CloseOptions();
            CloseOutputPanel();
        }

        FinishButton.Visibility = Show(_mode is OverlayMode.Live or OverlayMode.Finishing); // Done stops scrolling
        Hud.Visibility = Show(live); // locked, the action bar has all that is needed

        // The preview appears only once scrolling has started, and is gone as soon as the screenshot is saved,
        // copied or shared (while it is being put together, only the capture bar's progress shows).
        bool preview = showHud && _mode != OverlayMode.Finishing;
        PreviewCard.Visibility = Show(preview);
        AnnotationLayer.Clip = hasSelection
            ? new RectangleGeometry(new Rect(_selection.X, _selection.Y, _selection.Width, _selection.Height))
            : Geometry.Empty;
        _insideChrome.Clear();
        UpdateStamps();

        var bounds = new Rect(0, 0, _snapshot.Width / _scale, _snapshot.Height / _scale);
        if (fullScreen)
        {
            // The whole display, framed along its edge: what Enter saves until an area is selected.
            PlaceRect(SelectionFrame, bounds);
        }

        if (shared && !hasSelection)
        {
            // Part of an area on another display: its frame runs on across this one.
            var part = ToDip(_sharedArea!.Value);
            double edge = SelectionFrame.StrokeThickness;
            PlaceRect(SelectionFrame, new Rect(part.X - edge, part.Y - edge, part.Width + (2 * edge), part.Height + (2 * edge)));
        }

        _coordinator.ShareSelection(this, hasSelection ? ToScreen(_selection) : null);
        if (!hasSelection)
        {
            return;
        }

        var area = ToDip(_selection);
        var onThisDisplay = ToDip(VisibleSelection); // the bars stay on this display, by its part of the area
        // The frame sits just outside the area, so it is never captured; the halo wraps one physical pixel around it.
        double line = SelectionFrame.StrokeThickness;
        double halo = SelectionHalo.StrokeThickness;
        PlaceRect(SelectionFrame, new Rect(area.X - line, area.Y - line, area.Width + (2 * line), area.Height + (2 * line)));
        PlaceRect(SelectionHalo, new Rect(area.X - halo, area.Y - halo, area.Width + (2 * halo), area.Height + (2 * halo)));
        LayoutHandles(area);
        LayoutSizeLabel(area);
        if (directions)
        {
            LayoutBars(onThisDisplay, bounds);
        }

        if (live)
        {
            LayoutHud(onThisDisplay, bounds);
        }

        if (preview)
        {
            LayoutPreview(onThisDisplay, bounds);
        }

        LayoutLogos(onThisDisplay, bounds);

        if (live)
        {
            // Bars that float over the area stay clickable: the live hole leaves them out.
            if (directions)
            {
                KeepInsideChrome(_directionBarRect, area);
            }

            if (liveTools)
            {
                KeepInsideChrome(_toolBarRect, area);
            }

            ApplyLiveRegionIfChanged();
        }
    }

    private void KeepInsideChrome(Rect bar, Rect area)
    {
        if (bar.IntersectsWith(area))
        {
            _insideChrome.Add(bar);
        }
    }

    private void LayoutHint()
    {
        // No standing instructions (they live in the app's menu); only short notes such as a new pen size.
        HintPill.Visibility = Show(_hintOverride is not null && DateTime.UtcNow < _hintUntil
            && _mode is OverlayMode.Hover or OverlayMode.PendingClick or OverlayMode.Selected or OverlayMode.Annotating);
        if (HintPill.Visibility != Visibility.Visible)
        {
            return;
        }

        HintText.Text = HintFor();
        HintPill.Measure(Unbounded);
        PlaceAt(HintPill, ((_snapshot.Width / _scale) - HintPill.DesiredSize.Width) / 2, 22); // always at the top, never under the area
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
                ? $"{tool.Name}: draw inside the area  ·  Wheel: size  ·  Esc puts the tool down"
                : "Pick a tool to draw  ·  The lock above the tools unlocks scrolling  ·  Enter: save  ·  Ctrl + C: copy  ·  Esc: close";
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

    /// <summary>
    /// The direction keys with the tool bar under them, beside the area, and the action bar under the area, as
    /// Lightshot places its bars. The pair is placed as one block, sized as when all of it shows, so nothing moves when
    /// the tool bar steps aside during a scrolling capture.
    /// </summary>
    private void LayoutBars(Rect area, Rect bounds)
    {
        DirectionPanel.Measure(Unbounded);
        var directionSize = DirectionPanel.DesiredSize;

        // The tool bar is two columns side by side (more only if even half doesn't fit the screen).
        double available = Math.Max(MinToolColumn, bounds.Height - (2 * EdgeMargin) - ActionBarAllowance - directionSize.Height - DirectionGap);
        ToolStrip.MaxHeight = Math.Min(TwoColumnHeight(), available);
        var toolSize = MeasureBar(ToolPanel, ref _toolBarSize);
        var actionSize = MeasureBar(ActionPanel, ref _actionBarSize);
        double sideWidth = Math.Max(toolSize.Width, directionSize.Width);
        double sideHeight = directionSize.Height + DirectionGap + toolSize.Height;
        var placement = OverlayToolbarLayout.Place(
            new RectD(area.X, area.Y, area.Width, area.Height),
            new BarSize(sideWidth, sideHeight),
            new BarSize(actionSize.Width, actionSize.Height),
            new RectD(0, 0, bounds.Width, bounds.Height),
            BarGap,
            EdgeMargin);

        var side = placement.Tools;
        _directionBarRect = new Rect(side.X + ((sideWidth - directionSize.Width) / 2), side.Y, directionSize.Width, directionSize.Height);
        _toolBarRect = new Rect(side.X + ((sideWidth - toolSize.Width) / 2), side.Y + directionSize.Height + DirectionGap, toolSize.Width, toolSize.Height);
        PlaceAt(DirectionPanel, _directionBarRect.X, _directionBarRect.Y);
        PlaceAt(ToolPanel, _toolBarRect.X, _toolBarRect.Y);
        PlaceAt(ActionPanel, placement.Actions.X, placement.Actions.Y);
        _actionBarRect = new Rect(placement.Actions.X, placement.Actions.Y, actionSize.Width, actionSize.Height);
        if (OptionsCard.Visibility == Visibility.Visible)
        {
            LayoutOptionsCard(_toolBarRect, bounds);
        }

        if (OutputCard.Visibility == Visibility.Visible)
        {
            LayoutOutputCard(new Rect(placement.Actions.X, placement.Actions.Y, actionSize.Width, actionSize.Height), bounds);
        }
    }

    /// <summary>
    /// The save and share options open above the action bar, right-aligned; below it when there's no room above; and
    /// beside it when there's room neither above nor below (a large area). They never overlap the bar, so their own
    /// buttons stay in view however tall they grow (PDF adds a row).
    /// </summary>
    private void LayoutOutputCard(Rect actions, Rect bounds)
    {
        OutputCard.Measure(Unbounded);
        var size = OutputCard.DesiredSize;
        double maxX = Math.Max(EdgeMargin, bounds.Width - size.Width - EdgeMargin);
        double maxY = Math.Max(EdgeMargin, bounds.Height - size.Height - EdgeMargin);
        double x = Math.Clamp(actions.Right - size.Width, EdgeMargin, maxX);
        double y;
        if (actions.Y - BarGap - size.Height >= EdgeMargin)
        {
            y = actions.Y - BarGap - size.Height;
        }
        else if (actions.Bottom + BarGap + size.Height <= bounds.Height - EdgeMargin)
        {
            y = actions.Bottom + BarGap;
        }
        else
        {
            y = Math.Clamp(actions.Bottom - size.Height, EdgeMargin, maxY);
            x = actions.X - BarGap - size.Width >= EdgeMargin
                ? actions.X - BarGap - size.Width
                : Math.Min(actions.Right + BarGap, maxX);
        }

        PlaceAt(OutputCard, x, y);
    }

    /// <summary>
    /// The makers' logos (QRARG, then DAZDREAM) go in the corner the two bars leave empty: centred under the tool bar,
    /// level with the action bar. While scrolling, when only the direction bar is left, they sit under it. If that
    /// spot is taken (an area at a screen edge), the first free one of the others wins. A spot is free when it touches
    /// neither the area, a bar, the capture bar, the live preview nor the screen edge, so the logos never cover
    /// anything and always sit against the bars. They come and go with the bars.
    /// </summary>
    private void LayoutLogos(Rect area, Rect bounds)
    {
        bool tools = ToolPanel.Visibility == Visibility.Visible;
        bool actions = ActionPanel.Visibility == Visibility.Visible;
        bool directions = DirectionPanel.Visibility == Visibility.Visible;
        Rect? chosen = null;
        if (tools || directions)
        {
            LogoPanel.Measure(Unbounded);
            var size = LogoPanel.DesiredSize;
            var anchor = tools ? _toolBarRect : _directionBarRect;
            double top = directions ? Math.Min(_directionBarRect.Y, anchor.Y) : anchor.Y;
            double centredX = anchor.X + ((anchor.Width - size.Width) / 2);
            var spots = new List<Point>();
            if (actions)
            {
                double level = _actionBarRect.Y + ((_actionBarRect.Height - size.Height) / 2);
                spots.Add(new Point(centredX, Math.Max(anchor.Bottom + BarGap, level)));
                spots.Add(new Point(centredX, anchor.Bottom + BarGap));
                spots.Add(new Point(_actionBarRect.Right + BarGap, level));
                spots.Add(new Point(_actionBarRect.X - BarGap - size.Width, level));
            }
            else
            {
                spots.Add(new Point(centredX, anchor.Bottom + BarGap));
                spots.Add(new Point(anchor.Right + BarGap, anchor.Y));
                spots.Add(new Point(anchor.X - BarGap - size.Width, anchor.Y));
            }

            spots.Add(new Point(centredX, top - BarGap - size.Height));
            var taken = new List<Rect> { area };
            if (tools) taken.Add(_toolBarRect);
            if (actions) taken.Add(_actionBarRect);
            if (directions) taken.Add(_directionBarRect);
            if (Hud.Visibility == Visibility.Visible) taken.Add(PlacedRect(Hud, Hud.DesiredSize));
            if (PreviewCard.Visibility == Visibility.Visible) taken.Add(PlacedRect(PreviewCard, new Size(PreviewCard.Width, PreviewCard.Height)));
            var inside = new Rect(EdgeMargin, EdgeMargin, Math.Max(0, bounds.Width - (2 * EdgeMargin)), Math.Max(0, bounds.Height - (2 * EdgeMargin)));
            foreach (var spot in spots)
            {
                var rect = new Rect(new Point(Math.Round(spot.X), Math.Round(spot.Y)), size);
                if (inside.Contains(rect) && !taken.Any(other => other.IntersectsWith(rect)))
                {
                    chosen = rect;
                    break;
                }
            }
        }

        LogoPanel.Visibility = chosen is null ? Visibility.Collapsed : Visibility.Visible;
        if (chosen is Rect place)
        {
            PlaceAt(LogoPanel, place.X, place.Y);
        }
    }

    private static Rect PlacedRect(UIElement element, Size size)
    {
        double x = Canvas.GetLeft(element);
        double y = Canvas.GetTop(element);
        return double.IsNaN(x) || double.IsNaN(y) ? Rect.Empty : new Rect(x, y, size.Width, size.Height);
    }

    /// <summary>A bar's size; while it is hidden, the size it had when last shown (so the layout doesn't shift).</summary>
    private static Size MeasureBar(FrameworkElement bar, ref Size lastShown)
    {
        if (bar.Visibility == Visibility.Visible)
        {
            bar.Measure(Unbounded);
            lastShown = bar.DesiredSize;
        }

        return lastShown;
    }

    /// <summary>The column height that splits the tool buttons into two columns as evenly as possible.</summary>
    private double TwoColumnHeight()
    {
        var heights = new List<double>();
        foreach (UIElement child in ToolStrip.Children)
        {
            child.Measure(Unbounded);
            heights.Add(child.DesiredSize.Height);
        }

        double total = heights.Sum();
        double best = total;
        double prefix = 0;
        foreach (double height in heights)
        {
            prefix += height;
            best = Math.Min(best, Math.Max(prefix, total - prefix));
        }

        return best + 0.5; // rounding slack so the first column isn't cut one button short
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

    /// <summary>
    /// The capture bar sits above the area (the action bar has the bottom, the tools the right, the preview the left),
    /// or inside along its top edge when there's no room above.
    /// </summary>
    private void LayoutHud(Rect area, Rect bounds)
    {
        Hud.Measure(Unbounded);
        var size = Hud.DesiredSize;
        double x = Math.Clamp(area.X + (area.Width / 2) - (size.Width / 2), EdgeMargin, Math.Max(EdgeMargin, bounds.Width - size.Width - EdgeMargin));
        double above = area.Y - HudGap - size.Height;
        Rect rect;
        if (above >= EdgeMargin)
        {
            rect = new Rect(x, above, size.Width, size.Height);
        }
        else
        {
            rect = new Rect(x, Math.Max(EdgeMargin, area.Y + HudGap), size.Width, size.Height);
            _insideChrome.Add(rect); // kept visible over the live page
        }

        PlaceAt(Hud, rect.X, rect.Y);
    }

    /// <summary>
    /// The live preview stays outside the area whenever there is room: on its left (narrower if need be), otherwise
    /// beyond the tool bar on its right. Only when neither side has room does it go inside, along the area's left edge.
    /// </summary>
    private void LayoutPreview(Rect area, Rect bounds)
    {
        double height = Math.Min(Math.Max(area.Height, 240), Math.Min(560, bounds.Height - (2 * EdgeMargin)));
        double top = Math.Clamp(area.Y, EdgeMargin, Math.Max(EdgeMargin, bounds.Height - height - EdgeMargin));
        double leftRoom = area.X - PreviewGap - EdgeMargin;
        double rightStart = Math.Max(area.Right, Math.Max(_directionBarRect.Right, _toolBarRect.Right)) + PreviewGap;
        double rightRoom = bounds.Width - EdgeMargin - rightStart;
        Rect rect;
        if (leftRoom >= MinPreviewWidth)
        {
            double width = Math.Min(PreviewWidth, leftRoom);
            rect = new Rect(area.X - PreviewGap - width, top, width, height);
        }
        else if (rightRoom >= MinPreviewWidth)
        {
            rect = new Rect(rightStart, top, Math.Min(PreviewWidth, rightRoom), height);
        }
        else
        {
            double width = Math.Min(InsetPreviewWidth, Math.Max(80, area.Width * 0.3));
            double insideHeight = Math.Min(area.Height * 0.55, 380);
            rect = new Rect(area.X + 12, area.Y + 12, width, Math.Max(60, insideHeight));
            _insideChrome.Add(rect);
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
