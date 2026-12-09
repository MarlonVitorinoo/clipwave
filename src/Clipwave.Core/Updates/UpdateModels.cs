namespace Clipwave.Core.Updates;

/// <summary>One downloadable file attached to a release.</summary>
public sealed record UpdateAsset(string Name, string DownloadUrl, long Size, string? Digest)
{
    /// <summary>Hex SHA-256 from a <c>sha256:...</c> digest, or null when the release has none.</summary>
    public string? Sha256
    {
        get
        {
            const string prefix = "sha256:";
            if (Digest is null || !Digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var hash = Digest[prefix.Length..].Trim().ToLowerInvariant();
            return hash.Length == 64 && hash.All(Uri.IsHexDigit) ? hash : null;
        }
    }
}

/// <summary>A parsed GitHub-style release payload.</summary>
public sealed record UpdateRelease(
    UpdateVersion Version,
    string TagName,
    string Name,
    string Notes,
    string HtmlUrl,
    IReadOnlyList<UpdateAsset> Assets);

/// <summary>The release and the asset chosen for this machine.</summary>
public sealed record UpdateCheck(
    UpdateRelease Release,
    UpdateAsset Asset,
    UpdateAsset? ChecksumAsset,
    bool IsNewer)
{
    /// <summary>False means the UI must ask for explicit confirmation before downloading.</summary>
    public bool HasVerifiedHash => Asset.Sha256 is not null || ChecksumAsset is not null;
}

/// <summary>Download snapshot for the progress bar.</summary>
public readonly record struct UpdateProgress(
    long BytesReceived,
    long? TotalBytes,
    double BytesPerSecond,
    TimeSpan? Eta)
{
    public double Percent =>
        TotalBytes is > 0 ? Math.Min(100, BytesReceived * 100.0 / TotalBytes.Value) : 0;
}

/// <summary>A failure with a message meant to be shown to the user as-is.</summary>
public sealed class UpdateException : Exception
{
    public UpdateException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
