using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class PreviewRenderPlanTests
{
    [Fact]
    public void Build_ClipsAroundThePlayheadAndDropsTo480p()
    {
        var project = TestProjects.Project(1920, 1080, 60)
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 10)));

        var plan = PreviewRenderPlan.Build(project, playhead: 5);

        Assert.NotNull(plan);
        var (draft, from, to) = plan!.Value;
        Assert.Equal(2, from);
        Assert.Equal(8, to);
        var item = Assert.Single(draft.Tracks[0].Items);
        Assert.Equal(0, item.TimelineStart);
        Assert.Equal(2, item.SourceIn);
        Assert.Equal(8, item.SourceOut);
        Assert.Equal(6, item.Duration);
        Assert.Equal(854, draft.Width);
        Assert.Equal(480, draft.Height);
        Assert.Equal(30, draft.Fps);
        Assert.Equal(PreviewRenderPlan.DraftCrf, draft.Export.Crf);
        Assert.Equal("ultrafast", draft.Export.Preset);
    }

    [Fact]
    public void Build_ClampsTheSliceAtTheStart()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 10)));

        var (_, from, to) = PreviewRenderPlan.Build(project, playhead: 0)!.Value;

        Assert.Equal(0, from);
        Assert.Equal(3, to);
    }

    [Fact]
    public void Build_EmptyProject_ReturnsNull() =>
        Assert.Null(PreviewRenderPlan.Build(TestProjects.Project(), 0));

    [Fact]
    public void Build_KeepsTheAspectOfAPortraitProject()
    {
        var project = TestProjects.Project(1080, 1920, 60)
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 4)));

        var draft = PreviewRenderPlan.Build(project, 2)!.Value.Project;

        Assert.Equal(480, draft.Height);
        Assert.Equal(270, draft.Width);
    }

    [Fact]
    public void Slice_RespectsSpeedAndRegeneratesIds()
    {
        var item = TestProjects.Media("a.mp4", 0, 10, speed: 2); // 5 s on the timeline
        item.Id = "original";
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Video, "V", item));

        var slice = PreviewRenderPlan.Slice(project, 1, 2);

        var cut = Assert.Single(slice.Tracks[0].Items);
        Assert.NotEqual("original", cut.Id);
        Assert.Equal(0, cut.TimelineStart);
        Assert.Equal(2, cut.SourceIn);
        Assert.Equal(4, cut.SourceOut);
        Assert.Equal(1, cut.Duration);
        Assert.Equal(2, cut.Speed);
    }

    [Fact]
    public void Slice_KeepsEffectsAndTextDeepCopied()
    {
        var item = TestProjects.Text("Olá", 0, 5, overlay => overlay.FontSize = 72);
        item.Effects.Add(new EffectInstance { TypeId = EffectPresets.Blur, Parameters = { ["sigma"] = "3" } });
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Text, "T", item));

        var slice = PreviewRenderPlan.Slice(project, 1, 3);

        var cut = Assert.Single(slice.Tracks[0].Items);
        Assert.Equal(0, cut.TimelineStart);
        Assert.Equal(2, cut.Duration);
        Assert.Equal("Olá", cut.Text!.Content);
        Assert.Equal(72, cut.Text.FontSize);
        Assert.Equal("3", Assert.Single(cut.Effects).Parameters["sigma"]);
        Assert.NotSame(item.Text, cut.Text);
        Assert.NotSame(item.Effects[0], cut.Effects[0]);
    }

    [Fact]
    public void Slice_ClipsCaptionTimesToTheWindow()
    {
        var item = TestProjects.Caption(10, 1, 5, "linha");
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Captions, "L", item));

        var slice = PreviewRenderPlan.Slice(project, 11, 13);

        var cut = Assert.Single(slice.Tracks[0].Items);
        Assert.Equal(0, cut.TimelineStart);
        Assert.Equal(0, cut.Caption!.Start);
        Assert.Equal(2, cut.Caption.End);
        Assert.Equal("linha", cut.Caption.Text);
    }

    [Fact]
    public void Slice_DropsTracksWithNothingInside()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 2)))
            .With(TestProjects.Track(TrackKind.Audio, "A", TestProjects.Media("b.mp4", 0, 2, at: 8)));

        var slice = PreviewRenderPlan.Slice(project, 0, 3);

        Assert.Single(slice.Tracks);
        Assert.Equal(TrackKind.Video, slice.Tracks[0].Kind);
    }

    [Fact]
    public void Slice_RejectsAnEmptyRange()
    {
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 2)));

        Assert.Throws<ArgumentException>(() => PreviewRenderPlan.Slice(project, 3, 3));
    }
}
