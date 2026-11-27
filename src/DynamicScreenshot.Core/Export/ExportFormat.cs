namespace DynamicScreenshot.Core.Export;

public enum ExportFormat
{
    Png,
    Jpeg,
    Pdf,
}

public static class ExportFormatExtensions
{
    public static string FileExtension(this ExportFormat format) => format switch
    {
        ExportFormat.Png => ".png",
        ExportFormat.Jpeg => ".jpg",
        ExportFormat.Pdf => ".pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown export format."),
    };

    public static string FileFilter(this ExportFormat format) => format switch
    {
        ExportFormat.Png => "PNG image (*.png)|*.png",
        ExportFormat.Jpeg => "JPEG image (*.jpg)|*.jpg;*.jpeg",
        ExportFormat.Pdf => "PDF document (*.pdf)|*.pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown export format."),
    };
}

public static class ExportFileNames
{
    /// <summary>The format a file name asks for by its extension (.png, .jpg/.jpeg, .pdf), or <paramref name="fallback"/>.</summary>
    public static ExportFormat FormatFromPath(string path, ExportFormat fallback)
    {
        ArgumentNullException.ThrowIfNull(path);
        return TryFormatFromPath(path) ?? fallback;
    }

    /// <summary>
    /// Where to save, and as what: a name whose extension names a format we write keeps it (and that format wins);
    /// any other name gets the chosen format's extension added, so a file never holds one format under another's name.
    /// </summary>
    public static (string Path, ExportFormat Format) WithKnownExtension(string path, ExportFormat chosen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return TryFormatFromPath(path) is { } named ? (path, named) : (path + chosen.FileExtension(), chosen);
    }

    private static ExportFormat? TryFormatFromPath(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".PNG" => ExportFormat.Png,
        ".JPG" or ".JPEG" => ExportFormat.Jpeg,
        ".PDF" => ExportFormat.Pdf,
        _ => null,
    };

    /// <summary>Default file name, e.g. <c>screenshot-20261118-143005.png</c>.</summary>
    public static string Suggest(DateTime timestamp, ExportFormat format) =>
        $"screenshot-{timestamp:yyyyMMdd-HHmmss}{format.FileExtension()}";

    /// <summary>Returns a path in <paramref name="directory"/> that does not exist yet, adding " (2)", " (3)"… if needed.</summary>
    public static string MakeUnique(string directory, string fileName, Func<string, bool> exists)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(exists);

        string candidate = Path.Combine(directory, fileName);
        if (!exists(candidate))
        {
            return candidate;
        }

        string stem = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        for (int i = 2; i < 10_000; i++)
        {
            candidate = Path.Combine(directory, $"{stem} ({i}){extension}");
            if (!exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException($"Could not find a free file name for '{fileName}'.");
    }
}
