using System.Runtime.InteropServices;
using DynamicScreenshot.Core.Imaging;
using static DynamicScreenshot.App.Interop.NativeMethods;

namespace DynamicScreenshot.App.Interop;

/// <summary>A display, in physical screen pixels.</summary>
internal sealed record MonitorInfo(IntPtr Handle, PixelRect Bounds, PixelRect WorkArea, double Scale, bool IsPrimary);

internal static class Monitors
{
    private const double DefaultDpi = 96.0;

    public static IReadOnlyList<MonitorInfo> GetAll()
    {
        var monitors = new List<MonitorInfo>();
        EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (IntPtr handle, IntPtr hdc, ref RECT rect, IntPtr data) =>
            {
                var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(handle, ref info))
                {
                    double scale = GetDpiForMonitor(handle, MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0
                        ? dpiX / DefaultDpi
                        : 1.0;
                    monitors.Add(new MonitorInfo(
                        handle,
                        ToPixelRect(info.rcMonitor),
                        ToPixelRect(info.rcWork),
                        scale,
                        (info.dwFlags & MONITORINFOF_PRIMARY) != 0));
                }

                return true;
            },
            IntPtr.Zero);
        return monitors;
    }

    public static PixelRect VirtualBounds(IReadOnlyList<MonitorInfo> monitors) =>
        monitors.Aggregate(default(PixelRect), (bounds, monitor) => bounds.Union(monitor.Bounds));

    /// <summary>The monitor containing the point, or the primary monitor.</summary>
    public static MonitorInfo FromPoint(IReadOnlyList<MonitorInfo> monitors, int x, int y) =>
        monitors.FirstOrDefault(m => m.Bounds.Contains(x, y))
        ?? monitors.FirstOrDefault(m => m.IsPrimary)
        ?? monitors[0];
}
