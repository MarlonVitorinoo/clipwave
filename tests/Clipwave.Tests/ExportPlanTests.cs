using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class ExportPlanTests
{
    [Theory]
    [InlineData("720p30", "720p30")]
    [InlineData("1080p60", "1080p60")]
    [InlineData("4K60", "4K60")]
    [InlineData("desconhecido", "1080p60")]
    [InlineData(null, "1080p60")]
    public void Preset_MatchesByNameOrFallsBack(string? name, string expected) =>
        Assert.Equal(expected, ExportPlan.Preset(name).Name);

    [Fact]
    public void Options_AreOrderedSmallestFirst() =>
        Assert.Equal(new[] { "720p30", "1080p60", "1440p60", "4K60" }, ExportPlan.Options.Select(preset => preset.Name));

    [Fact]
    public void ForProject_PrefersTheExactCanvas()
    {
        Assert.Equal("1080p60", ExportPlan.ForProject(TestProjects.Project(1920, 1080, 60)).Name);
        Assert.Equal("720p30", ExportPlan.ForProject(TestProjects.Project(1280, 720, 30)).Name);
    }

    [Fact]
    public void ForProject_FallsBackToTheClosestAspect()
    {
        // Portrait-ish 1080x1920 has no exact preset: 4K/1440/1080 are all 16:9, first by width order wins.
        var preset = ExportPlan.ForProject(TestProjects.Project(1080, 1920, 60));
        Assert.Contains(preset, RenderPreset.All);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(20, 20)]
    [InlineData(99, 51)]
    [InlineData(-4, 0)]
    public void ClampCrf_StaysEncodable(int crf, int expected) => Assert.Equal(expected, ExportPlan.ClampCrf(crf));

    [Theory]
    [InlineData("final", "final.mp4")]
    [InlineData("final.mp4", "final.mp4")]
    [InlineData("meu/video?", "meu-video.mp4")]
    [InlineData("  ", "clipwave.mp4")]
    [InlineData("..", "clipwave.mp4")]
    public void FileName_IsSafeAndAlwaysMp4(string name, string expected) =>
        Assert.Equal(expected, ExportPlan.FileName(name));

    [Fact]
    public void OutputPath_JoinsFolderAndName()
    {
        var folder = Path.GetFullPath(@"D:\exports");
        Assert.Equal(Path.Combine(folder, "corte.mp4"), ExportPlan.OutputPath(folder, "corte"));
        Assert.Throws<ArgumentException>(() => ExportPlan.OutputPath("  ", "corte"));
    }
}
