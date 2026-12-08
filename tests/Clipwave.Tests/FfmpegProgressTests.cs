using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class FfmpegProgressTests
{
    [Fact]
    public void Apply_OutTimeMs_IsMicroseconds()
    {
        var progress = new FfmpegProgress();

        Assert.True(progress.Apply("out_time_ms=1500000"));

        Assert.Equal(TimeSpan.FromSeconds(1.5), progress.OutTime);
    }

    [Fact]
    public void Apply_OutTimeTimestamp_Parses()
    {
        var progress = new FfmpegProgress();

        Assert.True(progress.Apply("out_time=00:00:02.500000"));

        Assert.Equal(TimeSpan.FromSeconds(2.5), progress.OutTime);
    }

    [Fact]
    public void Apply_OutTimeNotAvailable_KeepsPreviousValue()
    {
        var progress = new FfmpegProgress();
        progress.Apply("out_time_ms=1000000");

        progress.Apply("out_time=N/A");

        Assert.Equal(TimeSpan.FromSeconds(1), progress.OutTime);
    }

    [Fact]
    public void Apply_FpsSpeedAndEnd()
    {
        var progress = new FfmpegProgress();

        Assert.True(progress.Apply("fps=59.94"));
        Assert.True(progress.Apply("speed=1.25x"));
        Assert.True(progress.Apply("progress=end"));

        Assert.Equal(59.94, progress.Fps);
        Assert.Equal(1.25, progress.Speed);
        Assert.True(progress.IsFinished);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bitrate= 12.3kbits/s")]
    [InlineData("sem igual")]
    public void Apply_NonProgressLines_ReturnFalse(string line) =>
        Assert.False(new FfmpegProgress().Apply(line));

    [Fact]
    public void Apply_NegativeTime_IsIgnored()
    {
        var progress = new FfmpegProgress();

        progress.Apply("out_time_ms=-5000");

        Assert.Equal(TimeSpan.Zero, progress.OutTime);
    }
}
