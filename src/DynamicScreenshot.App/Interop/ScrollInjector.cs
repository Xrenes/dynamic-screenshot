using System.Runtime.InteropServices;
using DynamicScreenshot.Core.Stitching;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Interop;

internal enum ScrollDirection
{
    Up,
    Down,
    Left,
    Right,
}

internal static class ScrollDirections
{
    public static StitchAxis Axis(this ScrollDirection direction) =>
        direction is ScrollDirection.Up or ScrollDirection.Down ? StitchAxis.Vertical : StitchAxis.Horizontal;

    public static ScrollDirection Opposite(this ScrollDirection direction) => direction switch
    {
        ScrollDirection.Up => ScrollDirection.Down,
        ScrollDirection.Down => ScrollDirection.Up,
        ScrollDirection.Left => ScrollDirection.Right,
        _ => ScrollDirection.Left,
    };
}

/// <summary>Sends mouse-wheel scrolling to another application's window.</summary>
internal static class ScrollInjector
{
    private const int RoutingDelayMs = 30;

    /// <summary>
    /// Posts a wheel message directly to a window. No cursor movement is needed, so it works while the
    /// user holds an extension handle. Most apps (including Chromium browsers) honor the screen point
    /// in the message and scroll the element under it.
    /// </summary>
    public static bool Post(IntPtr hwnd, int screenX, int screenY, ScrollDirection direction, int delta, bool viaShift = false)
    {
        if (hwnd == IntPtr.Zero || delta <= 0)
        {
            return false;
        }

        uint message;
        int signedDelta;
        int keys = 0;
        if (viaShift && direction.Axis() == StitchAxis.Horizontal)
        {
            // Shift + vertical wheel = horizontal scroll in browsers and many editors.
            message = WM_MOUSEWHEEL;
            signedDelta = direction == ScrollDirection.Right ? -delta : delta;
            keys = MK_SHIFT;
        }
        else
        {
            (message, signedDelta) = direction switch
            {
                ScrollDirection.Down => ((uint)WM_MOUSEWHEEL, -delta),
                ScrollDirection.Up => ((uint)WM_MOUSEWHEEL, delta),
                ScrollDirection.Right => ((uint)WM_MOUSEHWHEEL, delta),
                _ => ((uint)WM_MOUSEHWHEEL, -delta),
            };
        }

        var wParam = new IntPtr((long)(uint)(((signedDelta & 0xFFFF) << 16) | (keys & 0xFFFF)));
        var lParam = new IntPtr((long)(uint)(((screenY & 0xFFFF) << 16) | (screenX & 0xFFFF)));
        return PostMessage(hwnd, message, wParam, lParam);
    }

    /// <summary>
    /// Sends real wheel input at a point: moves the cursor there for a moment and puts it back.
    /// Used as a fallback for apps that ignore posted wheel messages.
    /// </summary>
    public static bool Send(int screenX, int screenY, ScrollDirection direction, int delta)
    {
        if (delta <= 0 || !GetCursorPos(out POINT original))
        {
            return false;
        }

        bool vertical = direction.Axis() == StitchAxis.Vertical;
        int signedDelta = direction is ScrollDirection.Down or ScrollDirection.Left ? -delta : delta;
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            mi = new MOUSEINPUT
            {
                mouseData = unchecked((uint)signedDelta),
                dwFlags = vertical ? MOUSEEVENTF_WHEEL : MOUSEEVENTF_HWHEEL,
            },
        };

        SetCursorPos(screenX, screenY);
        uint sent = SendInput(1, [input], Marshal.SizeOf<INPUT>());
        Thread.Sleep(RoutingDelayMs); // let Windows route the wheel to the window under the cursor
        SetCursorPos(original.X, original.Y);
        return sent == 1;
    }
}
