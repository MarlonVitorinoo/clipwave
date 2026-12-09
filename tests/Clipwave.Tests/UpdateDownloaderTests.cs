using System.IO.Compression;
using System.Security.Cryptography;
using Clipwave.Core.Updates;
using Xunit;

namespace Clipwave.Tests;

public sealed class UpdateDownloaderTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    /// <summary>Builds a small zip fixture in .test-tmp and returns its bytes.</summary>
    private byte[] CreateZipPayload()
    {
        var source = _dir.Sub("payload");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "Clipwave.exe"), new string('x', 4096));
        Directory.CreateDirectory(Path.Combine(source, "data"));
        File.WriteAllText(Path.Combine(source, "data", "app.txt"), "conteudo");
        var zipPath = _dir.Sub("payload.zip");
        ZipFile.CreateFromDirectory(source, zipPath);
        return File.ReadAllBytes(zipPath);
    }

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public async Task Downloads_with_progress_and_verifies_sha256()
    {
        var payload = CreateZipPayload();
        using var server = new TestHttpServer(async context =>
        {
            context.Response.ContentType = "application/zip";
            context.Response.ContentLength64 = payload.Length;
            await context.Response.OutputStream.WriteAsync(payload);
            context.Response.Close();
        });

        var destination = _dir.Sub("updates", "clipwave-win-x64-0.3.0.zip");
        var reports = new List<UpdateProgress>();
        using var downloader = new UpdateDownloader();

        await downloader.DownloadAsync(
            server.BaseUrl + "/clipwave-win-x64-0.3.0.zip",
            destination,
            payload.Length,
            Sha256(payload),
            new SyncProgress<UpdateProgress>(reports.Add),
            CancellationToken.None);

        Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
        Assert.False(File.Exists(destination + ".part"));
        Assert.NotEmpty(reports);
        Assert.All(reports, r => Assert.Equal(payload.Length, r.TotalBytes));
        Assert.Equal(100, reports[^1].Percent);
        Assert.True(reports[^1].BytesReceived >= payload.Length);
    }

    [Fact]
    public async Task Wrong_hash_fails_and_removes_the_part_file()
    {
        var payload = CreateZipPayload();
        using var server = new TestHttpServer(async context =>
        {
            context.Response.ContentLength64 = payload.Length;
            await context.Response.OutputStream.WriteAsync(payload);
            context.Response.Close();
        });

        var destination = _dir.Sub("updates", "bad.zip");
        using var downloader = new UpdateDownloader();

        var error = await Assert.ThrowsAsync<UpdateException>(() => downloader.DownloadAsync(
            server.BaseUrl + "/bad.zip",
            destination,
            payload.Length,
            new string('0', 64),
            null,
            CancellationToken.None));

        Assert.Contains("SHA-256", error.Message);
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".part"));
    }

    [Fact]
    public async Task Wrong_size_fails_and_removes_the_part_file()
    {
        var payload = CreateZipPayload();
        using var server = new TestHttpServer(async context =>
        {
            context.Response.ContentLength64 = payload.Length;
            await context.Response.OutputStream.WriteAsync(payload);
            context.Response.Close();
        });

        var destination = _dir.Sub("updates", "short.zip");
        using var downloader = new UpdateDownloader();

        await Assert.ThrowsAsync<UpdateException>(() => downloader.DownloadAsync(
            server.BaseUrl + "/short.zip",
            destination,
            payload.Length + 100,
            null,
            null,
            CancellationToken.None));

        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".part"));
    }

    [Fact]
    public async Task Cancellation_stops_the_download_and_removes_the_part_file()
    {
        // Random bytes do not compress, so the served payload is big enough for a slow trickle.
        var source = _dir.Sub("payload-large");
        Directory.CreateDirectory(source);
        File.WriteAllBytes(Path.Combine(source, "big.bin"), RandomNumberGenerator.GetBytes(2 * 1024 * 1024));
        var zipPath = _dir.Sub("payload-large.zip");
        ZipFile.CreateFromDirectory(source, zipPath);
        var payload = File.ReadAllBytes(zipPath);

        using var server = new TestHttpServer(async context =>
        {
            context.Response.ContentLength64 = payload.Length;
            try
            {
                for (var offset = 0; offset < payload.Length; offset += 64 * 1024)
                {
                    await context.Response.OutputStream.WriteAsync(payload.AsMemory(offset, Math.Min(64 * 1024, payload.Length - offset)));
                    await context.Response.OutputStream.FlushAsync();
                    await Task.Delay(15);
                }

                context.Response.Close();
            }
            catch
            {
                // the client aborted: expected for this test
            }
        });

        var destination = _dir.Sub("updates", "cancelled.zip");
        using var downloader = new UpdateDownloader();
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress<UpdateProgress>(_ => cts.Cancel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => downloader.DownloadAsync(
            server.BaseUrl + "/slow.zip",
            destination,
            payload.Length,
            null,
            progress,
            cts.Token));

        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(destination + ".part"));
    }

    [Fact]
    public async Task Http_error_is_a_friendly_message()
    {
        using var server = new TestHttpServer(context =>
        {
            context.Response.StatusCode = 500;
            context.Response.Close();
            return Task.CompletedTask;
        });

        using var downloader = new UpdateDownloader();
        var error = await Assert.ThrowsAsync<UpdateException>(() => downloader.DownloadAsync(
            server.BaseUrl + "/missing.zip",
            _dir.Sub("updates", "missing.zip"),
            null,
            null,
            null,
            CancellationToken.None));

        Assert.Contains("500", error.Message);
    }
}
