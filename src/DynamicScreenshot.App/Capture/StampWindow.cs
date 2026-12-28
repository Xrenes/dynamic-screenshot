using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicScreenshot.App.Interop;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Capture;

/// <summary>
/// Lies over the live app (the overlay has a hole there) while a Start or Stop stamp is being placed: a click lands
/// here, not on the page. While the page scrolls it lets the mouse through. Hidden from screen
/// capture, so the stamps never end up in the screenshot; if Windows can't do that it never shows.
/// </summary>
internal sealed class StampWindow : Window
{
    private readonly IntPtr _hwnd;
    private readonly bool _usable;
    private bool? _catching;

    public StampWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Cursor = Cursors.Cross;
        Left = 0;
        Top = 0;
        Width = 1;
        Height = 1;
        Title = "QShot — start and stop";
        Content = Layer;

        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        long style = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        _usable = WindowRegion.ExcludeFromCapture(_hwnd, true);
        if (!_usable)
        {
            Show(); // empty and transparent: some Windows versions only accept it for a visible window
            _usable = WindowRegion.ExcludeFromCapture(_hwnd, true);
            Hide();
            if (!_usable)
            {
                Log.Warn("The start and stop stamps can't be hidden from screen capture, so they aren't available.");
            }
        }
    }

    public StampLayer Layer { get; } = new();

    /// <param name="area">Where the area is on the screen, in physical pixels.</param>
    /// <param name="catchMouse">Whether a click lands here (a stamp is being placed) or on the page.</param>
    /// <param name="below">The overlay window: this one goes right under it, so its bars stay on top.</param>
    public bool ShowOver(PixelRect area, bool catchMouse, IntPtr below)
    {
        if (!_usable)
        {
            return false;
        }

        if (_catching != catchMouse)
        {
            _catching = catchMouse;
            long style = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(catchMouse ? style & ~(long)WS_EX_TRANSPARENT : style | (long)WS_EX_TRANSPARENT));
        }

        if (!IsVisible)
        {
            Show();
        }

        SetWindowPos(_hwnd, below, area.X, area.Y, area.Width, area.Height, SWP_NOACTIVATE);
        return true;
    }

    public void HideStamps()
    {
        if (IsVisible)
        {
            Hide();
        }
    }
}
