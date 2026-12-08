using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using DynamicScreenshot.Core.Updates;

namespace DynamicScreenshot.App.Services;

/// <summary>How much of a download has arrived; <see cref="Total"/> is 0 when the size is unknown.</summary>
internal readonly record struct DownloadProgress(long Received, long Total)
{
    public double Fraction => Total > 0 ? Math.Clamp((double)Received / Total, 0, 1) : 0;
}

/// <summary>
/// Finds, downloads and applies updates published as GitHub releases. Only the release information and the chosen
/// download are fetched from GitHub; nothing about the user or this PC is sent (a generic User-Agent only).
/// An installed copy runs the new MSI (which reopens the app when it finishes); the portable exe swaps itself.
/// </summary>
internal static class Updater
{
    public const string Repository = "Xrenes/dynamic-screenshot";
    public static readonly string ReleasesPage = $"https://github.com/{Repository}/releases";
    private static readonly Uri LatestRelease = new($"https://api.github.com/repos/{Repository}/releases/latest");
    private static readonly string DownloadPrefix = $"https://github.com/{Repository}/releases/download/";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(20);
    private static readonly string StatePath = Path.Combine(AppPaths.DataDirectory, "updates.json");
    private static readonly string DownloadFolder = Path.Combine(Path.GetTempPath(), "DynamicScreenshot-update");

    // Declared before Http: static fields initialize in order, and the client's User-Agent needs the version.
    public static Version CurrentVersion { get; } =
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0, 0);

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Installed with the MSI (under %LOCALAPPDATA%\Programs), rather than run as the portable exe.</summary>
    public static bool IsInstalledCopy =>
        Environment.ProcessPath is { } path
        && path.StartsWith(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>The automatic check is due: none in the last ~day.</summary>
    public static bool IsCheckDue => DateTime.UtcNow - LoadState().LastCheckUtc > CheckInterval;

    /// <summary>
    /// The latest release when it is newer than this copy (and, unless <paramref name="manual"/>, not skipped);
    /// otherwise null. Network problems throw <see cref="HttpRequestException"/> or <see cref="TaskCanceledException"/>.
    /// </summary>
    public static async Task<ReleaseInfo?> CheckAsync(bool manual, CancellationToken cancel = default)
    {
        string json = await Http.GetStringAsync(LatestRelease, cancel).ConfigureAwait(false);
        var state = LoadState();
        SaveState(state with { LastCheckUtc = DateTime.UtcNow });
        if (!ReleaseInfo.TryParse(json, out var release) || release is null || !ReleaseInfo.IsNewer(release.Version, CurrentVersion))
        {
            return null;
        }

        if (!manual && string.Equals(state.SkippedTag, release.Tag, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        Log.Info($"Update available: {release.Tag} (running {CurrentVersion}).");
        return release;
    }

    /// <summary>Don't offer this release again automatically (Check for updates still shows it).</summary>
    public static void Skip(ReleaseInfo release) => SaveState(LoadState() with { SkippedTag = release.Tag });

    /// <summary>
    /// The download that fits how this copy was installed, or null when there is none the app may install itself:
    /// it must be a release file of this repository on GitHub and come with GitHub's SHA-256, which the download is
    /// checked against before anything runs. Otherwise the window offers the download page instead.
    /// </summary>
    public static ReleaseAsset? AssetFor(ReleaseInfo release)
    {
        var asset = IsInstalledCopy ? release.Installer : release.Portable;
        return asset is { Sha256: not null } && asset.Url.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase)
            && !asset.Url.Contains("..", StringComparison.Ordinal)
            ? asset
            : null;
    }

    /// <summary>Downloads to a temporary folder, reporting the bytes received, and returns the file's path.</summary>
    public static async Task<string> DownloadAsync(ReleaseAsset asset, IProgress<DownloadProgress> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(DownloadFolder);
        string target = Path.Combine(DownloadFolder, Path.GetFileName(asset.Name));
        string partial = target + ".part";
        using (var response = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? asset.Size;
            await using var source = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            await using var file = File.Create(partial);
            using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                hash.AppendData(buffer, 0, read);
                received += read;
                progress.Report(new DownloadProgress(received, total));
            }

            if (asset.Size > 0 && received != asset.Size)
            {
                throw new IOException($"The download was incomplete ({received} of {asset.Size} bytes).");
            }

            string actual = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (!string.Equals(actual, asset.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                file.Close();
                File.Delete(partial);
                Log.Warn($"Update download {asset.Name} failed its check: SHA-256 {actual}, expected {asset.Sha256}.");
                throw new IOException("The downloaded file didn't match the published one, so it was not installed.");
            }
        }

        File.Move(partial, target, overwrite: true);
        return target;
    }

    /// <summary>
    /// Starts the update. The caller must exit the app right after, so the installer (or the new exe) can take over.
    /// The release notes are kept, so the new version can show what's new once it starts.
    /// </summary>
    public static void Apply(string downloaded, ReleaseInfo release)
    {
        SaveState(LoadState() with
        {
            WhatsNew = new PendingNotes
            {
                Tag = release.Tag,
                Title = release.Title,
                Notes = release.Notes,
                PageUrl = release.PageUrl,
                PublishedAt = release.PublishedAt,
                FromVersion = CurrentVersion.ToString(),
            },
        });

        if (downloaded.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            // /passive: a progress bar and no questions. The installer reopens the app when it is done.
            Process.Start(new ProcessStartInfo("msiexec.exe", $"/i \"{downloaded}\" /passive /norestart") { UseShellExecute = true });
            return;
        }

        // Portable: Windows lets a running exe be renamed, so move it aside and put the new one in its place.
        string current = Environment.ProcessPath ?? throw new InvalidOperationException("The app's location is unknown.");
        string old = current + ".old";
        File.Delete(old);
        File.Move(current, old);
        try
        {
            File.Move(downloaded, current);
        }
        catch
        {
            File.Move(old, current); // put the working copy back
            throw;
        }

        Process.Start(new ProcessStartInfo(current, "--tray") { UseShellExecute = false });
    }

    /// <summary>
    /// The notes of the update that was just installed, once: when this copy is that version. Notes of an update that
    /// didn't go through (still older here) wait; notes of an older one are dropped.
    /// </summary>
    public static (ReleaseInfo Release, Version? From)? TakeWhatsNew()
    {
        var state = LoadState();
        if (state.WhatsNew is not { } pending || !ReleaseInfo.TryParseVersion(pending.Tag, out var version))
        {
            return null;
        }

        if (ReleaseInfo.IsNewer(version, CurrentVersion))
        {
            return null; // not installed (yet)
        }

        SaveState(state with { WhatsNew = null });
        if (ReleaseInfo.IsNewer(CurrentVersion, version))
        {
            return null; // an even newer version is running now
        }

        var release = new ReleaseInfo(
            version, pending.Tag ?? string.Empty, pending.Title ?? pending.Tag ?? string.Empty, pending.Notes ?? string.Empty,
            pending.PageUrl ?? ReleasesPage, Installer: null, Portable: null, pending.PublishedAt);
        return (release, Version.TryParse(pending.FromVersion, out var from) ? from : null);
    }

    /// <summary>Removes what an earlier update left behind (the old portable exe, downloaded files).</summary>
    public static void CleanUp()
    {
        try
        {
            if (Environment.ProcessPath is { } path && File.Exists(path + ".old"))
            {
                File.Delete(path + ".old");
            }

            if (Directory.Exists(DownloadFolder))
            {
                Directory.Delete(DownloadFolder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still in use (the installer may be finishing); next start tries again.
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"DynamicScreenshot-Updater/{CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static UpdateState LoadState()
    {
        try
        {
            return File.Exists(StatePath)
                ? JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(StatePath)) ?? new UpdateState()
                : new UpdateState();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UpdateState();
        }
    }

    private static void SaveState(UpdateState state)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("Could not save the update check state.", ex);
        }
    }

    private sealed record UpdateState
    {
        public DateTime LastCheckUtc { get; init; }

        public string? SkippedTag { get; init; }

        /// <summary>Notes of the update being installed, shown by the new version when it first starts.</summary>
        public PendingNotes? WhatsNew { get; init; }
    }

    private sealed record PendingNotes
    {
        public string? Tag { get; init; }

        public string? Title { get; init; }

        public string? Notes { get; init; }

        public string? PageUrl { get; init; }

        public DateTimeOffset? PublishedAt { get; init; }

        public string? FromVersion { get; init; }
    }
}
