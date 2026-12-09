using Clipwave.Core.Updates;
using Xunit;

namespace Clipwave.Tests;

public sealed class GitHubReleaseClientTests
{
    private const string ReleaseJson = """
    {
      "tag_name": "v0.3.0",
      "name": "Clipwave 0.3.0",
      "body": "## Novidades\n- Download com progresso\n- Reinício automático",
      "html_url": "https://github.com/japaflowstudio/clipwave/releases/tag/v0.3.0",
      "prerelease": false,
      "assets": [
        {
          "name": "clipwave-win-x64-0.3.0.zip.sha256",
          "browser_download_url": "https://example.test/download/clipwave-win-x64-0.3.0.zip.sha256",
          "size": 100
        },
        {
          "name": "clipwave-win-x64-0.3.0.zip",
          "browser_download_url": "https://example.test/download/clipwave-win-x64-0.3.0.zip",
          "size": 12345678,
          "digest": "sha256:ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789"
        },
        {
          "name": "notes.txt",
          "browser_download_url": "https://example.test/download/notes.txt",
          "size": 10
        }
      ]
    }
    """;

    [Fact]
    public void Parses_the_release_fields()
    {
        var release = GitHubReleaseClient.ParseRelease(ReleaseJson);

        Assert.Equal(UpdateVersion.Parse("0.3.0"), release.Version);
        Assert.Equal("v0.3.0", release.TagName);
        Assert.Equal("Clipwave 0.3.0", release.Name);
        Assert.Contains("Reinício automático", release.Notes);
        Assert.Equal("https://github.com/japaflowstudio/clipwave/releases/tag/v0.3.0", release.HtmlUrl);
        Assert.Equal(3, release.Assets.Count);
        Assert.Equal(12345678, release.Assets[1].Size);
        Assert.Equal("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789", release.Assets[1].Sha256);
    }

    [Fact]
    public void Missing_tag_is_a_friendly_error()
    {
        Assert.Throws<UpdateException>(() => GitHubReleaseClient.ParseRelease("""{ "name": "sem tag" }"""));
        Assert.Throws<UpdateException>(() => GitHubReleaseClient.ParseRelease("not json"));
    }

    [Fact]
    public void Selects_the_expected_asset_by_name()
    {
        var release = GitHubReleaseClient.ParseRelease(ReleaseJson);

        var (asset, checksum) = GitHubReleaseClient.SelectAsset(release);

        Assert.Equal("clipwave-win-x64-0.3.0.zip", asset.Name);
        Assert.NotNull(asset.Sha256);
        Assert.Null(checksum); // digest present, the sidecar is not needed
    }

    [Fact]
    public void Falls_back_to_the_first_zip_and_finds_the_sha256_sidecar()
    {
        var release = GitHubReleaseClient.ParseRelease("""
        {
          "tag_name": "v2.0.0",
          "assets": [
            { "name": "readme.txt", "browser_download_url": "https://example.test/readme.txt", "size": 1 },
            { "name": "clipwave-other.zip", "browser_download_url": "https://example.test/other.zip", "size": 2 },
            { "name": "clipwave-other.zip.sha256", "browser_download_url": "https://example.test/other.zip.sha256", "size": 64 }
          ]
        }
        """);

        var (asset, checksum) = GitHubReleaseClient.SelectAsset(release);

        Assert.Equal("clipwave-other.zip", asset.Name);
        Assert.Null(asset.Sha256);
        Assert.Equal("clipwave-other.zip.sha256", checksum?.Name);
    }

    [Fact]
    public void No_zip_at_all_is_a_friendly_error()
    {
        var release = GitHubReleaseClient.ParseRelease("""
        { "tag_name": "v1.0.0", "assets": [ { "name": "a.exe", "browser_download_url": "https://example.test/a.exe" } ] }
        """);

        Assert.Throws<UpdateException>(() => GitHubReleaseClient.SelectAsset(release));
    }

    [Fact]
    public void Asset_without_digest_and_without_sidecar_is_unverified()
    {
        var release = GitHubReleaseClient.ParseRelease("""
        {
          "tag_name": "v1.0.0",
          "assets": [ { "name": "clipwave-win-x64-1.0.0.zip", "browser_download_url": "https://example.test/a.zip" } ]
        }
        """);

        var (asset, checksum) = GitHubReleaseClient.SelectAsset(release);

        Assert.Null(checksum);
        Assert.False(new UpdateCheck(release, asset, checksum, true).HasVerifiedHash);
    }

    [Theory]
    [InlineData("ftp://example.test/feed")]
    [InlineData("not a url")]
    [InlineData("")]
    public void Invalid_feed_urls_are_rejected(string feed)
    {
        Assert.Throws<UpdateException>(() => GitHubReleaseClient.NormalizeFeed(feed));
    }

    [Fact]
    public void Feed_url_is_trimmed()
    {
        Assert.Equal("https://api.github.com/repos/o/r", GitHubReleaseClient.NormalizeFeed(" https://api.github.com/repos/o/r/ "));
    }
}
