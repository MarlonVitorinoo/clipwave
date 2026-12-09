using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using Clipwave.Core.Storage;
using Clipwave.Core.Updates;
using Xunit;

namespace Clipwave.Tests;

/// <summary>
/// End-to-end over real HTTP: a local server publishes a fake release, the app flow checks,
/// downloads with progress and stages it, then the generated apply script is executed against
/// a sandbox install directory.
/// </summary>
public sealed class UpdateFlowIntegrationTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Check_download_stage_and_apply_against_a_local_release_server()
    {
        // ---- a real zip fixture (the future app build) ----
        var buildDir = _dir.Sub("build");
        Directory.CreateDirectory(buildDir);
        File.WriteAllText(Path.Combine(buildDir, "Clipwave.exe"), "fake executable");
        Directory.CreateDirectory(Path.Combine(buildDir, "data"));
        File.WriteAllText(Path.Combine(buildDir, "data", "app.txt"), "conteudo da atualizacao");
        var zipPathFixture = _dir.Sub("clipwave-win-x64-0.3.0.zip");
        ZipFile.CreateFromDirectory(buildDir, zipPathFixture);
        var zipBytes = await File.ReadAllBytesAsync(zipPathFixture);
        var zipHash = Convert.ToHexString(SHA256.HashData(zipBytes)).ToLowerInvariant();

        // ---- local release server ----
        string baseUrl = null!;
        using var server = new TestHttpServer(async context =>
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";
            if (path == "/releases/latest")
            {
                var json = $$"""
                {
                  "tag_name": "v0.3.0",
                  "name": "Clipwave 0.3.0",
                  "body": "## Novidades\n- Atualização automática",
                  "html_url": "{{baseUrl}}/release-notes",
                  "assets": [
                    {
                      "name": "clipwave-win-x64-0.3.0.zip",
                      "browser_download_url": "{{baseUrl}}/download/clipwave-win-x64-0.3.0.zip",
                      "size": {{zipBytes.Length}},
                      "digest": "sha256:{{zipHash}}"
                    }
                  ]
                }
                """;
                var body = System.Text.Encoding.UTF8.GetBytes(json);
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = body.Length;
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
                return;
            }

            if (path == "/download/clipwave-win-x64-0.3.0.zip")
            {
                context.Response.ContentType = "application/zip";
                context.Response.ContentLength64 = zipBytes.Length;
                await context.Response.OutputStream.WriteAsync(zipBytes);
                context.Response.Close();
                return;
            }

            context.Response.StatusCode = 404;
            context.Response.Close();
        });
        baseUrl = server.BaseUrl;

        // ---- the real flow ----
        var paths = AppPaths.Create(_dir.Sub("data"));
        using var service = new UpdateService(paths);
        var check = await service.CheckAsync(server.BaseUrl, UpdateVersion.Parse("0.2.0"));

        Assert.True(check.IsNewer);
        Assert.Equal(UpdateVersion.Parse("0.3.0"), check.Release.Version);
        Assert.Equal("clipwave-win-x64-0.3.0.zip", check.Asset.Name);
        Assert.True(check.HasVerifiedHash);

        var reports = new List<UpdateProgress>();
        var downloaded = await service.DownloadAsync(check, new SyncProgress<UpdateProgress>(reports.Add), CancellationToken.None);

        Assert.True(File.Exists(downloaded));
        Assert.NotEmpty(reports);
        Assert.Equal(100, reports[^1].Percent);
        Assert.Equal(zipHash, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(downloaded))).ToLowerInvariant());

        var staging = service.Stage(downloaded, check.Release.Version);
        Assert.Equal("fake executable", File.ReadAllText(Path.Combine(staging, "Clipwave.exe")));
        Assert.Equal("conteudo da atualizacao", File.ReadAllText(Path.Combine(staging, "data", "app.txt")));

        // ---- apply the generated script to a sandbox install dir ----
        File.WriteAllText(
            Path.Combine(staging, "relaunch.cmd"),
            "@echo off\r\necho ok> \"%~dp0relaunched.txt\"\r\nexit\r\n");
        var installDir = _dir.Sub("install");
        Directory.CreateDirectory(installDir);
        var scriptPath = Path.Combine(service.UpdatesDirectory, UpdateApplier.ScriptFileName);
        // 999999 is not a valid Windows PID (PIDs are multiples of 4), so the wait loop ends at once.
        UpdateApplier.WriteScript(scriptPath, UpdateApplier.GenerateApplyScript(installDir, staging, "relaunch.cmd", 999999));

        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{scriptPath}\"\"")
               {
                   UseShellExecute = false,
                   CreateNoWindow = true
               }))
        {
            Assert.NotNull(process);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }

        await WaitForAsync(() => File.Exists(Path.Combine(installDir, "relaunched.txt")), TimeSpan.FromSeconds(20));
        await WaitForAsync(() => !File.Exists(scriptPath), TimeSpan.FromSeconds(20));

        Assert.Equal("fake executable", File.ReadAllText(Path.Combine(installDir, "Clipwave.exe")));
        Assert.Equal("conteudo da atualizacao", File.ReadAllText(Path.Combine(installDir, "data", "app.txt")));
    }

    private static async Task WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Condition not met within {timeout.TotalSeconds:0}s.");
    }
}
