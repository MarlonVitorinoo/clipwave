using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class RenderTextTests
{
    private static RenderProgress Progress(double percent, double processed, double total, double fps = 0) =>
        new(@"D:\out.mp4", percent, TimeSpan.FromSeconds(processed), TimeSpan.FromSeconds(total), fps, 1);

    [Theory]
    [InlineData(42.4, "42%")]
    [InlineData(120, "100%")]
    [InlineData(-5, "0%")]
    public void Percent_IsRoundedAndClamped(double value, string expected) =>
        Assert.Equal(expected, RenderText.Percent(value));

    [Theory]
    [InlineData(48.4, "48 fps")]
    [InlineData(0, "")]
    public void Fps_IsOptional(double value, string expected) =>
        Assert.Equal(expected, RenderText.Fps(value));

    [Fact]
    public void EstimateRemaining_UsesTheEncodingRate()
    {
        // 5 s encoded in 10 s of wall clock: the other 5 s will take another 10 s.
        var remaining = RenderText.EstimateRemaining(Progress(50, 5, 10), TimeSpan.FromSeconds(10));

        Assert.Equal(TimeSpan.FromSeconds(10), remaining);
    }

    [Fact]
    public void EstimateRemaining_IsUnknownBeforeTheFirstFrame() =>
        Assert.Null(RenderText.EstimateRemaining(Progress(0, 0, 10), TimeSpan.FromSeconds(1)));

    [Theory]
    [InlineData(75, "1:15")]
    [InlineData(3675, "1:01:15")]
    [InlineData(-3, "0:00")]
    public void Short_FormatsMinutesAndHours(double seconds, string expected) =>
        Assert.Equal(expected, RenderText.Short(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Eta_PlaceholderWhenUnknown() => Assert.Equal("calculando…", RenderText.Eta(null));

    [Fact]
    public void Line_CombinesPercentEtaAndFps()
    {
        var progress = Progress(50, 5, 10, fps: 48);
        var line = RenderText.Line(progress, TimeSpan.FromSeconds(10));

        Assert.Equal("50% · ~0:10 restantes · 48 fps", line);
    }
}
