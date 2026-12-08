using System.Diagnostics;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing.Playback;
using Xunit;

namespace Clipwave.Tests;

/// <summary>Real files through the real ffmpeg: MP4 must pass through, WebM must be converted.</summary>
public sealed class MediaPlaybackServiceTests
{
    [Fact]
    public async Task Mp4_PlaysDirectly_And_WebM_IsConvertedAndCached()
    {
        using var directory = new TestDirectory();
        var ffmpeg = new FfmpegTool();
        Assert.True(ffmpeg.IsAvailable, "ffmpeg do tools/ é necessário para este teste");
        var mp4 = directory.Sub("media", "source.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(mp4)!);
        await TestVideo.GenerateAsync(ffmpeg, mp4, seconds: 1);

        var webm = directory.Sub("media", "source.webm");
        await RunAsync(ffmpeg, "-hide_banner", "-y", "-i", mp4, "-c:v", "libvpx-vp9", "-b:v", "150k", "-c:a", "libopus", webm);

        var service = new MediaPlaybackService(ffmpeg, directory.Sub("cache", "playback"));

        var direct = await service.PrepareAsync(mp4);
        Assert.False(direct.Converted);
        Assert.Equal(Path.GetFullPath(mp4), Path.GetFullPath(direct.Path));

        var converted = await service.PrepareAsync(webm);
        Assert.True(converted.Converted);
        Assert.StartsWith(Path.GetFullPath(service.Cache.Directory), Path.GetFullPath(converted.Path), StringComparison.OrdinalIgnoreCase);
        var probe = await ffmpeg.ProbeAsync(converted.Path);
        Assert.True(probe.Duration > TimeSpan.Zero);
        Assert.Equal("h264", probe.VideoCodec, ignoreCase: true);

        var again = await service.PrepareAsync(webm);
        Assert.Equal(converted.Path, again.Path);
    }

    [Fact]
    public async Task MissingFile_ThrowsFileNotFound()
    {
        using var directory = new TestDirectory();
        var service = new MediaPlaybackService(new FfmpegTool(), directory.Sub("cache"));

        await Assert.ThrowsAsync<FileNotFoundException>(() => service.PrepareAsync(directory.Sub("nada.mp4")));
    }

    private static async Task RunAsync(FfmpegTool ffmpeg, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(ffmpeg.FfmpegPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, stderr);
    }
}
