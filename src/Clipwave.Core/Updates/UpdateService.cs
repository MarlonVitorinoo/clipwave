using Clipwave.Core.Storage;

namespace Clipwave.Core.Updates;

/// <summary>
/// Headless update flow over the storage paths: check the feed, pick the asset, download it
/// (with checksum when one is published) and stage it. The WPF layer only adds state and UI.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private readonly AppPaths _paths;
    private readonly GitHubReleaseClient _releases;
    private readonly UpdateDownloader _downloader;
    private readonly bool _ownsClients;

    public UpdateService(AppPaths paths, GitHubReleaseClient? releases = null, UpdateDownloader? downloader = null)
    {
        _paths = paths;
        _releases = releases ?? new GitHubReleaseClient();
        _downloader = downloader ?? new UpdateDownloader();
        _ownsClients = releases is null || downloader is null;
    }

    /// <summary>Downloads, staging folders and the apply script all live here (never on C:).</summary>
    public string UpdatesDirectory => Path.Combine(_paths.Cache, "updates");

    public async Task<UpdateCheck> CheckAsync(string feedUrl, UpdateVersion current, CancellationToken ct = default)
    {
        var release = await _releases.GetLatestAsync(feedUrl, ct).ConfigureAwait(false);
        var (asset, checksum) = GitHubReleaseClient.SelectAsset(release);
        return new UpdateCheck(release, asset, checksum, release.Version.IsNewerThan(current));
    }

    /// <summary>Downloads the zip (fetching the .sha256 sidecar first when needed) and returns its path.</summary>
    public async Task<string> DownloadAsync(UpdateCheck check, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        var zipPath = Path.Combine(UpdatesDirectory, check.Asset.Name);
        var sha256 = check.Asset.Sha256;
        if (sha256 is null && check.ChecksumAsset is { } checksumAsset)
        {
            var checksumPath = Path.Combine(UpdatesDirectory, checksumAsset.Name);
            await _downloader
                .DownloadAsync(checksumAsset.DownloadUrl, checksumPath, expectedSize: null, expectedSha256: null, progress: null, ct)
                .ConfigureAwait(false);
            var text = await File.ReadAllTextAsync(checksumPath, ct).ConfigureAwait(false);
            sha256 = ParseChecksum(text)
                     ?? throw new UpdateException("O arquivo SHA-256 publicado é inválido.");
        }

        var expectedSize = check.Asset.Size > 0 ? check.Asset.Size : (long?)null;
        await _downloader
            .DownloadAsync(check.Asset.DownloadUrl, zipPath, expectedSize, sha256, progress, ct)
            .ConfigureAwait(false);
        return zipPath;
    }

    /// <summary>Extracts a downloaded zip into <c>updates/staging-&lt;version&gt;</c>.</summary>
    public string Stage(string zipPath, UpdateVersion version) =>
        UpdatePackage.Extract(zipPath, UpdatesDirectory, version);

    /// <summary>First token of a sha256sum file ("hash  file" or a bare hash).</summary>
    public static string? ParseChecksum(string content)
    {
        var token = content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token is { Length: 64 } && token.All(Uri.IsHexDigit) ? token.ToLowerInvariant() : null;
    }

    public void Dispose()
    {
        if (_ownsClients)
        {
            _releases.Dispose();
            _downloader.Dispose();
        }
    }
}
