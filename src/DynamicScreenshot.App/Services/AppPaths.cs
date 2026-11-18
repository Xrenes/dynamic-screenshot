namespace DynamicScreenshot.App.Services;

/// <summary>Where the app keeps its files. Everything stays local to this PC.</summary>
internal static class AppPaths
{
    public const string ProductName = "Dynamic Screenshot";

    /// <summary><c>%LOCALAPPDATA%\DynamicScreenshot</c> — settings and logs.</summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicScreenshot");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    /// <summary><c>Pictures\Dynamic Screenshot</c> — the default folder for quick saves.</summary>
    public static string DefaultSaveFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), ProductName);
}
