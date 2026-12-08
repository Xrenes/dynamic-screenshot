using DynamicScreenshot.Core.Updates;

namespace DynamicScreenshot.Core.Tests.Updates;

public sealed class ReleaseNotesTests
{
    /// <summary>The notes of the real v1.0.0 release: a download table for the web page, then the features.</summary>
    private const string FirstRelease = """
        ## Download

        | | File | |
        |---|---|---|
        | **Click and run** | `DynamicScreenshot-1.0.0-portable.exe` | One file, nothing to install. |
        | **Windows installer** | `DynamicScreenshot-1.0.0-setup.msi` | Installs for your user (no admin). |

        Windows 10 (2004) or later, 64-bit. Windows SmartScreen may warn: click **More info › Run anyway**.

        ## Highlights
        - Select an area with Alt + S, unlock scrolling and scroll: the app stitches one long (or wide) screenshot.
        - Draw right on the capture; edits stick to the page while it scrolls.
        - Magnifier while adjusting corners and edges; the mouse wheel sizes tools, text and marks live.
        - Save (PNG, JPEG, PDF), copy or share from the overlay.
        """;

    [Fact]
    public void Parse_ShowsTheFeatures_AndLeavesOutTheDownloadTable()
    {
        var sections = ReleaseNotes.Parse(FirstRelease);

        var highlights = Assert.Single(sections);
        Assert.Equal("Highlights", highlights.Title);
        Assert.Equal(NoteKind.New, highlights.Kind);
        Assert.Equal(4, highlights.Items.Count);
        Assert.All(highlights.Items, item => Assert.True(item.IsBullet));
        Assert.Equal("Draw right on the capture; edits stick to the page while it scrolls.", highlights.Items[1].PlainText);
        Assert.DoesNotContain(sections.SelectMany(s => s.Items), item => item.PlainText.Contains('|'));
    }

    [Fact]
    public void Parse_UnderstandsKeepAChangelogHeadings()
    {
        var sections = ReleaseNotes.Parse("### Added\n- Scroll lock\n### Changed\n- Faster stitching\n### Fixed\n- WhatsApp chats line up\n### Removed\n- Old toolbar");

        Assert.Equal([NoteKind.New, NoteKind.Improved, NoteKind.Fixed, NoteKind.Notice], sections.Select(s => s.Kind));
    }

    [Fact]
    public void Parse_CleansUpGitHubGeneratedNotes()
    {
        string notes = """
            ## What's Changed
            * Faster stitching by @someone in https://github.com/owner/repo/pull/4
            * Sharper selection frame by @someone in https://github.com/owner/repo/pull/5

            ## New Contributors
            * @friend made their first contribution in https://github.com/owner/repo/pull/3

            **Full Changelog**: https://github.com/owner/repo/compare/v1.0.0...v1.1.0
            """;

        var section = Assert.Single(ReleaseNotes.Parse(notes));

        Assert.Equal("What's Changed", section.Title);
        Assert.Equal(["Faster stitching", "Sharper selection frame"], section.Items.Select(i => i.PlainText));
    }

    [Theory]
    [InlineData("## ✨ New features", "New features", NoteKind.New)]
    [InlineData("## 🐛 Bug fixes and improvements", "Bug fixes and improvements", NoteKind.Fixed)]
    [InlineData("## Improvements and fixes:", "Improvements and fixes", NoteKind.Improved)]
    [InlineData("## Known issues", "Known issues", NoteKind.Notice)]
    [InlineData("## Release notes", "Release notes", NoteKind.General)]
    [InlineData("**Bug fixes**", "Bug fixes", NoteKind.Fixed)]
    public void Parse_TitlesAndClassifiesSections(string heading, string title, NoteKind kind)
    {
        var section = Assert.Single(ReleaseNotes.Parse(heading + "\n- something"));

        Assert.Equal(title, section.Title);
        Assert.Equal(kind, section.Kind);
    }

    [Fact]
    public void Parse_KeepsTextBeforeAnyHeading_AndJoinsWrappedLines()
    {
        var section = Assert.Single(ReleaseNotes.Parse("A smaller update,\nmostly polish.\n\n- First item\n  that wraps\n- Second item"));

        Assert.Equal(string.Empty, section.Title);
        Assert.Equal(NoteKind.General, section.Kind);
        Assert.False(section.Items[0].IsBullet);
        Assert.Equal("A smaller update, mostly polish.", section.Items[0].PlainText);
        Assert.Equal("First item that wraps", section.Items[1].PlainText);
        Assert.Equal("Second item", section.Items[2].PlainText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("## Download\n| a | b |\n|---|---|\n\nGet it below.")]
    [InlineData("<img src=\"x.png\">\n![shot](x.png)\n---")]
    public void Parse_ReturnsNothing_WhenThereIsNothingToShow(string notes)
    {
        Assert.Empty(ReleaseNotes.Parse(notes));
    }

    [Fact]
    public void ParseInline_ReadsBoldCodeItalicAndLinks()
    {
        var spans = ReleaseNotes.ParseInline("Press **Alt + S** or `Ctrl`, *then* see [the guide](https://example.test/guide) and https://github.com/o/r/issues/7");

        Assert.Equal(
            [
                new NoteSpan("Press "),
                new NoteSpan("Alt + S", NoteSpanStyle.Bold),
                new NoteSpan(" or "),
                new NoteSpan("Ctrl", NoteSpanStyle.Code),
                new NoteSpan(", "),
                new NoteSpan("then", NoteSpanStyle.Italic),
                new NoteSpan(" see "),
                new NoteSpan("the guide", NoteSpanStyle.Link, "https://example.test/guide"),
                new NoteSpan(" and "),
                new NoteSpan("#7", NoteSpanStyle.Link, "https://github.com/o/r/issues/7"),
            ],
            spans);
    }

    [Theory]
    [InlineData("5 * 3 * 2 = 30")]
    [InlineData("snake_case_name and a__b")]
    [InlineData("[click](javascript:alert(1))")]
    public void ParseInline_LeavesOrdinaryTextAlone_AndNeverLinksUnsafeAddresses(string text)
    {
        var spans = ReleaseNotes.ParseInline(text);

        Assert.DoesNotContain(spans, span => span.Style is NoteSpanStyle.Link or NoteSpanStyle.Italic or NoteSpanStyle.Bold);
    }
}
