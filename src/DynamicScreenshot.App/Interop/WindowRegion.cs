using System.Runtime.InteropServices;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Imaging;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Interop;

/// <summary>
/// Cuts a real hole into the capture overlay so the live application shows through (and receives the
/// user's own mouse wheel) while a scrolling capture runs, and hides the overlay from screen capture.
/// </summary>
internal static class WindowRegion
{
    public static void SetHole(IntPtr hwnd, int width, int height, PixelRect hole, IEnumerable<PixelRect> keepVisible, int cornerRadius)
    {
        IntPtr window = CreateRectRgn(0, 0, width, height);
        IntPtr cut = CreateRectRgn(hole.X, hole.Y, hole.Right, hole.Bottom);
        foreach (var rect in keepVisible)
        {
            IntPtr keep = cornerRadius > 0
                ? CreateRoundRectRgn(rect.X, rect.Y, rect.Right + 1, rect.Bottom + 1, cornerRadius * 2, cornerRadius * 2)
                : CreateRectRgn(rect.X, rect.Y, rect.Right, rect.Bottom);
            CombineRgn(cut, cut, keep, RGN_DIFF);
            DeleteObject(keep);
        }

        CombineRgn(window, window, cut, RGN_DIFF);
        DeleteObject(cut);
        if (SetWindowRgn(hwnd, window, true) == 0)
        {
            DeleteObject(window);
            Log.Warn("Could not cut the live-capture hole into the overlay window.");
        }

        // On success Windows owns the region handle; it must not be deleted here.
    }

    public static void Clear(IntPtr hwnd) => SetWindowRgn(hwnd, IntPtr.Zero, true);

    /// <summary>Hides (or shows) the window from screenshots and screen recordings (Windows 10 2004+).</summary>
    public static bool ExcludeFromCapture(IntPtr hwnd, bool exclude)
    {
        if (SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE))
        {
            return true;
        }

        Log.Warn($"SetWindowDisplayAffinity failed (error {Marshal.GetLastWin32Error()}).");
        return false;
    }
}
