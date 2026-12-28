using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Capture;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Settings;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// The capture surface for one monitor, working like Lightshot: a frozen snapshot, shown whole and clear at first and
/// lightly dimmed around the area once there is one, where the
/// user drags out an area, resizes it on the spot, draws on it with the tool bar beside it and finishes from the
/// action bar under it, or presses Esc to make it all disappear. The mouse wheel or an arrow key turns the area into a
/// dynamic scrolling capture; the tools pause meanwhile and come back afterwards, and the live preview shows only then.
/// Behavior is split across partial files: Selection (picking and adjusting the area), Annotate (tools and drawing),
/// Actions (copy, save, print, text, editor), Layout (positioning the bars), Live (scrolling capture) and
/// Directions (wheel and arrow keys). Who gets which input is decided by <see cref="OverlayInput"/>.
/// </summary>
internal partial class CaptureOverlayWindow : Window
{
    private const double BlurRadiusPerUnit = 1.6;
    private const double ReferenceScreenHeightDip = 1080;

    private readonly CaptureCoordinator _coordinator;
    private readonly PixelBuffer _snapshot;
    private readonly WindowLocator _locator;
    private readonly AppSettings _settings;
    private readonly bool _visibleToScreenshots = Environment.GetEnvironmentVariable("DS_QA_VISIBLE") == "1";
    private IntPtr _hwnd;
    private double _scale = 1.0;
    private OverlayMode _mode = OverlayMode.Hover;
    private PixelRect _selection;
    private bool _closed;

    internal CaptureOverlayWindow(CaptureCoordinator coordinator, MonitorInfo monitor, PixelBuffer snapshot, WindowLocator locator, AppSettings settings)
    {
        _coordinator = coordinator;
        Monitor = monitor;
        _snapshot = snapshot;
        _locator = locator;
        _settings = settings;
        InitializeComponent();

        var bitmap = BitmapInterop.ToBitmapSource(snapshot, opaque: true);
        SharpImage.Source = bitmap;
        BlurImage.Source = bitmap;
        InitializeOutputOptions();

        CreateHandles();
        InitializeDrawing(snapshot);
        HookSelectionEvents();
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            UpdateScale();
            LayoutChrome();
        };
        PreviewKeyDown += OnPreviewKeyDown;
        // A panel that grows once its new content is drawn (PDF adds a row) is placed again, so it never covers its bar.
        OutputCard.SizeChanged += (_, _) => RelayoutCard(OutputCard);
        OptionsCard.SizeChanged += (_, _) => RelayoutCard(OptionsCard);
        Activated += (_, _) => RefreshFullScreenFrame();
        Deactivated += (_, _) =>
        {
            CancelPointerGesture(); // a press whose release will never arrive here
            RefreshFullScreenFrame();
        };
        Closed += (_, _) =>
        {
            _closed = true;
            CloseLiveMarks();
            DisposeEngine();
        };
    }

    private void RelayoutCard(FrameworkElement card)
    {
        if (card.IsVisible)
        {
            LayoutChrome();
        }
    }

    private enum OverlayMode
    {
        Hover,
        PendingClick,
        Drawing,
        Selected,
        Moving,
        Resizing,

        /// <summary>A drawing tool is drawing (mouse held down inside the area).</summary>
        Annotating,
        Live,
        Finishing,
    }

    internal MonitorInfo Monitor { get; }

    private PixelRect MonitorArea => new(0, 0, _snapshot.Width, _snapshot.Height);

    /// <summary>The overlay's state as the input rules see it.</summary>
    private OverlayInputState InputState => new(
        _mode switch
        {
            OverlayMode.Live or OverlayMode.Finishing => OverlayPhase.Live,
            OverlayMode.Selected or OverlayMode.Moving or OverlayMode.Resizing or OverlayMode.Annotating => OverlayPhase.Selected,
            _ => OverlayPhase.Choosing,
        },
        HasTool: _tool is not null,
        IsTyping: _textEditor is not null,
        HasCaptured: _engine?.HasScrolled == true,
        EscapeArmed: DateTime.UtcNow < _escapeArmedUntil);

    /// <summary>The full-screen frame shows on the display that has the keyboard: the one Enter saves.</summary>
    private void RefreshFullScreenFrame()
    {
        if (!_closed && _mode is OverlayMode.Hover or OverlayMode.PendingClick)
        {
            LayoutChrome();
        }
    }

    internal void FocusOverlay()
    {
        Activate();
        SetForegroundWindow(_hwnd);
        Keyboard.Focus(this);
    }

    internal void CloseOverlay()
    {
        CloseLiveMarks();
        DisposeEngine();
        if (_hwnd != IntPtr.Zero)
        {
            WindowRegion.Clear(_hwnd);
        }

        Close();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyMonitorBounds();
        UpdateScale();
        LayoutChrome();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyMonitorBounds();
        HookTiltWheel();
    }

    /// <summary>Covers exactly this monitor, in physical pixels (taskbar included).</summary>
    private void ApplyMonitorBounds()
    {
        var bounds = Monitor.Bounds;
        SetWindowPos(_hwnd, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE);
    }

    private void UpdateScale()
    {
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double width = _snapshot.Width / _scale;
        double height = _snapshot.Height / _scale;
        foreach (var element in new FrameworkElement[] { SharpImage, BlurImage, DimRect })
        {
            element.Width = width;
            element.Height = height;
        }

        // Frame lines are sized in physical pixels, whole ones, so they stay crisp and visible on any display:
        // at least 2 px on a 100% screen (where 1.5 units smeared into a faint line), 3 px on a 200% 4K screen.
        int linePx = Math.Max(2, (int)Math.Round(1.5 * _scale));
        SelectionFrame.StrokeThickness = linePx / _scale;
        SelectionHalo.StrokeThickness = (linePx + 1) / _scale;
        HoverFrame.StrokeThickness = Math.Max(2, (int)Math.Round(2 * _scale)) / _scale;

        // The blur is sized to the screen, not to pixels: the same setting softens the background by the same share of
        // the screen on a 1366x768 laptop as on a 4K one. On small, low-density screens it never drops below the base
        // radius.
        var look = _settings.Look;
        DimRect.Opacity = look.DimOpacity;
        if (look.BlurStrength <= 0.1)
        {
            BlurImage.Effect = null;
        }
        else
        {
            double screenHeightDip = _snapshot.Height / _scale;
            double fit = Math.Max(1.0, screenHeightDip / ReferenceScreenHeightDip);
            BlurFx.Radius = look.BlurStrength * BlurRadiusPerUnit * fit;
            BlurImage.Effect = BlurFx;
        }

        // Drawings live in screen pixels, like the selection; the layer shows them at this window's scale.
        AnnotationLayer.RenderTransform = new ScaleTransform(1 / _scale, 1 / _scale);
        Surface.ScreenScale = 1 / _scale;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_mode == OverlayMode.Live)
        {
            e.Handled = HandleLiveKey(key, e.IsRepeat);
            return;
        }

        if (_mode == OverlayMode.Finishing)
        {
            if (key == Key.Escape)
            {
                Log.Info("Finishing the scrolling capture was cancelled with Esc.");
                _coordinator.Cancel(); // a way out even if putting the screenshot together takes long
            }

            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox field && OptionsHost.IsAncestorOf(field))
        {
            // Typing a hex code in the color picker: the keys are for the box (Enter adds the color), not shortcuts.
            // Esc closes the panel at once, as in a menu. Focusing the window alone isn't enough: WPF gives the focus
            // straight back to the box, so every later Esc would land here again and the panel could never close.
            if (key == Key.Escape)
            {
                HandleEscape();
                FocusManager.SetFocusedElement(this, null);
                Keyboard.Focus(this);
                e.Handled = true;
            }

            return;
        }

        if (_textEditor is { } box)
        {
            // Typing: every key belongs to the text (the box's own Enter and Esc finish or cancel it). Right after a
            // click the box may not have the focus yet; Enter and Esc still go to the text then, not to the overlay.
            if (!box.IsKeyboardFocusWithin)
            {
                e.Handled = HandleKeyBeforeTextFocus(box, key);
            }

            return;
        }

        e.Handled = key == Key.Escape ? HandleEscape() : HandleSelectionKey(e, key);
    }

    private bool HandleKeyBeforeTextFocus(System.Windows.Controls.TextBox box, Key key)
    {
        switch (key)
        {
            case Key.Escape:
                CancelTextEditing();
                return true;
            case Key.Enter:
                CommitTextEditing();
                return true;
            default:
                box.Focus(); // the following keys go straight into the text
                return true;
        }
    }

    private bool HandleEscape()
    {
        if (OptionsCard.IsVisible || OutputCard.IsVisible)
        {
            CloseOptions(); // first Esc closes the open option panel, as a menu would
            CloseOutputPanel();
            return true;
        }

        if (_textGrab)
        {
            SetTextGrab(false); // Esc turns Grab text off before it closes anything
            return true;
        }

        switch (OverlayInput.ForEscape(InputState))
        {
            case EscapeAction.CancelText:
                CancelTextEditing();
                break;
            case EscapeAction.DropTool:
                DropTool();
                break;
            case var _ when IsLiveSuspended:
                ResumeLiveCapture(null); // Esc with no tool while drawing mid-capture: back to scrolling
                break;
            default:
                _coordinator.Cancel();
                break;
        }

        return true;
    }

    private bool HandleSelectionKey(KeyEventArgs e, Key key)
    {
        bool choosing = _mode is OverlayMode.Hover or OverlayMode.PendingClick;
        if (choosing && key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SaveAllDisplays(); // nothing selected: every display in one picture
            return true;
        }

        if (choosing && Keyboard.Modifiers == ModifierKeys.None && DisplayNumber(key) is { } number)
        {
            return _coordinator.FocusDisplay(number); // the keyboard moves to that display; Enter then saves it
        }

        if (key == Key.Enter && choosing && Keyboard.Modifiers == ModifierKeys.None)
        {
            // Nothing selected yet: Enter saves the full screen (this display) straight away.
            _selection = MonitorArea;
            _mode = OverlayMode.Selected;
            QuickSave();
            return true;
        }

        if (_mode != OverlayMode.Selected)
        {
            return false;
        }

        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            return HandleControlKey(key, modifiers.HasFlag(ModifierKeys.Shift));
        }

        switch (key)
        {
            case Key.Enter:
                QuickSave(); // straight to the screenshots folder (the long screenshot when stopped mid-capture)
                return true;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                if (!e.IsRepeat)
                {
                    ToggleDirection(DirectionForKey(key)); // the same as the direction buttons; holding doesn't repeat
                }

                return true;
            case Key.Delete or Key.Back:
                return _tool?.OnKeyDown(e) == true; // removes the mark picked with Select
        }

        if (modifiers == ModifierKeys.None && OverlayInput.AcceptsToolShortcuts(InputState) &&
            OverlayToolCatalog.ForKey(key, _settings.HiddenTools) is { } info)
        {
            ActivateTool(info);
            return true;
        }

        return false;
    }

    private static int? DisplayNumber(Key key) => key switch
    {
        >= Key.D1 and <= Key.D9 => key - Key.D0,
        >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad0,
        _ => null,
    };

    private bool HandleControlKey(Key key, bool shift)
    {
        switch (key)
        {
            case Key.C when shift:
                CopyText();
                return true;
            case Key.C:
                CopyToClipboard();
                return true;
            case Key.S:
                ToggleOutputPanel("save"); // the save options; Quick save or Save as… from there
                return true;
            case Key.P:
                Print();
                return true;
            case Key.Z when shift:
                Redo();
                return true;
            case Key.Z:
                Undo();
                return true;
            case Key.Y:
                Redo();
                return true;
            case Key.Left or Key.Right or Key.Up or Key.Down when !IsLiveSuspended:
                NudgeSelection(key, shift ? 10 : 1);
                return true;
            default:
                return false;
        }
    }

    // ---- coordinate helpers (selection is kept in monitor-local physical pixels) ----
    private Rect ToDip(PixelRect area) => new(area.X / _scale, area.Y / _scale, area.Width / _scale, area.Height / _scale);

    private PixelRect ToPixels(Rect area) => PixelRect.FromEdges(
        (int)Math.Floor(area.X * _scale), (int)Math.Floor(area.Y * _scale),
        (int)Math.Ceiling(area.Right * _scale), (int)Math.Ceiling(area.Bottom * _scale));

    private (int X, int Y) ToPixel(Point point) => (
        Math.Clamp((int)Math.Round(point.X * _scale), 0, _snapshot.Width),
        Math.Clamp((int)Math.Round(point.Y * _scale), 0, _snapshot.Height));

    private PixelRect ToScreen(PixelRect local) => local.Offset(Monitor.Bounds.X, Monitor.Bounds.Y);

    private PixelRect ToLocal(PixelRect screen) => screen.Offset(-Monitor.Bounds.X, -Monitor.Bounds.Y);

    /// <summary>
    /// Dims everything but the given area; without one, this whole display (<paramref name="dimAll"/>: the area is on
    /// another display) or nothing at all.
    /// </summary>
    private void SetVeilHole(PixelRect? hole, bool dimAll = false)
    {
        Veil.Visibility = Show(dimAll || hole is { IsEmpty: false });
        if (hole is not { IsEmpty: false } area)
        {
            Veil.Clip = null;
            return;
        }

        var full = new RectangleGeometry(new Rect(0, 0, _snapshot.Width / _scale, _snapshot.Height / _scale));
        Veil.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(ToDip(area)));
    }
}
