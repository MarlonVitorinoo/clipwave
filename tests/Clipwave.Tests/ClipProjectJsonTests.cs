using System.Text.Json;
using Clipwave.Core.Editing.Project;
using Xunit;

namespace Clipwave.Tests;

public sealed class ClipProjectJsonTests
{
    [Fact]
    public void Extension_IsCwproj() => Assert.Equal(".cwproj", ClipProjectJson.Extension);

    [Fact]
    public void RoundTrip_PreservesEverything()
    {
        var project = FullProject();

        var loaded = ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project));

        Assert.Equal(project.Id, loaded.Id);
        Assert.Equal(project.Name, loaded.Name);
        Assert.Equal(project.CreatedAt, loaded.CreatedAt);
        Assert.Equal(project.Width, loaded.Width);
        Assert.Equal(project.Height, loaded.Height);
        Assert.Equal(project.Fps, loaded.Fps);
        Assert.Equal(project.Export.Crf, loaded.Export.Crf);
        Assert.Equal(3, loaded.Tracks.Count);

        var video = loaded.Tracks[0];
        Assert.Equal(TrackKind.Video, video.Kind);
        var item = Assert.Single(video.Items);
        Assert.Equal("item-1", item.Id);
        Assert.Equal("clips/game.mp4", item.SourcePath);
        Assert.Equal(1, item.SourceIn);
        Assert.Equal(4, item.SourceOut);
        Assert.Equal(0.5, item.TimelineStart);
        Assert.Equal(1.5, item.Speed);
        Assert.Equal(80, item.Volume);
        Assert.True(item.Muted);
        Assert.Equal("blur", Assert.Single(item.Effects).TypeId);
        Assert.False(item.Effects[0].Enabled);
        Assert.Equal("3.5", item.Effects[0].Parameters["sigma"]);

        var text = loaded.Tracks[1];
        Assert.Equal(TrackKind.Text, text.Kind);
        var overlay = Assert.Single(text.Items).Text!;
        Assert.Equal("Olá!", overlay.Content);
        Assert.Equal("Segoe UI", overlay.FontFamily);
        Assert.Equal(TextPositionPreset.TopLeft, overlay.Position.Preset);
        Assert.Equal(0.25, overlay.Position.X);
        Assert.Equal(0.75, overlay.Position.Y);
        Assert.Equal(0.2, overlay.FadeIn);
        Assert.True(overlay.Shadow);

        var caption = Assert.Single(loaded.Tracks[2].Items).Caption!;
        Assert.Equal(0.5, caption.Start);
        Assert.Equal(1.5, caption.End);
        Assert.Equal("Legenda", caption.Text);
    }

    [Fact]
    public void SerializedJson_UsesCamelCaseAndKebabEnums()
    {
        var json = ClipProjectJson.Serialize(FullProject());

        Assert.Contains("\"name\":", json);
        Assert.Contains("\"kind\": \"video\"", json);
        Assert.Contains("\"preset\": \"top-left\"", json);
        Assert.Contains("\"timelineStart\":", json);
    }

    [Fact]
    public void SaveAndLoad_File_RoundTrips()
    {
        using var directory = new TestDirectory();
        var path = directory.Sub("projeto.cwproj");

        ClipProjectJson.Save(FullProject(), path);
        var loaded = ClipProjectJson.Load(path);

        Assert.True(File.Exists(path));
        Assert.Equal("Meu clipe", loaded.Name);
        Assert.Equal(3, loaded.Tracks.Count);
    }

    [Fact]
    public void Deserialize_ClampsOutOfRangeValues()
    {
        var project = TestProjects.Project(width: 10_000, height: 10_001, fps: 1000)
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", -5, 10, -2, speed: 10)));
        project.Export.Crf = 99;
        project.Export.AudioBitrateKbps = 1;
        project.Tracks[0].Volume = 500;
        project.Tracks[0].Items[0].Volume = -50;

        var loaded = ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project));

        Assert.Equal(7680, loaded.Width);
        Assert.Equal(7680, loaded.Height); // 10001 clamped to 7680 (already even)
        Assert.Equal(240, loaded.Fps);
        Assert.Equal(51, loaded.Export.Crf);
        Assert.Equal(64, loaded.Export.AudioBitrateKbps);
        Assert.Equal(200, loaded.Tracks[0].Volume);
        var item = loaded.Tracks[0].Items[0];
        Assert.Equal(4, item.Speed);
        Assert.Equal(0, item.Volume);
        Assert.Equal(0, item.SourceIn);
        Assert.Equal(0, item.TimelineStart);
    }

    [Fact]
    public void Load_RejectsTraversalPath()
    {
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("../evil.mp4", 0, 1)));

        var error = Assert.Throws<ProjectValidationException>(() => ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project)));

        Assert.Contains(error.Errors, message => message.Contains("caminho"));
    }

    [Fact]
    public void Load_RejectsAbsolutePath()
    {
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media(@"C:\clips\a.mp4", 0, 1)));

        Assert.Throws<ProjectValidationException>(() => ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project)));
    }

    [Fact]
    public void Load_RejectsDuplicateIds()
    {
        var first = TestProjects.Media("a.mp4", 0, 1);
        var second = TestProjects.Media("b.mp4", 0, 1);
        second.Id = first.Id;
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Video, "V", first, second));

        var error = Assert.Throws<ProjectValidationException>(() => ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project)));

        Assert.Contains(error.Errors, message => message.Contains("id duplicado"));
    }

    [Fact]
    public void Load_RejectsCaptionEndBeforeStart()
    {
        var item = TestProjects.Caption(0, 2, 1, "volta no tempo");
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Captions, "L", item));

        var error = Assert.Throws<ProjectValidationException>(() => ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project)));

        Assert.Contains(error.Errors, message => message.Contains("legenda"));
    }

    [Fact]
    public void Load_RejectsItemOnWrongTrackKind()
    {
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Text, "T", TestProjects.Media("a.mp4", 0, 1)));

        Assert.Throws<ProjectValidationException>(() => ClipProjectJson.Deserialize(ClipProjectJson.Serialize(project)));
    }

    [Fact]
    public void Deserialize_InvalidJson_ThrowsJsonException() =>
        Assert.Throws<JsonException>(() => ClipProjectJson.Deserialize("{ not json"));

    [Fact]
    public void TryAutosave_InvalidProject_KeepsPreviousFile()
    {
        using var directory = new TestDirectory();
        var path = directory.Sub("auto.cwproj");
        var project = FullProject();
        Assert.True(ClipProjectJson.TryAutosave(project, path, out var error), error);
        var original = File.ReadAllText(path);

        var broken = FullProject();
        broken.Tracks[0].Items[0].Id = broken.Tracks[1].Items[0].Id;

        Assert.False(ClipProjectJson.TryAutosave(broken, path, out var brokenError));
        Assert.NotNull(brokenError);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void Save_SortsItemsByStartTime()
    {
        using var directory = new TestDirectory();
        var path = directory.Sub("ordem.cwproj");
        var track = TestProjects.Track(TrackKind.Video, "V",
            TestProjects.Media("b.mp4", 0, 1, at: 5),
            TestProjects.Media("a.mp4", 0, 1, at: 1));
        var project = TestProjects.Project().With(track);

        ClipProjectJson.Save(project, path);
        var loaded = ClipProjectJson.Load(path);

        Assert.Equal(new[] { 1d, 5d }, loaded.Tracks[0].Items.Select(item => item.TimelineStart));
    }

    private static ClipProject FullProject()
    {
        var project = TestProjects.Project();
        project.Id = "projeto-1";
        project.Name = "Meu clipe";

        var videoItem = TestProjects.Media("clips/game.mp4", 1, 4, 0.5, 1.5);
        videoItem.Id = "item-1";
        videoItem.Volume = 80;
        videoItem.Muted = true;
        videoItem.Effects.Add(new EffectInstance { TypeId = "blur", Enabled = false, Parameters = { ["sigma"] = "3.5" } });

        project.Tracks.Add(TestProjects.Track(TrackKind.Video, "Vídeo", videoItem));
        project.Tracks.Add(TestProjects.Track(TrackKind.Text, "Texto", TestProjects.Text("Olá!", 2, 1.5, overlay =>
        {
            overlay.FontFamily = "Segoe UI";
            overlay.Position.Preset = TextPositionPreset.TopLeft;
            overlay.Position.X = 0.25;
            overlay.Position.Y = 0.75;
            overlay.FadeIn = 0.2;
            overlay.Shadow = true;
        })));
        project.Tracks.Add(TestProjects.Track(TrackKind.Captions, "Legendas", TestProjects.Caption(0, 0.5, 1.5, "Legenda")));
        project.Export.Crf = 18;
        return project;
    }
}
