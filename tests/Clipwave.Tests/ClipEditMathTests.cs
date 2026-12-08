using Clipwave.Core.Editing;
using Xunit;

namespace Clipwave.Tests;

public sealed class ClipEditMathTests
{
    [Theory]
    [InlineData(-3, 20, 10, 0, 10)]
    [InlineData(2, 99, 10, 2, 10)]
    [InlineData(4, 3, 10, 4, 4.5)] // end before start: collapsed then pushed to the minimum
    [InlineData(9.9, 10, 10, 9.5, 10)] // too close to the tail: start moves back
    [InlineData(1, 2, 10, 1, 2)]
    public void ClampTrim_StaysInsideDurationAndKeepsMinimum(double start, double end, double duration, double expectedStart, double expectedEnd)
    {
        var (clampedStart, clampedEnd) = ClipEditMath.ClampTrim(start, end, duration);

        Assert.Equal(expectedStart, clampedStart, 3);
        Assert.Equal(expectedEnd, clampedEnd, 3);
        Assert.True(clampedEnd - clampedStart >= ClipEditMath.MinTrimSeconds - 1e-9);
    }

    [Fact]
    public void ClampTrim_DurationShorterThanMinimumUsesWholeClip()
    {
        var (start, end) = ClipEditMath.ClampTrim(0.1, 0.2, 0.3);

        Assert.Equal(0, start);
        Assert.Equal(0.3, end, 3);
    }

    [Fact]
    public void ClampTrim_NoDurationCollapses()
    {
        Assert.Equal((0.0, 0.0), ClipEditMath.ClampTrim(3, 8, 0));
    }

    [Fact]
    public void ClampTrim_RoundsToMilliseconds()
    {
        var (start, end) = ClipEditMath.ClampTrim(1.23456, 2.98765, 10);

        Assert.Equal(1.235, start);
        Assert.Equal(2.988, end);
    }

    [Theory]
    [InlineData(0, 1, 10, true)]
    [InlineData(0, 0.4, 10, false)]
    [InlineData(-1, 5, 10, false)]
    [InlineData(5, 11, 10, false)]
    public void IsValidTrim_ChecksBoundsAndMinimum(double start, double end, double duration, bool expected) =>
        Assert.Equal(expected, ClipEditMath.IsValidTrim(start, end, duration));

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(7.9, "0:07")]
    [InlineData(65, "1:05")]
    [InlineData(3725, "1:02:05")]
    public void FormatTime_HandlesMinutesAndHours(double seconds, string expected) =>
        Assert.Equal(expected, ClipEditMath.FormatTime(seconds));

    [Fact]
    public void FormatTime_NegativeIsZero() =>
        Assert.Equal("0:00", ClipEditMath.FormatTime(-5));

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(2048, "2 KB")]
    [InlineData(1_572_864, "1.5 MB")]
    [InlineData(2_147_483_648, "2.0 GB")]
    public void FormatSize_UsesBinaryUnits(long bytes, string expected) =>
        Assert.Equal(expected, ClipEditMath.FormatSize(bytes));
}
