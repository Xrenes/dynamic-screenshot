using System.Text;
using System.Text.RegularExpressions;

namespace DynamicScreenshot.Core.Updates;

/// <summary>What a section of release notes is about; decides its color and icon in the app.</summary>
public enum NoteKind
{
    /// <summary>No recognizable topic (or notes without headings).</summary>
    General,
    New,
    Improved,
    Fixed,

    /// <summary>Something to watch out for: known issues, breaking or removed things, security.</summary>
    Notice,
}

public enum NoteSpanStyle
{
    Plain,
    Bold,
    Italic,
    Code,
    Link,
}

/// <summary>A run of text inside a note, with its formatting. <see cref="Url"/> is set for links (http/https only).</summary>
public sealed record NoteSpan(string Text, NoteSpanStyle Style = NoteSpanStyle.Plain, string? Url = null);

/// <summary>One bullet point, or a short paragraph when <see cref="IsBullet"/> is false.</summary>
public sealed record NoteItem(IReadOnlyList<NoteSpan> Spans, bool IsBullet)
{
    public string PlainText => string.Concat(Spans.Select(span => span.Text));
}

/// <summary>A titled group of notes. The title is empty for text that came before any heading.</summary>
public sealed record NoteSection(string Title, NoteKind Kind, IReadOnlyList<NoteItem> Items);

/// <summary>
/// Turns the Markdown of a GitHub release into sections the app can show as a tidy feature list. It understands
/// hand-written notes (## New / ## Fixed …), "Keep a Changelog" headings and GitHub's generated notes, and leaves
/// out what only makes sense on the web page: download tables, install steps, contributor lists, images and HTML.
/// </summary>
public static partial class ReleaseNotes
{
    /// <summary>Headings whose sections are left out (they describe the GitHub page, not the app).</summary>
    private static readonly string[] SkippedTitles =
        ["download", "downloads", "install", "installation", "how to install", "installing", "assets", "checksums",
         "sha256", "new contributors", "contributors"];

    private static readonly (NoteKind Kind, string[] Words)[] KindWords =
    [
        (NoteKind.New, ["new", "add", "feature", "highlight", "introduc"]),
        (NoteKind.Improved, ["improve", "enhance", "better", "performance", "faster", "polish", "tweak", "changed"]),
        (NoteKind.Fixed, ["fix", "bug", "resolved", "patch"]),
        (NoteKind.Notice, ["known issue", "breaking", "removed", "deprecat", "security", "important", "heads up", "caution", "warning", "notice"]),
    ];

    public static IReadOnlyList<NoteSection> Parse(string? markdown)
    {
        var sections = new List<NoteSection>();
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return sections;
        }

        string title = string.Empty;
        var kind = NoteKind.General;
        bool skipping = false;
        var items = new List<NoteItem>();
        var paragraph = new StringBuilder();
        StringBuilder? bullet = null;

        void FlushText()
        {
            if (bullet is not null)
            {
                AddItem(items, bullet.ToString(), isBullet: true);
                bullet = null;
            }

            if (paragraph.Length > 0)
            {
                AddItem(items, paragraph.ToString(), isBullet: false);
                paragraph.Clear();
            }
        }

        void CloseSection()
        {
            FlushText();
            if (!skipping && items.Count > 0)
            {
                sections.Add(new NoteSection(title, kind, items.ToArray()));
            }

            items.Clear();
        }

        foreach (string raw in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            string line = raw.TrimEnd();
            string text = line.Trim();
            if (text.Length == 0)
            {
                FlushText();
                continue;
            }

            if (TryHeading(text, out string heading))
            {
                CloseSection();
                title = CleanTitle(heading);
                (kind, skipping) = Classify(title);
                continue;
            }

            if (IsDecoration(text))
            {
                FlushText(); // tables, rules, images, HTML: nothing to show in the app
                continue;
            }

            if (text.StartsWith('>'))
            {
                text = text.TrimStart('>').Trim(); // a quoted note reads as an ordinary paragraph
            }

            var bulletMatch = BulletPattern().Match(text);
            if (bulletMatch.Success)
            {
                FlushText();
                bullet = new StringBuilder(bulletMatch.Groups["text"].Value);
            }
            else if (bullet is not null && char.IsWhiteSpace(line[0]))
            {
                bullet.Append(' ').Append(text); // an indented line continues the bullet above
            }
            else
            {
                if (bullet is not null)
                {
                    FlushText();
                }

                if (paragraph.Length > 0)
                {
                    paragraph.Append(' ');
                }

                paragraph.Append(text);
            }
        }

        CloseSection();
        return sections;
    }

    /// <summary>Splits a line into plain, bold, italic, code and link runs (Markdown markers removed).</summary>
    public static IReadOnlyList<NoteSpan> ParseInline(string text)
    {
        var spans = new List<NoteSpan>();
        int index = 0;
        foreach (Match match in InlinePattern().Matches(text))
        {
            if (match.Index > index)
            {
                spans.Add(new NoteSpan(text[index..match.Index]));
            }

            spans.Add(ToSpan(match));
            index = match.Index + match.Length;
        }

        if (index < text.Length)
        {
            spans.Add(new NoteSpan(text[index..]));
        }

        return Merge(spans);
    }

    private static NoteSpan ToSpan(Match match)
    {
        if (match.Groups["code"].Success)
        {
            return new NoteSpan(match.Groups["code"].Value, NoteSpanStyle.Code);
        }

        if (match.Groups["bold"].Success)
        {
            return new NoteSpan(StripMarkers(match.Groups["bold"].Value), NoteSpanStyle.Bold);
        }

        if (match.Groups["bold2"].Success)
        {
            return new NoteSpan(StripMarkers(match.Groups["bold2"].Value), NoteSpanStyle.Bold);
        }

        if (match.Groups["label"].Success)
        {
            string url = match.Groups["href"].Value;
            string label = StripMarkers(match.Groups["label"].Value);
            return IsWebAddress(url) ? new NoteSpan(label, NoteSpanStyle.Link, url) : new NoteSpan(label);
        }

        if (match.Groups["url"].Success)
        {
            string url = match.Groups["url"].Value.TrimEnd('.', ',', ';', ':');
            var issue = IssuePattern().Match(url);
            return new NoteSpan(issue.Success ? "#" + issue.Groups["number"].Value : url, NoteSpanStyle.Link, url);
        }

        return new NoteSpan(match.Groups["italic"].Value, NoteSpanStyle.Italic);
    }

    private static void AddItem(List<NoteItem> items, string text, bool isBullet)
    {
        text = GeneratedCredit().Replace(text, string.Empty); // "… by @name in https://github.com/…/pull/12"
        text = TaskBox().Replace(text, string.Empty).Trim();   // "[x] " checklist boxes
        if (text.Length == 0 || StripMarkers(text).StartsWith("Full Changelog", StringComparison.OrdinalIgnoreCase))
        {
            return; // GitHub's compare link: the window links to the release page already
        }

        items.Add(new NoteItem(ParseInline(text), isBullet));
    }

    private static bool TryHeading(string text, out string heading)
    {
        var match = HeadingPattern().Match(text);
        if (match.Success)
        {
            heading = match.Groups["title"].Value;
            return true;
        }

        match = BoldHeadingPattern().Match(text); // "**Bug fixes**" alone on a line works as a heading too
        heading = match.Success ? match.Groups["title"].Value : string.Empty;
        return match.Success;
    }

    private static bool IsDecoration(string text) =>
        text.StartsWith('|')
        || RulePattern().IsMatch(text)
        || text.StartsWith("![", StringComparison.Ordinal)
        || (text.StartsWith('<') && text.EndsWith('>'));

    /// <summary>"## ✨ New features:" → "New features" (the app shows its own icon).</summary>
    private static string CleanTitle(string title)
    {
        string text = StripMarkers(title).Trim();
        int start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start]))
        {
            start++;
        }

        return text[start..].TrimEnd(':', ' ');
    }

    /// <summary>The topic whose keyword appears first in the title wins: "Fixes and improvements" is about fixes.</summary>
    private static (NoteKind Kind, bool Skip) Classify(string title)
    {
        string text = title.ToLowerInvariant();
        if (SkippedTitles.Contains(text) || text.StartsWith("download", StringComparison.Ordinal))
        {
            return (NoteKind.General, true);
        }

        var best = NoteKind.General;
        int bestIndex = int.MaxValue;
        foreach (var (kind, words) in KindWords)
        {
            foreach (string word in words)
            {
                int index = text.IndexOf(word, StringComparison.Ordinal);
                if (index >= 0 && index < bestIndex)
                {
                    best = kind;
                    bestIndex = index;
                }
            }
        }

        return (best, false);
    }

    private static string StripMarkers(string text) => text.Replace("**", string.Empty, StringComparison.Ordinal)
        .Replace("__", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal);

    private static bool IsWebAddress(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>Joins neighbouring runs with the same style (left behind by removed markers).</summary>
    private static List<NoteSpan> Merge(List<NoteSpan> spans)
    {
        var merged = new List<NoteSpan>(spans.Count);
        foreach (var span in spans.Where(span => span.Text.Length > 0))
        {
            if (merged.Count > 0 && merged[^1].Style == span.Style && span.Style is not NoteSpanStyle.Link)
            {
                merged[^1] = merged[^1] with { Text = merged[^1].Text + span.Text };
            }
            else
            {
                merged.Add(span);
            }
        }

        return merged;
    }

    [GeneratedRegex(@"^#{1,6}\s+(?<title>.+?)\s*#*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^\*\*(?<title>[^*]+?):?\*\*:?$")]
    private static partial Regex BoldHeadingPattern();

    [GeneratedRegex(@"^(?:[-*+]|\d{1,3}[.)])\s+(?<text>.*)$")]
    private static partial Regex BulletPattern();

    [GeneratedRegex(@"^(?:-{3,}|\*{3,}|_{3,})$")]
    private static partial Regex RulePattern();

    [GeneratedRegex(@"\s+by\s+@[\w-]+(?:\s+in\s+https?://\S+)?\s*$")]
    private static partial Regex GeneratedCredit();

    [GeneratedRegex(@"^\[[ xX]\]\s+")]
    private static partial Regex TaskBox();

    [GeneratedRegex(@"github\.com/[^/\s]+/[^/\s]+/(?:pull|issues)/(?<number>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex IssuePattern();

    [GeneratedRegex(
        @"`(?<code>[^`]+)`"
        + @"|\*\*(?<bold>.+?)\*\*"
        + @"|(?<![\w_])__(?<bold2>.+?)__(?![\w_])"
        + @"|\[(?<label>[^\]]+)\]\((?<href>[^)\s]+)\)"
        + @"|(?<url>https?://[^\s<>()]+)"
        + @"|(?<![\w*])\*(?!\s)(?<italic>[^*\n]+?)(?<!\s)\*(?![\w*])")]
    private static partial Regex InlinePattern();
}
