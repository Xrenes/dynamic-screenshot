using System.Globalization;

namespace DynamicScreenshot.App.Services;

/// <summary>
/// Minimal file logger: <c>%LOCALAPPDATA%\DynamicScreenshot\logs\app-yyyyMMdd.log</c>, kept for 7 days.
/// Logging must never take the app down, so I/O failures while writing a log line are ignored.
/// </summary>
internal static class Log
{
    private const int RetentionDays = 7;
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message, null);

    public static void Warn(string message, Exception? exception = null) => Write("WARN", message, exception);

    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    public static void PruneOldFiles()
    {
        try
        {
            if (!Directory.Exists(AppPaths.LogDirectory))
            {
                return;
            }

            var cutoff = DateTime.Now.AddDays(-RetentionDays);
            foreach (var file in Directory.EnumerateFiles(AppPaths.LogDirectory, "app-*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Write("WARN", "Could not prune old log files.", ex);
        }
    }

    private static void Write(string level, string message, Exception? exception)
    {
        var now = DateTime.Now;
        string line = string.Create(CultureInfo.InvariantCulture, $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}");
        if (exception is not null)
        {
            line += Environment.NewLine + exception;
        }

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDirectory);
                string path = Path.Combine(AppPaths.LogDirectory, string.Create(CultureInfo.InvariantCulture, $"app-{now:yyyyMMdd}.log"));
                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Deliberately ignored: there is nowhere left to report a failure of the logger itself.
        }
    }
}
