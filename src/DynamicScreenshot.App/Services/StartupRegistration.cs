using Microsoft.Win32;

namespace DynamicScreenshot.App.Services;

/// <summary>"Start with Windows" via the per-user Run key (no admin rights needed).</summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DynamicScreenshot";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    /// <summary>
    /// True when the entry starts this very executable. An entry left by a copy that was moved, or by the portable exe
    /// before installing, points elsewhere and must be rewritten or Windows would start nothing (or the old copy).
    /// </summary>
    public static bool PointsHere()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string command
            && Environment.ProcessPath is { } executable
            && command.Contains(executable, StringComparison.OrdinalIgnoreCase);
    }

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            string executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("The app's executable path is unknown.");
            key.SetValue(ValueName, $"\"{executable}\" --tray");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
