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
        await TestVideo.GenerateAsync(tool, video);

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
    public async Task Editor_operations_produce_valid_media()
    {
        var tool = new FfmpegTool();
        if (!tool.IsAvailable)
        {
            return;
        }

        using var dir = new TestDirectory();
        var video = dir.Sub("source.mp4");
        await TestVideo.GenerateAsync(tool, video);

        var trimmed = dir.Sub("precise.mp4");
        await tool.TrimPreciseAsync(video, trimmed, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1));
        var trimmedInfo = await tool.ProbeAsync(trimmed);
        Assert.InRange(trimmedInfo.Duration.TotalSeconds, 0.8, 1.3);
        Assert.Equal(320, trimmedInfo.Width);
        Assert.Equal(240, trimmedInfo.Height);

        var fast = dir.Sub("fast.mp4");
        await tool.ChangeSpeedAsync(video, fast, 2);
        var fastInfo = await tool.ProbeAsync(fast);
        Assert.InRange(fastInfo.Duration.TotalSeconds, 0.7, 1.4);
        Assert.True(fastInfo.HasAudio);

        var slow = dir.Sub("slow.mp4");
        await tool.ChangeSpeedAsync(video, slow, 0.5);
        var slowInfo = await tool.ProbeAsync(slow);
        Assert.InRange(slowInfo.Duration.TotalSeconds, 3.2, 4.8);

        var louder = dir.Sub("louder.mp4");
        await tool.SetVolumeAsync(video, louder, 6);
        var louderInfo = await tool.ProbeAsync(louder);
        Assert.InRange(louderInfo.Duration.TotalSeconds, 1.7, 2.4);
        Assert.True(louderInfo.HasAudio);

        var muted = dir.Sub("muted.mp4");
        await tool.MuteAudioAsync(video, muted);
        var mutedInfo = await tool.ProbeAsync(muted);
        Assert.InRange(mutedInfo.Duration.TotalSeconds, 1.7, 2.4);
        Assert.False(mutedInfo.HasAudio);

        var exported = dir.Sub("exported.mp4");
        await tool.ExportMp4Async(video, exported);
        var exportInfo = await tool.ProbeAsync(exported);
        Assert.InRange(exportInfo.Duration.TotalSeconds, 1.8, 2.5);
        Assert.Equal("h264", exportInfo.VideoCodec);
        Assert.True(exportInfo.HasAudio);
    }

    [Fact]
    public void Parse_probe_reads_duration_and_streams()
    {
        const string stderr = """
              Duration: 00:00:07.18, start: 0.000000, bitrate: 87 kb/s
              Stream #0:0[0x1](und): Video: h264 (High) (avc1 / 0x31637661), yuv420p(tv, progressive), 1920x1080 [SAR 1:1 DAR 16:9], 30 fps, 85 kb/s
              Stream #0:1[0x2](und): Audio: aac (LC) (mp4a / 0x6134706D), 48000 Hz, stereo
            """;

        var info = FfmpegTool.ParseProbe(stderr);

        Assert.NotNull(info);
        Assert.Equal(7.18, info!.Duration.TotalSeconds, 2);
        Assert.Equal(1920, info.Width);
        Assert.Equal(1080, info.Height);
        Assert.Equal("h264", info.VideoCodec);
        Assert.True(info.HasAudio);
        Assert.Equal(30, info.Fps);
        Assert.Equal("aac", info.AudioCodec);
        Assert.Equal(87, info.BitrateKbps);
    }
}
