using System.Drawing;
using Clipwave.Core.Capture;
using Xunit;

namespace Clipwave.Tests;

public class WindowStateClassifierTests
{
    private const long Popup = 0x80000000;      // WS_POPUP, no caption
    private const long Overlapped = 0x00CF0000; // WS_OVERLAPPEDWINDOW, has caption

    private static readonly Rectangle FullHd = new(0, 0, 1920, 1080);

    [Fact]
    public void Smaller_Window_Is_Windowed() =>
        Assert.Equal(
            ForegroundWindowState.Windowed,
            WindowStateClassifier.Classify(new Rectangle(100, 100, 1280, 720), new Rectangle(100, 100, 1264, 681), FullHd, Overlapped));

    [Fact]
    public void Monitor_Sized_Window_With_Caption_Is_Borderless_Fullscreen() =>
        Assert.Equal(
            ForegroundWindowState.BorderlessFullscreen,
            WindowStateClassifier.Classify(FullHd, new Rectangle(0, 0, 1920, 1040), FullHd, Overlapped));

    [Fact]
    public void Monitor_Sized_Captionless_Window_Is_Exclusive_Fullscreen() =>
        Assert.Equal(
            ForegroundWindowState.FullscreenExclusive,
            WindowStateClassifier.Classify(FullHd, FullHd, FullHd, Popup));

    [Fact]
    public void Captionless_With_Smaller_Client_Is_Borderless() =>
        Assert.Equal(
            ForegroundWindowState.BorderlessFullscreen,
            WindowStateClassifier.Classify(FullHd, new Rectangle(0, 0, 1900, 1000), FullHd, Popup));

    [Fact]
    public void Classification_Uses_The_Given_Monitor_Not_The_Primary_One()
    {
        var secondary = new Rectangle(1920, 0, 2560, 1440);
        var gameOnSecondary = new Rectangle(1920, 0, 2560, 1440);

        Assert.Equal(ForegroundWindowState.FullscreenExclusive, WindowStateClassifier.Classify(gameOnSecondary, gameOnSecondary, secondary, Popup));
        // The same window against the primary monitor is not fullscreen there.
        Assert.Equal(ForegroundWindowState.Windowed, WindowStateClassifier.Classify(gameOnSecondary, gameOnSecondary, FullHd, Popup));
    }

    [Fact]
    public void Monitor_Left_Of_Primary_Uses_Negative_Origin()
    {
        var left = new Rectangle(-1920, 0, 1920, 1080);
        Assert.Equal(ForegroundWindowState.FullscreenExclusive, WindowStateClassifier.Classify(left, left, left, Popup));
    }

    [Fact]
    public void Dpi_Scaling_Uses_The_Monitor_Metrics_Given()
    {
        // 4K monitor at 200%: all rectangles are physical pixels of that monitor.
        var scaled = new Rectangle(0, 0, 3840, 2160);
        var onePixelOff = new Rectangle(-1, 0, 3841, 2160);

        Assert.Equal(ForegroundWindowState.FullscreenExclusive, WindowStateClassifier.Classify(scaled, scaled, scaled, Popup));
        Assert.Equal(ForegroundWindowState.FullscreenExclusive, WindowStateClassifier.Classify(onePixelOff, scaled, scaled, Popup));
        Assert.Equal(
            ForegroundWindowState.Windowed,
            WindowStateClassifier.Classify(new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1080), scaled, Popup));
    }
}
