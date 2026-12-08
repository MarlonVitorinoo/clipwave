using Clipwave.Core.Editing.Project;
using Xunit;

namespace Clipwave.Tests;

public sealed class EditorLimitsTests
{
    [Theory]
    [InlineData(-10, 0)]
    [InlineData(50, 50)]
    [InlineData(150, 150)]
    [InlineData(500, 200)]
    [InlineData(double.NaN, 100)]
    public void ClampVolume_StaysInTheProjectRange(double value, double expected) =>
        Assert.Equal(expected, EditorLimits.ClampVolume(value));

    [Theory]
    [InlineData(0.1, 0.25)]
    [InlineData(1, 1)]
    [InlineData(2.5, 2.5)]
    [InlineData(9, 4)]
    [InlineData(double.PositiveInfinity, 1)]
    public void ClampSpeed_StaysInTheProjectRange(double value, double expected) =>
        Assert.Equal(expected, EditorLimits.ClampSpeed(value));

    [Theory]
    [InlineData(-3, 0)]
    [InlineData(7.5, 7.5)]
    public void ClampStart_NeverNegative(double value, double expected) =>
        Assert.Equal(expected, EditorLimits.ClampStart(value));

    [Theory]
    [InlineData(1, 6)]
    [InlineData(48, 48)]
    [InlineData(900, 400)]
    public void ClampFontSize_StaysReadable(int value, int expected) =>
        Assert.Equal(expected, EditorLimits.ClampFontSize(value));

    [Theory]
    [InlineData(-2, 0)]
    [InlineData(2.5, 2.5)]
    [InlineData(99, 50)]
    public void ClampOutlineWidth_StaysInRange(double value, double expected) =>
        Assert.Equal(expected, EditorLimits.ClampOutlineWidth(value));

    [Theory]
    [InlineData(-0.4, 0)]
    [InlineData(0.25, 0.25)]
    [InlineData(3, 1)]
    public void ClampPosition_IsNormalized(double value, double expected) =>
        Assert.Equal(expected, EditorLimits.ClampPosition(value));

    [Theory]
    [InlineData(5, 2, 2)]   // fade longer than the item is cut to it
    [InlineData(-1, 2, 0)]
    [InlineData(0.5, 2, 0.5)]
    [InlineData(0.5, 0, 0)]
    public void ClampFade_NeverExceedsTheItem(double value, double duration, double expected) =>
        Assert.Equal(expected, EditorLimits.ClampFade(value, duration));

    [Fact]
    public void ClampText_CapsAtTheProjectLimit()
    {
        Assert.Equal("", EditorLimits.ClampText(null));
        Assert.Equal("curto", EditorLimits.ClampText("curto"));
        Assert.Equal(ProjectLimits.MaxTextLength, EditorLimits.ClampText(new string('a', 900)).Length);
    }
}
