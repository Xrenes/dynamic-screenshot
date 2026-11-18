using DynamicScreenshot.Core.Settings;

namespace DynamicScreenshot.App.Services;

/// <summary>Loads and saves <c>settings.json</c>. A missing or corrupt file falls back to defaults.</summary>
internal sealed class SettingsStore
{
    public SettingsStore(string? directory = null)
    {
        Directory = directory ?? AppPaths.DataDirectory;
        FilePath = Path.Combine(Directory, "settings.json");
    }

    public string Directory { get; }

    public string FilePath { get; }

    public static string ResolveSaveFolder(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.SaveFolder) ? AppPaths.DefaultSaveFolder : settings.SaveFolder;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(FilePath);
            if (SettingsSerializer.TryDeserialize(json, out var settings))
            {
                return settings;
            }

            string backup = Path.Combine(Directory, "settings.corrupt.json");
            File.Copy(FilePath, backup, overwrite: true);
            Log.Warn($"Settings were unreadable; using defaults. The old file was kept as {backup}.");
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("Could not read settings; using defaults.", ex);
            return new AppSettings();
        }
    }

    /// <summary>Writes atomically (temp file + move) so a crash can never leave a half-written file.</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        System.IO.Directory.CreateDirectory(Directory);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, SettingsSerializer.Serialize(settings));
        File.Move(temp, FilePath, overwrite: true);
    }
}
