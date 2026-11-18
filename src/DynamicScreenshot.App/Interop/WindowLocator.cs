using System.Runtime.InteropServices;
using System.Text;
using DynamicScreenshot.Core.Imaging;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Interop;

/// <summary>A window or inner panel the user can capture with one click.</summary>
internal sealed record WindowCandidate(IntPtr Handle, IntPtr Root, PixelRect Bounds, string Title, bool IsTopLevel);

/// <summary>
/// Finds windows and inner panels (child windows such as a browser's page area) under a screen point,
/// ignoring this app's own windows. Top-level windows are snapshotted in z-order when a capture starts.
/// </summary>
internal sealed class WindowLocator
{
    private const int MinimumPanelSize = 48;
    private const int MaxDepth = 12;

    private readonly IReadOnlyList<(IntPtr Handle, PixelRect Bounds)> _topLevel;

    private WindowLocator(IReadOnlyList<(IntPtr Handle, PixelRect Bounds)> topLevel) => _topLevel = topLevel;

    public static WindowLocator Snapshot()
    {
        uint ownProcess = (uint)Environment.ProcessId;
        var windows = new List<(IntPtr, PixelRect)>();
        EnumWindows(
            (hwnd, _) =>
            {
                if (IsCandidate(hwnd, ownProcess, out var bounds))
                {
                    windows.Add((hwnd, bounds));
                }

                return true;
            },
            IntPtr.Zero);
        return new WindowLocator(windows);
    }

    /// <summary>Candidates at a screen point, innermost panel first and the top-level window last.</summary>
    public IReadOnlyList<WindowCandidate> CandidatesAt(int x, int y)
    {
        foreach (var (hwnd, bounds) in _topLevel)
        {
            if (!bounds.Contains(x, y))
            {
                continue;
            }

            string title = GetTitle(hwnd);
            var candidates = InnerPanels(hwnd, bounds, x, y, title);
            candidates.Add(new WindowCandidate(hwnd, hwnd, bounds, title, IsTopLevel: true));
            return candidates
                .GroupBy(c => c.Bounds)
                .Select(group => group.First())
                .ToList();
        }

        return [];
    }

    /// <summary>The window that should receive scroll input for a point (innermost panel).</summary>
    public static (IntPtr Target, IntPtr Root) FindScrollTarget(int x, int y)
    {
        var candidates = Snapshot().CandidatesAt(x, y);
        if (candidates.Count == 0)
        {
            return (IntPtr.Zero, IntPtr.Zero);
        }

        return (candidates[0].Handle, candidates[0].Root);
    }

    public static PixelRect GetVisibleBounds(IntPtr hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) == 0)
        {
            return ToPixelRect(frame);
        }

        return GetWindowRect(hwnd, out RECT rect) ? ToPixelRect(rect) : default;
    }

    public static string GetTitle(IntPtr hwnd)
    {
        var text = new StringBuilder(256);
        GetWindowText(hwnd, text, text.Capacity);
        return text.ToString();
    }

    public static string GetClassName(IntPtr hwnd)
    {
        var text = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static List<WindowCandidate> InnerPanels(IntPtr root, PixelRect rootBounds, int x, int y, string title)
    {
        var panels = new List<WindowCandidate>();
        IntPtr parent = root;
        for (int depth = 0; depth < MaxDepth; depth++)
        {
            var point = new POINT { X = x, Y = y };
            if (!ScreenToClient(parent, ref point))
            {
                break;
            }

            IntPtr child = ChildWindowFromPointEx(parent, point, CWP_SKIPINVISIBLE | CWP_SKIPTRANSPARENT);
            if (child == IntPtr.Zero || child == parent)
            {
                break;
            }

            if (GetWindowRect(child, out RECT rect))
            {
                var bounds = ToPixelRect(rect).Intersect(rootBounds);
                if (bounds.Width >= MinimumPanelSize && bounds.Height >= MinimumPanelSize && bounds != rootBounds)
                {
                    panels.Add(new WindowCandidate(child, root, bounds, title, IsTopLevel: false));
                }
            }

            parent = child;
        }

        panels.Reverse(); // innermost first
        return panels;
    }

    private static bool IsCandidate(IntPtr hwnd, uint ownProcess, out PixelRect bounds)
    {
        bounds = default;
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return false;
        }

        GetWindowThreadProcessId(hwnd, out uint process);
        if (process == ownProcess)
        {
            return false;
        }

        if (DwmGetWindowAttributeInt(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return false; // hidden UWP frames and windows on other virtual desktops
        }

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((exStyle & WS_EX_TRANSPARENT) != 0)
        {
            return false; // click-through overlays
        }

        bounds = GetVisibleBounds(hwnd);
        return bounds.Width >= 8 && bounds.Height >= 8;
    }
}
