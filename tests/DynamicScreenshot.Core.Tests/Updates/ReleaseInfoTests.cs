using DynamicScreenshot.Core.Updates;

namespace DynamicScreenshot.Core.Tests.Updates;

public sealed class ReleaseInfoTests
{
    private const string Latest = """
        {
          "tag_name": "v1.2.0",
          "name": "Dynamic Screenshot 1.2.0",
          "html_url": "https://github.com/owner/repo/releases/tag/v1.2.0",
          "draft": false,
          "prerelease": false,
          "published_at": "2026-12-05T05:06:27Z",
          "body": "## What's new\r\n- Faster stitching",
          "assets": [
            { "name": "DynamicScreenshot-1.2.0-portable.exe", "size": 100, "browser_download_url": "https://example.test/p.exe" },
            { "name": "DynamicScreenshot-1.2.0-setup.msi", "size": 90, "digest": "sha256:1F585BE64AACE12D31C8E2FE64182127A7CF4CFE6A2469036639A93A9E5BF62A", "browser_download_url": "https://example.test/s.msi" },
            { "name": "DynamicScreenshot-1.2.0-setup.wixpdb", "size": 1, "browser_download_url": "https://example.test/x" }
          ]
        }
        """;

    [Fact]
    public void TryParse_ReadsVersionNotesAndBothDownloads()
    {
        Assert.True(ReleaseInfo.TryParse(Latest, out var release));

        Assert.Equal(new Version(1, 2, 0, 0), release!.Version);
        Assert.Equal("Dynamic Screenshot 1.2.0", release.Title);
        Assert.Equal("## What's new\n- Faster stitching", release.Notes);
        Assert.Equal("https://example.test/s.msi", release.Installer?.Url);
        Assert.Equal(90, release.Installer?.Size);
        Assert.Equal("1f585be64aace12d31c8e2fe64182127a7cf4cfe6a2469036639a93a9e5bf62a", release.Installer?.Sha256);
        Assert.Null(release.Portable?.Sha256); // no digest given
        Assert.Equal("https://example.test/p.exe", release.Portable?.Url);
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 5, 6, 27, TimeSpan.Zero), release.PublishedAt);
    }

    [Theory]
    [InlineData("""{ "tag_name": "v2.0.0", "draft": true }""")]
    [InlineData("""{ "tag_name": "v2.0.0", "prerelease": true }""")]
    [InlineData("""{ "tag_name": "nightly" }""")]
    [InlineData("not json")]
    [InlineData("")]
    public void TryParse_RefusesWhatIsNotAReleasedVersion(string json)
    {
        Assert.False(ReleaseInfo.TryParse(json, out _));
    }

    [Fact]
    public void TryParse_IgnoresDownloadsThatAreNotHttps()
    {
        string json = """{ "tag_name": "1.1", "assets": [ { "name": "a-setup.msi", "browser_download_url": "http://x/a.msi" } ] }""";

        Assert.True(ReleaseInfo.TryParse(json, out var release));
        Assert.Null(release!.Installer);
    }

    [Theory]
    [InlineData("v1.0.1", "1.0.0", true)]
    [InlineData("1.1", "1.0.9", true)]
    [InlineData("v1.0", "1.0.0", false)]
    [InlineData("v1.0.0", "1.0.0.0", false)]
    [InlineData("v0.9.9", "1.0.0", false)]
    public void IsNewer_ComparesVersionsWhateverTheirForm(string tag, string current, bool expected)
    {
        Assert.True(ReleaseInfo.TryParseVersion(tag, out var candidate));

        Assert.Equal(expected, ReleaseInfo.IsNewer(candidate, Version.Parse(current)));
    }
}
