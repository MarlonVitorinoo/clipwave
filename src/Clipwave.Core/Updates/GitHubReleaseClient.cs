using System.Net;
using System.Text.Json;

namespace Clipwave.Core.Updates;

/// <summary>
/// Reads the latest release from a GitHub-compatible feed (<c>{feedUrl}/releases/latest</c>).
/// A short in-memory cache keeps startup checks and a manual check from hitting the API twice;
/// rate limits and offline runs become <see cref="UpdateException"/> messages for the UI.
/// </summary>
public sealed class GitHubReleaseClient : IDisposable
{
    public const string UserAgent = "Clipwave-Updater/1.0 (+https://github.com/japaflowstudio/clipwave)";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private string? _cachedFeed;
    private DateTimeOffset _cachedAt;
    private UpdateRelease? _cachedRelease;

    public GitHubReleaseClient(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _ownsHttp = http is null;
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }
    }

    public async Task<UpdateRelease> GetLatestAsync(string feedUrl, CancellationToken ct = default)
    {
        var feed = NormalizeFeed(feedUrl);
        if (_cachedRelease is not null &&
            string.Equals(_cachedFeed, feed, StringComparison.OrdinalIgnoreCase) &&
            DateTimeOffset.UtcNow - _cachedAt < CacheDuration)
        {
            return _cachedRelease;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var response = await _http.GetAsync($"{feed}/releases/latest", timeout.Token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                throw new UpdateException("O GitHub limitou as verificações por agora. Tente de novo em alguns minutos.");
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new UpdateException("Feed de atualizações não encontrado. Confira o endereço nas configurações.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateException($"O servidor de atualizações respondeu {(int)response.StatusCode}.");
            }

            var json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            var release = ParseRelease(json);
            _cachedFeed = feed;
            _cachedAt = DateTimeOffset.UtcNow;
            _cachedRelease = release;
            return release;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new UpdateException("O servidor de atualizações demorou demais para responder.");
        }
        catch (HttpRequestException error)
        {
            throw new UpdateException("Sem conexão com o servidor de atualizações.", error);
        }
    }

    /// <summary>Accepts <c>https://api.github.com/repos/owner/repo</c> (trailing slash ok).</summary>
    public static string NormalizeFeed(string feedUrl)
    {
        var feed = feedUrl?.Trim().TrimEnd('/') ?? "";
        if (!Uri.TryCreate(feed, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new UpdateException("Endereço do feed de atualizações inválido. Use uma URL http(s) completa.");
        }

        return feed;
    }

    public static UpdateRelease ParseRelease(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException error)
        {
            throw new UpdateException("A resposta do feed não é um JSON válido.", error);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new UpdateException("A resposta do feed não é um objeto de release.");
            }

            var tag = ReadString(root, "tag_name");
            if (string.IsNullOrWhiteSpace(tag) || !UpdateVersion.TryParse(tag, out var version))
            {
                throw new UpdateException($"A release não tem uma tag de versão válida (visto: '{tag}').");
            }

            var assets = new List<UpdateAsset>();
            if (root.TryGetProperty("assets", out var assetsElement) && assetsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in assetsElement.EnumerateArray())
                {
                    var name = ReadString(item, "name");
                    var url = ReadString(item, "browser_download_url");
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                    {
                        continue;
                    }

                    var size = item.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var value)
                        ? value
                        : 0;
                    assets.Add(new UpdateAsset(name, url, size, ReadString(item, "digest")));
                }
            }

            return new UpdateRelease(
                version,
                tag!,
                ReadString(root, "name") ?? tag!,
                ReadString(root, "body") ?? "",
                ReadString(root, "html_url") ?? "",
                assets);
        }
    }

    /// <summary>
    /// Prefers <c>clipwave-win-x64-&lt;version&gt;.zip</c>, falls back to the first zip, and finds
    /// the matching <c>.sha256</c> asset when the zip itself carries no digest.
    /// </summary>
    public static (UpdateAsset Asset, UpdateAsset? ChecksumAsset) SelectAsset(UpdateRelease release)
    {
        var expected = $"clipwave-win-x64-{release.Version}.zip";
        var zip = release.Assets.FirstOrDefault(a => string.Equals(a.Name, expected, StringComparison.OrdinalIgnoreCase))
                  ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                  ?? throw new UpdateException("A release não tem um pacote .zip para Windows.");

        if (zip.Name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateException("A release só tem arquivos de checksum, sem o pacote .zip.");
        }

        UpdateAsset? checksum = null;
        if (zip.Sha256 is null)
        {
            checksum = release.Assets.FirstOrDefault(a =>
                           string.Equals(a.Name, zip.Name + ".sha256", StringComparison.OrdinalIgnoreCase))
                       ?? release.Assets.FirstOrDefault(a =>
                           a.Name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase) &&
                           a.Name.StartsWith(zip.Name, StringComparison.OrdinalIgnoreCase));
        }

        return (zip, checksum);
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
