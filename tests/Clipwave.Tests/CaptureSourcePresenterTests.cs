using System.Drawing;
using Clipwave.Core.Capture;
using Clipwave.Core.Models;
using Xunit;

namespace Clipwave.Tests;

public class CaptureSourcePresenterTests
{
    private static readonly Rectangle PrimaryMonitor = new(0, 0, 1920, 1080);
    private static readonly DisplayInfo PrimaryDisplay = new(0, @"\\.\DISPLAY1", "Display 1", PrimaryMonitor);
    private static readonly CaptureSourceInfo PrimaryScreen = new(@"\\.\DISPLAY1", "Display 1", CaptureSourceKind.Screen);
    private static readonly CaptureSourceInfo GameWindow =
        new("window:42", "Counter-Strike 2", CaptureSourceKind.Window, null, "cs2.exe");

    private static ForegroundWindowInfo Foreground(
        ForegroundWindowState state,
        string process = "cs2",
        string title = "Counter-Strike 2") =>
        new(1, process, title, null, PrimaryMonitor, PrimaryMonitor, PrimaryMonitor, state);

    [Fact]
    public void Fullscreen_On_Auto_Explains_The_Monitor()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.FullscreenExclusive),
            new CaptureResolution(PrimaryScreen, "exclusive fullscreen: monitor of cs2", false),
            CaptureMode.Auto,
            detectionAvailable: true,
            displays: new[] { PrimaryDisplay });

        Assert.Equal("Fullscreen", presentation.StateLabel);
        Assert.Equal("Monitor 1", presentation.ResolvedSourceLabel);
        Assert.Equal("Monitor 1 · fullscreen exclusivo", presentation.ReasonLabel);
        Assert.Equal(CaptureSourceTone.Live, presentation.Tone);
        Assert.False(presentation.HasFallback);
        Assert.Null(presentation.FallbackMessage);
    }

    [Fact]
    public void Windowed_App_Explains_The_Window()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.Windowed),
            new CaptureResolution(GameWindow, "window of cs2", false),
            CaptureMode.Auto,
            detectionAvailable: true);

        Assert.Equal("Janela", presentation.StateLabel);
        Assert.Equal("Counter-Strike 2 · janela do app", presentation.ReasonLabel);
    }

    [Fact]
    public void Borderless_Is_Named_As_Borderless()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.BorderlessFullscreen),
            new CaptureResolution(GameWindow, "window of cs2", false),
            CaptureMode.Auto,
            detectionAvailable: true);

        Assert.Equal("Janela sem bordas", presentation.StateLabel);
    }

    [Fact]
    public void Fallback_Is_Surfaced_With_A_Message_And_Warning_Tone()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.Windowed),
            new CaptureResolution(PrimaryScreen, "window not found; using the display", true),
            CaptureMode.Window,
            detectionAvailable: true);

        Assert.True(presentation.HasFallback);
        Assert.NotNull(presentation.FallbackMessage);
        Assert.Contains("monitor", presentation.FallbackMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CaptureSourceTone.Warning, presentation.Tone);
    }

    [Fact]
    public void Missing_Preferred_Source_Reports_It()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.Windowed),
            new CaptureResolution(GameWindow, "window of cs2 (preferred source 'window:999' not found)", true),
            CaptureMode.Auto,
            detectionAvailable: true,
            preferredSourceId: "window:999");

        Assert.NotNull(presentation.FallbackMessage);
        Assert.Contains("preferida", presentation.FallbackMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unavailable_Detection_Keeps_Manual_Selection_Possible()
    {
        var presentation = CaptureSourcePresenter.Describe(
            null,
            null,
            CaptureMode.Auto,
            detectionAvailable: false,
            fallbackSource: PrimaryScreen,
            displays: new[] { PrimaryDisplay });

        Assert.False(presentation.DetectionAvailable);
        Assert.Equal("Detecção indisponível", presentation.AppTitle);
        Assert.Equal(CaptureSourceTone.Unavailable, presentation.Tone);
        Assert.Equal("Monitor 1", presentation.ResolvedSourceLabel);
        Assert.Contains("escolha uma fonte", presentation.ReasonLabel);
    }

    [Fact]
    public void No_Foreground_App_Uses_The_Fallback_Source()
    {
        var presentation = CaptureSourcePresenter.Describe(
            null,
            null,
            CaptureMode.Auto,
            detectionAvailable: true,
            fallbackSource: PrimaryScreen,
            displays: new[] { PrimaryDisplay });

        Assert.False(presentation.HasForeground);
        Assert.Equal("Nenhum app detectado", presentation.AppTitle);
        Assert.Equal("Monitor 1", presentation.ResolvedSourceLabel);
        Assert.Equal(CaptureSourceTone.Idle, presentation.Tone);
    }

    [Fact]
    public void Detection_Off_Explains_A_Fixed_Source()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.Windowed),
            new CaptureResolution(GameWindow, "fixed source", false),
            CaptureMode.Auto,
            detectionAvailable: true,
            autoDetect: false);

        Assert.Contains("fonte fixa", presentation.ReasonLabel);
        Assert.Equal(CaptureSourceTone.Idle, presentation.Tone);
    }

    [Fact]
    public void Long_Titles_Are_Truncated_With_An_Ellipsis()
    {
        var presentation = CaptureSourcePresenter.Describe(
            Foreground(ForegroundWindowState.Windowed, "valorant", new string('a', 200)),
            null,
            CaptureMode.Auto,
            detectionAvailable: true);

        Assert.EndsWith("…", presentation.AppTitle);
        Assert.True(presentation.AppTitle.Length <= CaptureSourcePresenter.TitleLimit);
    }

    [Fact]
    public void App_Name_Is_Not_Repeated_When_The_Title_Already_Contains_It() =>
        Assert.Equal(
            "Valorant - Partida ranqueada",
            CaptureSourcePresenter.CompactTitle("VALORANT.exe", "Valorant - Partida ranqueada"));

    [Fact]
    public void Source_Choices_Start_With_Automatic_And_Label_Monitors()
    {
        var choices = CaptureSourcePresenter.SourceChoices(
            new[] { PrimaryScreen, GameWindow },
            new[] { PrimaryDisplay });

        Assert.True(choices[0].IsAutomatic);
        Assert.Null(choices[0].Id);
        Assert.Equal("Monitor 1", choices[1].Label);
        Assert.Equal("Counter-Strike 2", choices[2].Label);
    }

    [Fact]
    public void Source_Choices_Skip_The_App_Itself()
    {
        var ownWindow = new CaptureSourceInfo("window:1", "Clipwave", CaptureSourceKind.Window, null, "Clipwave.exe");

        var choices = CaptureSourcePresenter.SourceChoices(new[] { ownWindow, GameWindow });

        Assert.Equal(2, choices.Count);
        Assert.Equal("Counter-Strike 2", choices[1].Label);
    }

    [Theory]
    [InlineData(CaptureMode.Auto, "Automático")]
    [InlineData(CaptureMode.Window, "Janela do app")]
    [InlineData(CaptureMode.Display, "Monitor inteiro")]
    public void Mode_Labels(CaptureMode mode, string expected) =>
        Assert.Equal(expected, CaptureSourcePresenter.ModeLabel(mode));
}
