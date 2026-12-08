using System.Diagnostics;
using Xunit;
using Clipwave.Core.Capture;

namespace Clipwave.Tests;

public class FfmpegToolTests
{
    [Fact]
    public async Task Probe_thumbnail_tail_and_trim_work_on_a_generated_video()
    {
        var tool = new FfmpegTool();
        if (!tool.IsAvailable)
        {
            // ffmpeg is fetched by scripts/fetch-ffmpeg.ps1; without it there is nothing to test.
            return;
        }

        using var dir = new TestDirectory();
        var video = dir.Sub("source.mp4");
        await GenerateAsync(tool, video);

        var info = await tool.ProbeAsync(video);
        Assert.InRange(info.Duration.TotalSeconds, 1.8, 2.5);
        Assert.Equal(320, info.Width);
        Assert.Equal(240, info.Height);
        Assert.Equal("h264", info.VideoCodec);
        Assert.True(info.HasAudio);

        var thumbnail = dir.Sub("thumb.png");
        await tool.ThumbnailAsync(video, thumbnail, TimeSpan.FromSeconds(1));
        Assert.True(File.Exists(thumbnail));
        Assert.True(new FileInfo(thumbnail).Length > 0);

        var trimmed = dir.Sub("trimmed.mp4");
        await tool.TrimAsync(video, trimmed, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1));
        var trimmedInfo = await tool.ProbeAsync(trimmed);
        Assert.InRange(trimmedInfo.Duration.TotalSeconds, 0.7, 1.6);

        var tail = dir.Sub("tail.mp4");
        await tool.ExtractTailAsync(video, tail, TimeSpan.FromSeconds(1));
        var tailInfo = await tool.ProbeAsync(tail);
        Assert.True(tailInfo.Duration > TimeSpan.FromMilliseconds(300), $"tail duration {tailInfo.Duration}");
        Assert.Equal("h264", tailInfo.VideoCodec);
    }

    [Fact]
    public void Parse_probe_reads_duration_and_streams()
    {
        const string stderr = """
              Duration: 00:00:07.18, start: 0.000000, bitrate: 87 kb/s
              Stream #0:0[0x1](und): Video: h264 (High) (avc1 / 0x31637661), yuv420p(tv, progressive), 1920x1080 [SAR 1:1 DAR 16:9], 85 kb/s
              Stream #0:1[0x2](und): Audio: aac (LC) (mp4a / 0x6134706D), 48000 Hz, stereo
            """;

        var info = FfmpegTool.ParseProbe(stderr);

        Assert.NotNull(info);
        Assert.Equal(7.18, info!.Duration.TotalSeconds, 2);
        Assert.Equal(1920, info.Width);
        Assert.Equal(1080, info.Height);
        Assert.Equal("h264", info.VideoCodec);
        Assert.True(info.HasAudio);
    }

    private static async Task GenerateAsync(FfmpegTool tool, string path)
    {
        var startInfo = new ProcessStartInfo(tool.FfmpegPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
                 {
                     "-hide_banner", "-y",
                     "-f", "lavfi", "-i", "testsrc=duration=2:size=320x240:rate=30",
                     "-f", "lavfi", "-i", "sine=duration=2",
                     "-shortest", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", path
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, stderr);
    }
}
