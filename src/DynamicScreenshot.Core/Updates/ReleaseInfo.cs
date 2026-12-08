using System.Text.Json;

namespace DynamicScreenshot.Core.Updates;

/// <summary>A downloadable file attached to a release, with GitHub's SHA-256 of it (lowercase hex) when given.</summary>
public sealed record ReleaseAsset(string Name, string Url, long Size, string? Sha256 = null);

/// <summary>A published release of the app, as GitHub's "latest release" API describes it.</summary>
public sealed record ReleaseInfo(
    Version Version, string Tag, string Title, string Notes, string PageUrl, ReleaseAsset? Installer, ReleaseAsset? Portable,
    DateTimeOffset? PublishedAt = null)
{
    /// <summary>
    /// Reads the JSON of <c>GET /repos/{owner}/{repo}/releases/latest</c>. Drafts, pre-releases and tags that are not
    /// a version (v1.2.0, 1.2, …) are refused, so a test tag can never be offered as an update.
    /// </summary>
    public static bool TryParse(string? json, out ReleaseInfo? release)
    {
        release = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Bool(root, "draft") || Bool(root, "prerelease")
                || !TryParseVersion(Text(root, "tag_name"), out var version))
            {
                return false;
            }

            ReleaseAsset? installer = null;
            ReleaseAsset? portable = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string name = Text(asset, "name");
                    string url = Text(asset, "browser_download_url");
                    if (name.Length == 0 || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    long size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0;
                    string digest = Text(asset, "digest");
                    string? sha256 = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                        && digest.Length == 71 && digest[7..].All(Uri.IsHexDigit) ? digest[7..].ToLowerInvariant() : null;
                    if (name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                    {
                        installer ??= new ReleaseAsset(name, url, size, sha256);
                    }
                    else if (name.EndsWith("-portable.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        portable ??= new ReleaseAsset(name, url, size, sha256);
                    }
                }
            }

            string tag = Text(root, "tag_name");
            string title = Text(root, "name");
            release = new ReleaseInfo(
                version,
                tag,
                title.Length > 0 ? title : tag,
                Text(root, "body").Replace("\r\n", "\n", StringComparison.Ordinal).Trim(),
                Text(root, "html_url"),
                installer,
                portable,
                root.TryGetProperty("published_at", out var published) && published.ValueKind == JsonValueKind.String
                    && published.TryGetDateTimeOffset(out var date) ? date : null);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>"v1.2.0", "1.2" or "V1.2.3.4" → a version with unset parts as 0, so 1.2 equals 1.2.0.</summary>
    public static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version(0, 0);
        string text = (tag ?? string.Empty).Trim().TrimStart('v', 'V');
        if (!Version.TryParse(text, out var parsed))
        {
            return false;
        }

        version = Normalize(parsed);
        return true;
    }

    /// <summary>True when <paramref name="candidate"/> is a later version than <paramref name="current"/>.</summary>
    public static bool IsNewer(Version candidate, Version current) => Normalize(candidate) > Normalize(current);

    private static Version Normalize(Version v) =>
        new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
