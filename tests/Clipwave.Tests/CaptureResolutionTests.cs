using System.Drawing;
using Clipwave.Core.Capture;
using Clipwave.Core.Models;
using Xunit;

namespace Clipwave.Tests;

public class CaptureResolutionTests
{
    private static readonly Rectangle PrimaryMonitor = new(0, 0, 1920, 1080);
    private static readonly Rectangle SecondaryMonitor = new(1920, 0, 2560, 1440);

    private static readonly CaptureSourceInfo GameWindow =
        new("window:42", "Counter-Strike 2", CaptureSourceKind.Window, null, "cs2.exe");

    private static readonly CaptureSourceInfo BrowserWindow =
        new("window:7", "cs2 guide", CaptureSourceKind.Window, null, "chrome.exe");

    private static readonly CaptureSourceInfo PrimaryScreen =
        new(@"\\.\DISPLAY1", "Display 1", CaptureSourceKind.Screen);

    private static readonly CaptureSourceInfo SecondaryScreen =
        new(@"\\.\DISPLAY2", "Display 2", CaptureSourceKind.Screen);

    private static readonly DisplayInfo PrimaryDisplay =
        new(0, @"\\.\DISPLAY1", "Display 1", PrimaryMonitor);

    private static readonly DisplayInfo SecondaryDisplay =
        new(1, @"\\.\DISPLAY2", "Display 2", SecondaryMonitor);

    private static readonly ForegroundWindowInfo Fullscreen = new(
        1234,
        "cs2",
        "Counter-Strike 2",
        @"D:\games\cs2.exe",
        PrimaryMonitor,
        PrimaryMonitor,
        PrimaryMonitor,
        ForegroundWindowState.FullscreenExclusive);

    private static readonly ForegroundWindowInfo Windowed = Fullscreen with
    {
        WindowBounds = new Rectangle(100, 100, 1280, 720),
        ClientBounds = new Rectangle(100, 100, 1264, 681),
        WindowState = ForegroundWindowState.Windowed
    };

    private static readonly CaptureSourceInfo[] AllSources = [GameWindow, BrowserWindow, PrimaryScreen, SecondaryScreen];

    private static readonly DisplayInfo[] AllDisplays = [PrimaryDisplay, SecondaryDisplay];

    [Fact]
    public void Auto_With_Exclusive_Fullscreen_Uses_The_Monitor_Display()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Fullscreen, CaptureMode.Auto, AllSources, AllDisplays);

        Assert.Equal(PrimaryScreen, resolution.Source);
        Assert.False(resolution.FellBack);
    }

    [Fact]
    public void Auto_With_Fullscreen_Uses_The_Monitor_The_Window_Is_On()
    {
        var onSecondary = Fullscreen with { MonitorBounds = SecondaryMonitor, WindowBounds = SecondaryMonitor, ClientBounds = SecondaryMonitor };

        var resolution = CaptureSourceCatalog.ResolveBestSource(onSecondary, CaptureMode.Auto, AllSources, AllDisplays);

        Assert.Equal(SecondaryScreen, resolution.Source);
    }

    [Fact]
    public void Auto_With_Windowed_App_Prefers_The_Process_Window()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Windowed, CaptureMode.Auto, AllSources, AllDisplays);

        Assert.Equal(GameWindow, resolution.Source);
        Assert.False(resolution.FellBack);
    }

    [Fact]
    public void Auto_With_Borderless_App_Prefers_The_Process_Window()
    {
        var borderless = Windowed with { WindowState = ForegroundWindowState.BorderlessFullscreen };

        var resolution = CaptureSourceCatalog.ResolveBestSource(borderless, CaptureMode.Auto, AllSources, AllDisplays);

        Assert.Equal(GameWindow, resolution.Source);
    }

    [Fact]
    public void Auto_Without_A_Matching_Window_Falls_Back_To_Display()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Windowed, CaptureMode.Auto, [PrimaryScreen], AllDisplays);

        Assert.Equal(PrimaryScreen, resolution.Source);
        Assert.True(resolution.FellBack);
        Assert.NotEmpty(resolution.Reason);
    }

    [Fact]
    public void Window_Mode_Forces_The_Window()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Fullscreen, CaptureMode.Window, AllSources, AllDisplays);

        Assert.Equal(GameWindow, resolution.Source);
        Assert.False(resolution.FellBack);
    }

    [Fact]
    public void Window_Mode_Falls_Back_To_Display_When_The_Window_Is_Gone()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Windowed, CaptureMode.Window, [PrimaryScreen], AllDisplays);

        Assert.Equal(PrimaryScreen, resolution.Source);
        Assert.True(resolution.FellBack);
        Assert.Contains("window", resolution.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Display_Mode_Always_Uses_The_Monitor()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Windowed, CaptureMode.Display, AllSources, AllDisplays);

        Assert.Equal(PrimaryScreen, resolution.Source);
        Assert.False(resolution.FellBack);
    }

    [Fact]
    public void Manual_Preferred_Source_Wins_Over_The_Mode()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Windowed, CaptureMode.Display, AllSources, AllDisplays, "window:42");

        Assert.Equal(GameWindow, resolution.Source);
        Assert.False(resolution.FellBack);
    }

    [Fact]
    public void Missing_Preferred_Source_Falls_Back_And_Reports_It()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Windowed, CaptureMode.Auto, AllSources, AllDisplays, "window:999");

        Assert.Equal(GameWindow, resolution.Source);
        Assert.True(resolution.FellBack);
        Assert.Contains("window:999", resolution.Reason);
    }

    [Fact]
    public void No_Sources_At_All_Returns_No_Source_With_A_Reason()
    {
        var resolution = CaptureSourceCatalog.ResolveBestSource(Fullscreen, CaptureMode.Auto, [], []);

        Assert.Null(resolution.Source);
        Assert.True(resolution.FellBack);
        Assert.NotEmpty(resolution.Reason);
    }

    [Theory]
    [InlineData("auto", CaptureMode.Auto)]
    [InlineData("WINDOW", CaptureMode.Window)]
    [InlineData(" display ", CaptureMode.Display)]
    [InlineData("bogus", CaptureMode.Auto)]
    [InlineData(null, CaptureMode.Auto)]
    public void Capture_Mode_Parses_Case_Insensitively(string? value, CaptureMode expected) =>
        Assert.Equal(expected, CaptureModes.Parse(value));
}
