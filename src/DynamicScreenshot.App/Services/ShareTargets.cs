using System.Diagnostics;
using Microsoft.Win32;

namespace DynamicScreenshot.App.Services;

/// <summary>A place to share a screenshot: its app (by link scheme, when installed) or else its website.</summary>
/// <param name="Scheme">The app's link scheme ("whatsapp"), or null when there is no app to open.</param>
/// <param name="Mark">The short letters on its round badge.</param>
/// <param name="Color">The badge color (#RRGGBB).</param>
internal sealed record ShareTarget(string Id, string Name, string? Scheme, string AppLink, string WebLink, string Mark, string Color);

/// <summary>
/// "Share with": opens the chosen app if it is installed, otherwise its website. No site or app accepts a picture
/// handed over in a link, so the screenshot goes to the clipboard first and is pasted there (Ctrl + V).
/// </summary>
internal static class ShareTargets
{
    public static IReadOnlyList<ShareTarget> All { get; } =
    [
        new("whatsapp", "WhatsApp", "whatsapp", "whatsapp://", "https://web.whatsapp.com/", "WA", "#25D366"),
        new("messenger", "Messenger", "fb-messenger", "fb-messenger://", "https://www.messenger.com/", "M", "#0A7CFF"),
        new("facebook", "Facebook", "fb", "fb://", "https://www.facebook.com/", "f", "#1877F2"),
        new("telegram", "Telegram", "tg", "tg://", "https://web.telegram.org/", "TG", "#229ED9"),
        new("discord", "Discord", "discord", "discord://", "https://discord.com/app", "D", "#5865F2"),
        new("teams", "Teams", "msteams", "msteams:", "https://teams.microsoft.com/", "T", "#5B5FC7"),
        new("x", "X (Twitter)", null, string.Empty, "https://x.com/compose/post", "X", "#111111"),
        new("mail", "Email", "mailto", "mailto:", "https://outlook.live.com/mail/0/deeplink/compose", "@", "#E8710A"),
    ];

    public static ShareTarget? Find(string? id) => All.FirstOrDefault(t => t.Id == id);

    /// <summary>The targets switched on in Settings (comma-separated ids), in the catalog's order.</summary>
    public static IReadOnlyList<ShareTarget> Shown(string? setting)
    {
        var ids = (setting ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        return All.Where(t => ids.Contains(t.Id)).ToList();
    }

    /// <summary>Whether this PC has an app registered for the target's link scheme.</summary>
    public static bool HasApp(ShareTarget target)
    {
        if (target.Scheme is not { } scheme)
        {
            return false;
        }

        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(scheme);
            return key is not null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Opens the app if installed, else the website. Returns true when it was the app.</summary>
    public static bool Open(ShareTarget target)
    {
        bool app = HasApp(target);
        string link = app ? target.AppLink : target.WebLink;
        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
        Log.Info($"Sharing to {target.Name} via its {(app ? "app" : "website")}.");
        return app;
    }
}
