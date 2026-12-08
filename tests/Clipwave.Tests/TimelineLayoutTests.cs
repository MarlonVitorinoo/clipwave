using Clipwave.Core.Editing.Project;
using Xunit;

namespace Clipwave.Tests;

public sealed class TimelineLayoutTests
{
    [Theory]
    [InlineData(2, 40, 80)]
    [InlineData(0.5, 40, 20)]
    [InlineData(-3, 40, 0)]
    public void TimeToPixels_ScalesAndClamps(double seconds, double pxPerSecond, double expected) =>
        Assert.Equal(expected, TimelineLayout.TimeToPixels(seconds, pxPerSecond), 3);

    [Fact]
    public void PixelsToTime_RoundTrips()
    {
        var time = TimelineLayout.PixelsToTime(TimelineLayout.TimeToPixels(12.345, 37), 37);
        Assert.Equal(12.345, time, 3);
    }

    [Fact]
    public void Snap_PicksNearestEdgeInsideTolerance()
    {
        var snapped = TimelineLayout.Snap(4.9, new[] { 0d, 5d, 12d }, tolerance: 0.25);
        Assert.Equal(5, snapped);
    }

    [Fact]
    public void Snap_OutsideTolerance_KeepsTime()
    {
        Assert.Equal(4.5, TimelineLayout.Snap(4.5, new[] { 5d }, tolerance: 0.25));
    }

    [Fact]
    public void Snap_NeverGoesNegative()
    {
        Assert.Equal(0, TimelineLayout.Snap(0.1, new[] { -0.5d }, tolerance: 1));
    }

    [Fact]
    public void Edges_SkipsTheMovedItem()
    {
        var first = TestProjects.Media("a.mp4", 0, 2, at: 1);
        var second = TestProjects.Media("b.mp4", 0, 3, at: 6);
        var track = TestProjects.Track(TrackKind.Video, "V", first, second);

        var edges = TimelineLayout.Edges(track, first).ToList();

        Assert.Equal(new[] { 6d, 9d }, edges);
    }

    [Fact]
    public void End_IsTheLastTimelineEnd()
    {
        var items = new[] { TestProjects.Media("a.mp4", 0, 2, at: 1), TestProjects.Media("b.mp4", 0, 4, at: 10) };
        Assert.Equal(14, TimelineLayout.End(items));
        Assert.Equal(0, TimelineLayout.End(Array.Empty<TimelineItem>()));
    }

    [Fact]
    public void SnapMove_AlignsStartOrEndToTheNearestEdge()
    {
        // Start 4.9 is 0.1 from the edge at 5.
        Assert.Equal(5, TimelineLayout.SnapMove(4.9, duration: 2, new[] { 5d }, tolerance: 0.25));

        // End at 10.1 is 0.1 from the edge at 10: the start moves to 8.
        Assert.Equal(8, TimelineLayout.SnapMove(8.1, duration: 2, new[] { 10d }, tolerance: 0.25));

        // Nothing near: unchanged.
        Assert.Equal(3, TimelineLayout.SnapMove(3, duration: 2, new[] { 10d }, tolerance: 0.25));
    }

    [Fact]
    public void SnapMove_NeverGoesNegative()
    {
        // The block end (2.1) snaps to the edge at 2, which would put the start at 0.
        Assert.Equal(0, TimelineLayout.SnapMove(0.1, duration: 2, new[] { 2d }, tolerance: 0.25));
        Assert.Equal(0, TimelineLayout.SnapMove(0.1, duration: 2, new[] { 0d }, tolerance: 0.25));
    }

    [Fact]
    public void Split_DividesSourceWindowAndTimeline()
    {
        var item = TestProjects.Media("a.mp4", 2, 8, at: 10);
        item.Id = "original";

        var split = TimelineLayout.Split(item, playhead: 13);

        Assert.NotNull(split);
        var (left, right) = split!.Value;
        Assert.Equal("original", left.Id);
        Assert.NotEqual(left.Id, right.Id);
        Assert.Equal(10, left.TimelineStart);
        Assert.Equal(5, left.SourceOut); // 2 + 3s into the source
        Assert.Equal(13, right.TimelineStart);
        Assert.Equal(5, right.SourceIn);
        Assert.Equal(8, right.SourceOut);
        Assert.Equal(3, left.Duration);
        Assert.Equal(3, right.Duration);
    }

    [Fact]
    public void Split_ClonesEffectsInsteadOfSharing()
    {
        var item = TestProjects.Media("a.mp4", 0, 6);
        item.Effects.Add(new EffectInstance { TypeId = "blur", Parameters = { ["sigma"] = "2" } });

        var (left, right) = TimelineLayout.Split(item, 2)!.Value;

        Assert.NotSame(left.Effects[0], right.Effects[0]);
        Assert.NotSame(left.Effects[0].Parameters, right.Effects[0].Parameters);
        left.Effects[0].Parameters["sigma"] = "9";
        Assert.Equal("2", right.Effects[0].Parameters["sigma"]);
    }

    [Fact]
    public void Split_KeepsTextMuteAndEffectState()
    {
        var item = TestProjects.Text("Olá", 0, 4);
        item.Muted = true;
        item.Effects.Add(new EffectInstance { TypeId = "blur", Enabled = false });

        var (left, right) = TimelineLayout.Split(item, 2)!.Value;

        Assert.True(left.Muted);
        Assert.True(right.Muted);
        Assert.False(left.Effects[0].Enabled);
        Assert.False(right.Effects[0].Enabled);
        Assert.Equal("Olá", left.Text!.Content);
        Assert.Equal("Olá", right.Text!.Content);
        Assert.NotSame(left.Text, right.Text);
    }

    [Fact]
    public void Split_RespectsSpeedForTheSourceCut()
    {
        var item = TestProjects.Media("a.mp4", 0, 10, speed: 2);
        var (left, right) = TimelineLayout.Split(item, 2)!.Value;

        Assert.Equal(4, left.SourceOut);
        Assert.Equal(4, right.SourceIn);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(99)]
    public void Split_OutsideTheItem_ReturnsNull(double playhead) =>
        Assert.Null(TimelineLayout.Split(TestProjects.Media("a.mp4", 0, 5, at: 0), playhead));

    [Fact]
    public void Split_SplitsCaptionTimesRelativeToTheNewStart()
    {
        var item = TestProjects.Caption(10, 0, 6, "linha");
        var (left, right) = TimelineLayout.Split(item, 12)!.Value;

        Assert.Equal(2, left.Caption!.End);
        Assert.Equal(0, right.Caption!.Start);
        Assert.Equal(4, right.Caption.End);
        Assert.Equal("linha", right.Caption.Text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.5)]
    [InlineData(62.5)]
    [InlineData(3725.125)]
    public void Timecode_RoundTrips(double seconds)
    {
        Assert.True(TimelineLayout.TryParseTimecode(TimelineLayout.FormatTimecode(seconds), out var parsed));
        Assert.Equal(seconds, parsed, 3);
    }

    [Theory]
    [InlineData("01:02.500", 62.5)]
    [InlineData("2:03", 123)]
    [InlineData("7.25", 7.25)]
    [InlineData("1:00:00", 3600)]
    [InlineData("00:01,250", 1.25)]
    public void TryParseTimecode_AcceptsCommonShapes(string text, double expected)
    {
        Assert.True(TimelineLayout.TryParseTimecode(text, out var seconds));
        Assert.Equal(expected, seconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1:2:3:4")]
    [InlineData("NaN")]
    public void TryParseTimecode_RejectsGarbage(string text) =>
        Assert.False(TimelineLayout.TryParseTimecode(text, out _));

    [Fact]
    public void RulerTicks_AreHierarchicalAndLabelledEveryFifth()
    {
        var ticks = TimelineLayout.RulerTicks(40, 20);

        Assert.Equal(0, ticks[0].Seconds);
        Assert.Equal(TimelineTickLevel.Major, ticks[0].Level);
        Assert.Equal("0:00", ticks[0].Label);

        var five = ticks.Single(tick => tick.Seconds == 5);
        Assert.Equal(TimelineTickLevel.Medium, five.Level);
        Assert.Equal("0:05", five.Label);

        var one = ticks.Single(tick => tick.Seconds == 1);
        Assert.Equal(TimelineTickLevel.Minor, one.Level);
        Assert.Null(one.Label);

        var fifteen = ticks.Single(tick => tick.Seconds == 15);
        Assert.Equal(TimelineTickLevel.Major, fifteen.Level);

        Assert.Equal(21, ticks.Count); // 0..20 inclusive
    }

    [Fact]
    public void RulerTicks_GrowTheUnitWhenZoomedOut()
    {
        var ticks = TimelineLayout.RulerTicks(8, 120);

        Assert.Equal(5, ticks[1].Seconds);
        Assert.Equal(TimelineTickLevel.Medium, ticks[5].Level);
    }

    [Fact]
    public void RulerTicks_EmptyForEmptyInput()
    {
        Assert.Empty(TimelineLayout.RulerTicks(40, 0));
        Assert.Empty(TimelineLayout.RulerTicks(0, 10));
    }

    [Fact]
    public void Waveform_IsDeterministicBoundedAndVaried()
    {
        var first = TimelineLayout.Waveform("item-1", 64);
        var second = TimelineLayout.Waveform("item-1", 64);
        var other = TimelineLayout.Waveform("item-2", 64);

        Assert.Equal(64, first.Length);
        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
        Assert.All(first, value => Assert.InRange(value, 0.08, 1));
        Assert.True(first.Distinct().Count() > 10);
    }

    [Fact]
    public void Waveform_HandlesTinyInput()
    {
        Assert.Single(TimelineLayout.Waveform("x", 0));
        Assert.Single(TimelineLayout.Waveform("", 1));
    }

    [Fact]
    public void FormatTimecode_UsesMinutesAndMilliseconds()
    {
        Assert.Equal("00:05.250", TimelineLayout.FormatTimecode(5.25));
        Assert.Equal("02:03.000", TimelineLayout.FormatTimecode(123));
        Assert.Equal("00:00.000", TimelineLayout.FormatTimecode(-4));
    }
}
