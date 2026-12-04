using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicScreenshot.App.Editor;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// What was drawn on the area, shown over the live app while a scrolling capture runs (the overlay has a hole there,
/// so its own drawing layer can't be seen). The marks move with the content as the page scrolls. The window is
/// click-through, so the mouse wheel still reaches the app, and hidden from screen capture, so the marks never end up
/// in the captured frames. If Windows can't hide it from capture it never shows at all.
/// </summary>
internal sealed class LiveMarksWindow : Window
{
    private readonly AnnotationSurface _surface = new() { IsHitTestVisible = false };
    private readonly Canvas _canvas = new() { IsHitTestVisible = false };
    private readonly IntPtr _hwnd;
    private bool _hiddenFromCapture;
    private bool _checked;

    public LiveMarksWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        Left = 0;
        Top = 0;
        Width = 1;
        Height = 1;
        Title = "Dynamic Screenshot — marks";
        _canvas.Children.Add(_surface);
        Content = _canvas;

        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long style = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
    }

    /// <summary>True while marks are on screen (for the UI tests).</summary>
    public bool IsShowingMarks { get; private set; }

    /// <param name="marks">The area's current look and the marks, in the area's pixels.</param>
    /// <param name="screenArea">Where the area is on the screen, in physical pixels.</param>
    /// <param name="scale">The display's scale (physical pixels per WPF unit).</param>
    /// <param name="below">The overlay window: the marks go right under it, so its controls stay on top.</param>
    public void ShowMarks(EditorDocument marks, PixelRect screenArea, double scale, IntPtr below)
    {
        if (!EnsureHiddenFromCapture())
        {
            return;
        }

        _surface.Document = marks;
        _surface.ScreenScale = 1 / scale;
        _canvas.RenderTransform = new ScaleTransform(1 / scale, 1 / scale);
        if (!IsVisible)
        {
            Show(); // shown by WPF so it renders; placed in physical pixels right after
        }

        SetWindowPos(_hwnd, below, screenArea.X, screenArea.Y, screenArea.Width, screenArea.Height, SWP_NOACTIVATE);
        IsShowingMarks = true;
    }

    public void HideMarks()
    {
        if (IsShowingMarks || IsVisible)
        {
            Hide();
        }

        IsShowingMarks = false;
    }

    /// <summary>
    /// Hides the window from screen capture before anything is drawn in it. It is shown once, empty and fully
    /// transparent, when Windows only accepts the setting for a visible window; if Windows refuses, it stays hidden.
    /// </summary>
    private bool EnsureHiddenFromCapture()
    {
        if (_checked)
        {
            return _hiddenFromCapture;
        }

        _checked = true;
        _hiddenFromCapture = WindowRegion.ExcludeFromCapture(_hwnd, true);
        if (!_hiddenFromCapture)
        {
            _surface.Document = null;
            Show();
            _hiddenFromCapture = WindowRegion.ExcludeFromCapture(_hwnd, true);
            if (!_hiddenFromCapture)
            {
                Hide();
                Log.Warn("The marks can't be hidden from screen capture, so they aren't shown while scrolling.");
            }
        }

        return _hiddenFromCapture;
    }
}
