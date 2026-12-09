using System.Diagnostics;
using System.Security.Cryptography;

namespace Clipwave.Core.Updates;

/// <summary>
/// Streams a package to disk with progress reporting. Writes to <c>&lt;file&gt;.part</c> and only
/// renames it into place after the size and SHA-256 checks pass, so a failed or cancelled
/// download can never be mistaken for a valid package.
/// </summary>
public sealed class UpdateDownloader : IDisposable
{
    private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(150);
    private const int BufferSize = 81920;

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public UpdateDownloader(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _ownsHttp = http is null;
    }

    public async Task DownloadAsync(
        string url,
        string destination,
        long? expectedSize,
        string? expectedSha256,
        IProgress<UpdateProgress>? progress,
        CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var part = destination + ".part";
        try
        {
            using var response = await _http
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateException($"O download falhou (HTTP {(int)response.StatusCode}).");
            }

            var total = response.Content.Headers.ContentLength ?? expectedSize;
            await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

            long received = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var stopwatch = Stopwatch.StartNew();
            var lastReport = TimeSpan.Zero;

            await using (var output = new FileStream(
                             part, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                var buffer = new byte[BufferSize];
                while (true)
                {
                    var read = await input.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    received += read;

                    if (progress is not null && stopwatch.Elapsed - lastReport >= ReportInterval)
                    {
                        lastReport = stopwatch.Elapsed;
                        progress.Report(Snapshot(received, total, stopwatch.Elapsed));
                    }
                }

                await output.FlushAsync(ct).ConfigureAwait(false);
            }

            if (expectedSize is > 0 && received != expectedSize.Value)
            {
                throw new UpdateException($"O pacote veio incompleto: {received} de {expectedSize} bytes.");
            }

            if (expectedSha256 is not null)
            {
                var actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                if (!string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new UpdateException("O pacote baixado não confere com o SHA-256 publicado. O download foi descartado.");
                }
            }

            File.Move(part, destination, overwrite: true);
            progress?.Report(Snapshot(received, total ?? received, stopwatch.Elapsed));
        }
        catch
        {
            TryDelete(part);
            throw;
        }
    }

    private static UpdateProgress Snapshot(long received, long? total, TimeSpan elapsed)
    {
        var speed = elapsed.TotalSeconds > 0 ? received / elapsed.TotalSeconds : 0;
        TimeSpan? eta = total is > 0 && speed > 0
            ? TimeSpan.FromSeconds(Math.Max(0, (total.Value - received) / speed))
            : null;
        return new UpdateProgress(received, total, speed, eta);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // best effort: a locked .part file is harmless, it is overwritten next time
        }
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}
