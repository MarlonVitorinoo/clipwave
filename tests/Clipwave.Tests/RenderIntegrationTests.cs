using System.Diagnostics;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

/// <summary>
/// Real renders through the bundled ffmpeg: string assertions in the unit tests are not
/// proof that the binary accepts the graph, so these tests encode actual video.
/// </summary>
public sealed class RenderIntegrationTests
{
    [Fact]
    public async Task SmokeRender_TwoSegmentsSpeedEffectTextAndCaption_ProducesValidMp4()
    {
        using var directory = new TestDirectory();
        var ffmpeg = new FfmpegTool();
        Assert.True(ffmpeg.IsAvailable, "ffmpeg do tools/ é necessário para este teste");
        var source = directory.Sub("media", "source.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        await TestVideo.GenerateAsync(ffmpeg, source, seconds: 3);

        var project = TestProjects.Project(320, 240, 30);
        var video = TestProjects.Track(TrackKind.Video, "Jogo",
            TestProjects.Media("media/source.mp4", 0, 1.2),
            TestProjects.Media("media/source.mp4", 1.2, 2.4, at: 1.2, speed: 2));
        video.Items[0].Effects.Add(new EffectInstance
        {
            TypeId = EffectPresets.ColorGrade,
            Parameters = { ["contrast"] = "1.2" }
        });
        project.Tracks.Add(video);
        project.Tracks.Add(TestProjects.Track(TrackKind.Audio, "Áudio", TestProjects.Media("media/source.mp4", 0, 1.8)));
        project.Tracks.Add(TestProjects.Track(TrackKind.Text, "Texto",
            TestProjects.Text("Não é possível: coração d'água!", 0.3, 1.0, overlay => overlay.FadeIn = 0.2)));
        project.Tracks.Add(TestProjects.Track(TrackKind.Captions, "Legendas",
            TestProjects.Caption(0.9, 0, 0.6, "Legenda em português")));

        var output = directory.Sub("out", "smoke.mp4");
        var service = new RenderService(ffmpeg);
        var progress = new List<RenderProgress>();
        var completed = new List<RenderResult>();
        service.RenderProgress += progress.Add;
        service.RenderCompleted += completed.Add;

        var result = await service.RenderAsync(new RenderJob
        {
            Project = project,
            OutputPath = output,
            MediaBaseDirectory = directory.Root,
            Preset = RenderPreset.Hd30,
            Timeout = TimeSpan.FromMinutes(3)
        });

        Assert.True(File.Exists(output));
        Assert.Single(completed);
        Assert.NotEmpty(progress);
        Assert.InRange(result.Duration.TotalSeconds, 1.5, 2.1);
        Assert.Equal(1280, result.Width);
        Assert.Equal(720, result.Height);
        Assert.True(result.HasAudio);

        var probe = await ffmpeg.ProbeAsync(output);
        Assert.True(probe.HasAudio);
        Assert.Equal(1280, probe.Width);
        Assert.Equal(720, probe.Height);
        Assert.Empty(Directory.EnumerateFiles(directory.Root, "*.clipwave-*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AllEffectsAndOverlay_RenderThroughRealFfmpeg()
    {
        using var directory = new TestDirectory();
        var ffmpeg = new FfmpegTool();
        Assert.True(ffmpeg.IsAvailable, "ffmpeg do tools/ é necessário para este teste");
        var source = directory.Sub("media", "source.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        await TestVideo.GenerateAsync(ffmpeg, source, seconds: 2);
        await GeneratePngAsync(ffmpeg, directory.Sub("media", "logo.png"));

        var item = TestProjects.Media("media/source.mp4", 0, 1);
        item.Effects.AddRange(new[]
        {
            Effect(EffectPresets.ColorGrade, ("brightness", "0.1"), ("contrast", "1.1"), ("saturation", "1.2")),
            Effect(EffectPresets.Vignette, ("angle", "30")),
            Effect(EffectPresets.Sharpen, ("amount", "0.8")),
            Effect(EffectPresets.Blur, ("sigma", "2")),
            Effect(EffectPresets.Grayscale),
            Effect(EffectPresets.Sepia),
            Effect(EffectPresets.ZoomPunch, ("zoom", "1.1")),
            Effect(EffectPresets.Mirror),
            Effect(EffectPresets.Fade, ("in", "0.1"), ("out", "0.1")),
            Effect(EffectPresets.FilmGrain, ("strength", "10")),
            Effect(EffectPresets.ChromaKey, ("color", "#00FF00"), ("similarity", "0.2"), ("blend", "0.1"))
        });

        var project = TestProjects.Project(320, 240, 30)
            .With(TestProjects.Track(TrackKind.Video, "Vídeo", item))
            .With(TestProjects.Track(TrackKind.Overlay, "Overlay", TestProjects.Media("media/logo.png", 0, 0.5, at: 0.3)))
            .With(TestProjects.Track(TrackKind.Audio, "Áudio", TestProjects.Media("media/source.mp4", 0, 1)));

        var output = directory.Sub("out", "effects.mp4");
        var result = await new RenderService(ffmpeg).RenderAsync(new RenderJob
        {
            Project = project,
            OutputPath = output,
            MediaBaseDirectory = directory.Root,
            Timeout = TimeSpan.FromMinutes(3)
        });

        Assert.True(result.Duration.TotalSeconds > 0.8);
        Assert.Equal(320, result.Width);
        Assert.Equal(240, result.Height);
        Assert.True(result.HasAudio);
    }

    private static EffectInstance Effect(string type, params (string Key, string Value)[] parameters)
    {
        var effect = new EffectInstance { TypeId = type };
        foreach (var (key, value) in parameters)
        {
            effect.Parameters[key] = value;
        }

        return effect;
    }

    private static async Task GeneratePngAsync(FfmpegTool ffmpeg, string path)
    {
        var startInfo = new ProcessStartInfo(ffmpeg.FfmpegPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
                 {
                     "-hide_banner", "-y",
                     "-f", "lavfi", "-i", "color=c=red:s=64x64:d=1",
                     "-frames:v", "1", path
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, stderr);
    }
}
