using System.Windows;

namespace DynamicScreenshot.App.Services;

internal static class WindowFront
{
    /// <summary>
    /// Activates the window and lifts it above other windows. Without a taskbar button there is nothing to flash
    /// when Windows refuses the activation, so the window would otherwise stay hidden behind others.
    /// </summary>
    public static void BringToFront(this Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        bool wasTopmost = window.Topmost;
        window.Topmost = true;
        window.Topmost = wasTopmost;
        window.Activate();
    }
}
