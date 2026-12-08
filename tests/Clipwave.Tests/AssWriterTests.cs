using Clipwave.Core.Editing.Captions;
using Clipwave.Core.Editing.Project;
using Xunit;

namespace Clipwave.Tests;

public sealed class AssWriterTests
{
    [Theory]
    [InlineData(0, "0:00:00.00")]
    [InlineData(1.234, "0:00:01.23")]
    [InlineData(59.999, "0:01:00.00")]
    [InlineData(3661.5, "1:01:01.50")]
    [InlineData(-3, "0:00:00.00")]
    public void Timecode_FormatsAssTimestamps(double seconds, string expected) =>
        Assert.Equal(expected, AssWriter.Timecode(seconds));

    [Theory]
    [InlineData("#FFFFFF", "&H00FFFFFF")]
    [InlineData("#112233", "&H00332211")]
    [InlineData("#80FF0000", "&H800000FF")]
    [InlineData("00ff00", "&H0000FF00")]
    public void ToAssColor_ConvertsRgbToAssBgr(string hex, string expected) =>
        Assert.Equal(expected, AssWriter.ToAssColor(hex));

    [Fact]
    public void ToAssColor_Invalid_Throws() => Assert.Throws<FormatException>(() => AssWriter.ToAssColor("#GG"));

    [Fact]
    public void Escape_NeutralizesBracesAndNewlines()
    {
        Assert.Equal("Olá, \\{mundo\\}\\Nlinha 2", AssWriter.Escape("Olá, {mundo}\r\nlinha 2"));
        Assert.Equal("", AssWriter.Escape(null));
    }

    [Fact]
    public void Write_CaptionTrack_EmitsDialogueWithDefaultStyle()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Captions, "L", TestProjects.Caption(1, 0.5, 2, "Não é possível: d'água")));

        var ass = AssWriter.Write(project);

        Assert.Contains("PlayResX: 1920", ass);
        Assert.Contains("PlayResY: 1080", ass);
        Assert.Contains("[V4+ Styles]", ass);
        Assert.Contains("Dialogue: 0,0:00:01.50,0:00:03.00,Default,,0,0,0,,Não é possível: d'água", ass);
    }

    [Fact]
    public void Write_MultilineCaption_UsesAssLineBreak()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Captions, "L", TestProjects.Caption(0, 0, 2, "primeira\nsegunda")));

        Assert.Contains(@"primeira\Nsegunda", AssWriter.Write(project));
    }

    [Fact]
    public void Write_TextOverlay_EmitsStyleTags()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Text, "T", TestProjects.Text("Fala sério!", 1, 2, overlay =>
            {
                overlay.FontFamily = "Segoe UI";
                overlay.FontSize = 64;
                overlay.Color = "#FF0000";
                overlay.OutlineColor = "#00FF00";
                overlay.OutlineWidth = 3;
                overlay.FadeIn = 0.5;
                overlay.FadeOut = 0.25;
                overlay.Shadow = true;
                overlay.Position.Preset = TextPositionPreset.TopRight;
            })));

        var dialogue = AssWriter.Write(project).Split('\n').Single(line => line.StartsWith("Dialogue:"));

        Assert.Contains("0:00:01.00,0:00:03.00", dialogue);
        Assert.Contains(@"\an9", dialogue);
        Assert.Contains(@"\fnSegoe UI", dialogue);
        Assert.Contains(@"\fs64", dialogue);
        Assert.Contains(@"\c&H000000FF&", dialogue);
        Assert.Contains(@"\3c&H0000FF00&", dialogue);
        Assert.Contains(@"\bord3", dialogue);
        Assert.Contains(@"\shad2", dialogue);
        Assert.Contains(@"\fad(500,250)", dialogue);
        Assert.Contains("Fala sério!", dialogue);
    }

    [Fact]
    public void Write_TextPosition_UsesAbsolutePosition()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Text, "T", TestProjects.Text("aqui", 0, 1, overlay =>
            {
                overlay.Position.X = 0.25;
                overlay.Position.Y = 0.5;
            })));

        Assert.Contains(@"\pos(480,540)", AssWriter.Write(project));
    }

    [Fact]
    public void Write_MutedTracks_AreSkipped()
    {
        var track = TestProjects.Track(TrackKind.Captions, "L", TestProjects.Caption(0, 0, 1, "sumiu"));
        track.Muted = true;
        var project = TestProjects.Project().With(track);

        Assert.False(AssWriter.HasSubtitles(project));
        Assert.DoesNotContain("Dialogue:", AssWriter.Write(project));
    }

    [Fact]
    public void Write_FadeIsCappedToItemDuration()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Text, "T", TestProjects.Text("curto", 0, 1, overlay =>
            {
                overlay.FadeIn = 5;
                overlay.FadeOut = 5;
            })));

        Assert.Contains(@"\fad(1000,1000)", AssWriter.Write(project));
    }
}
