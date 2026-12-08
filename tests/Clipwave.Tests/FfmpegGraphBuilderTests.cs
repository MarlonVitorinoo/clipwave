using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class FfmpegGraphBuilderTests
{
    private static FfmpegGraph Build(ClipProject project, FfmpegGraphOptions? options = null) =>
        FfmpegGraphBuilder.Build(project, options ?? TestProjects.Options());

    private static int IndexOf(FfmpegGraph graph, string fragment) =>
        graph.FilterComplex.IndexOf(fragment, StringComparison.Ordinal);

    private static string ArgumentAfter(IReadOnlyList<string> arguments, string flag) =>
        arguments[arguments.ToList().IndexOf(flag) + 1];

    [Fact]
    public void SingleVideoItem_TrimsSpeedsScalesAndOverlays()
    {
        var project = TestProjects.Project(1280, 720, 30)
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("clips/a.mp4", 2, 5, at: 1, speed: 2)));

        var graph = Build(project);

        Assert.Equal(new[] { Path.Combine(TestProjects.MediaDirectory, "clips", "a.mp4") }, graph.Inputs);
        Assert.Contains("color=c=black:s=1280x720:r=30:d=2.5", graph.FilterComplex);
        Assert.Contains("trim=start=2:end=5", graph.FilterComplex);
        Assert.Contains("setpts=(PTS-STARTPTS)/2", graph.FilterComplex);
        Assert.Contains("fps=30", graph.FilterComplex);
        Assert.Contains("scale=1280:720:force_original_aspect_ratio=decrease", graph.FilterComplex);
        Assert.Contains("pad=1280:720:(ow-iw)/2:(oh-ih)/2:color=black", graph.FilterComplex);
        Assert.Contains("overlay=eof_action=pass:enable='between(t,1,2.5)'", graph.FilterComplex);
        Assert.Contains("[vout]", graph.FilterComplex);

        Assert.Equal("[vout]", ArgumentAfter(graph.OutputArgs, "-map"));
        Assert.Contains("-an", graph.OutputArgs);
        Assert.Equal("libx264", ArgumentAfter(graph.OutputArgs, "-c:v"));
        Assert.Equal("medium", ArgumentAfter(graph.OutputArgs, "-preset"));
        Assert.Equal("20", ArgumentAfter(graph.OutputArgs, "-crf"));
        Assert.Equal("2.5", ArgumentAfter(graph.OutputArgs, "-t"));
        Assert.Equal(@"D:\out\render.mp4", graph.OutputArgs[^1]);
        Assert.Null(graph.SubtitlePath);
        Assert.Null(graph.SubtitleContent);
    }

    [Fact]
    public void DefaultSpeed_EmitsPlainSetpts()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 2)));

        Assert.Contains("setpts=PTS-STARTPTS", Build(project).FilterComplex);
    }

    [Fact]
    public void MultipleVideoTracks_CompositeInTrackOrder()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "Fundo", TestProjects.Media("a.mp4", 0, 2)))
            .With(TestProjects.Track(TrackKind.Video, "Frente", TestProjects.Media("b.mp4", 0, 2)));

        var graph = Build(project);

        Assert.Equal(2, graph.Inputs.Count);
        var first = IndexOf(graph, "[base0][seg1]overlay");
        var second = IndexOf(graph, "[mix2][seg3]overlay");
        Assert.True(first >= 0 && second > first, graph.FilterComplex);
    }

    [Fact]
    public void MutedVideoTrack_IsNotRendered()
    {
        var track = TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 2));
        track.Muted = true;
        var project = TestProjects.Project().With(track);

        var graph = Build(project);

        Assert.Empty(graph.Inputs);
        Assert.DoesNotContain("overlay", graph.FilterComplex);
    }

    [Fact]
    public void MutedItem_IsNotRendered()
    {
        var mutedVideo = TestProjects.Media("a.mp4", 0, 2);
        mutedVideo.Muted = true;
        var mutedAudio = TestProjects.Media("a.mp4", 0, 2);
        mutedAudio.Muted = true;
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", mutedVideo, TestProjects.Media("b.mp4", 0, 2, at: 2)))
            .With(TestProjects.Track(TrackKind.Audio, "A", mutedAudio));

        var graph = Build(project);

        Assert.Single(graph.Inputs);
        Assert.EndsWith("b.mp4", graph.Inputs[0]);
        Assert.DoesNotContain("atrim", graph.FilterComplex);
    }

    [Fact]
    public void AudioItems_AreTrimmedDelayedAndMixedPerTrack()
    {
        var track = TestProjects.Track(TrackKind.Audio, "Jogo",
            TestProjects.Media("audio/game.m4a", 0, 2, at: 0.5),
            TestProjects.Media("audio/game.m4a", 2, 4, at: 3));
        track.Volume = 50;
        track.AudioRole = AudioTrackRole.Game;
        var project = TestProjects.Project().With(track);

        var graph = Build(project);

        Assert.Equal(2, graph.Inputs.Count); // one input per item
        Assert.Contains("atrim=start=0:end=2,asetpts=PTS-STARTPTS,aresample=48000,aformat=channel_layouts=stereo,adelay=500:all=1", graph.FilterComplex);
        Assert.Contains("atrim=start=2:end=4", graph.FilterComplex);
        Assert.Contains("adelay=3000:all=1", graph.FilterComplex);
        Assert.Contains("amix=inputs=2:duration=longest:normalize=0", graph.FilterComplex);
        Assert.Contains("volume=0.5", graph.FilterComplex);
        Assert.Equal("aac", ArgumentAfter(graph.OutputArgs, "-c:a"));
        Assert.Equal("192k", ArgumentAfter(graph.OutputArgs, "-b:a"));
    }

    [Fact]
    public void ItemVolumeAndSpeed_FeedTheAudioChain()
    {
        var item = TestProjects.Media("a.mp4", 0, 4, speed: 4);
        item.Volume = 150;
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Audio, "A", item));

        var graph = Build(project);

        Assert.Contains("atempo=2,atempo=2", graph.FilterComplex);
        Assert.Contains("volume=1.5", graph.FilterComplex);
    }

    [Fact]
    public void SlowSpeed_UsesAtempoBelowOne()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Audio, "A", TestProjects.Media("a.mp4", 0, 4, speed: 0.25)));

        Assert.Contains("atempo=0.5,atempo=0.5", Build(project).FilterComplex);
    }

    [Fact]
    public void MutedAudioTrack_IsSkipped()
    {
        var track = TestProjects.Track(TrackKind.Audio, "Mic", TestProjects.Media("mic.wav", 0, 2));
        track.Muted = true;
        track.AudioRole = AudioTrackRole.Microphone;
        var project = TestProjects.Project().With(track);

        var graph = Build(project);

        Assert.DoesNotContain(":a]", graph.FilterComplex);
        Assert.Contains("-an", graph.OutputArgs);
    }

    [Fact]
    public void Ducking_CompressesMusicUnderMicrophone()
    {
        var music = TestProjects.Track(TrackKind.Audio, "Música", TestProjects.Media("music.mp3", 0, 4));
        music.AudioRole = AudioTrackRole.Music;
        music.DuckToVoice = true;
        var mic = TestProjects.Track(TrackKind.Audio, "Mic", TestProjects.Media("mic.wav", 0, 4));
        mic.AudioRole = AudioTrackRole.Microphone;
        var project = TestProjects.Project().With(music).With(mic);

        var graph = Build(project);

        Assert.Contains("asplit=2", graph.FilterComplex);
        Assert.Contains("sidechaincompress=threshold=0.03:ratio=8:attack=5:release=250:makeup=1", graph.FilterComplex);
        Assert.Contains("amix=inputs=2:duration=longest:normalize=0[aout]", graph.FilterComplex);
        Assert.Contains("[aout]", graph.OutputArgs);
    }

    [Fact]
    public void NoDuckingWithoutMicrophone()
    {
        var music = TestProjects.Track(TrackKind.Audio, "Música", TestProjects.Media("music.mp3", 0, 4));
        music.DuckToVoice = true;
        var project = TestProjects.Project().With(music);

        Assert.DoesNotContain("sidechaincompress", Build(project).FilterComplex);
    }

    [Fact]
    public void TextAndCaptions_ProduceOneAssFileReferencedByTheGraph()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Text, "T", TestProjects.Text("Não: 'tudo' {bem}", 0, 2)))
            .With(TestProjects.Track(TrackKind.Captions, "L", TestProjects.Caption(1, 0, 1, "Legenda")));

        var graph = Build(project, TestProjects.Options(@"D:\out\final.mp4"));

        Assert.Equal(@"D:\out\final.ass", graph.SubtitlePath);
        Assert.NotNull(graph.SubtitleContent);
        Assert.Equal(2, graph.SubtitleContent!.Split('\n').Count(line => line.StartsWith("Dialogue:")));
        Assert.Contains(@"Não: 'tudo' \{bem\}", graph.SubtitleContent);
        Assert.Contains(@"subtitles='D\:/out/final.ass'", graph.FilterComplex);
        Assert.Contains("[vout]", graph.FilterComplex);
    }

    [Fact]
    public void OverlayTrack_UsesMovieSourceAndCenteredOverlay()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Overlay, "O", TestProjects.Media("images/logo.png", 0, 1, at: 0.5)));

        var graph = Build(project);

        Assert.Empty(graph.Inputs); // movie= opens the file inside the filtergraph
        Assert.Contains(@"movie='D\:/ClipwaveMedia/images/logo.png'", graph.FilterComplex);
        Assert.Contains("scale=w='min(iw,1920)':h='min(ih,1080)':force_original_aspect_ratio=decrease", graph.FilterComplex);
        Assert.Contains("overlay=x=(W-w)/2:y=(H-h)/2:eof_action=repeat:enable='between(t,0.5,1.5)'", graph.FilterComplex);
    }

    [Fact]
    public void ExportPreset_RescalesCapsBitrateAndOverridesCrf()
    {
        var project = TestProjects.Project(1920, 1080, 60)
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 2)));

        var graph = Build(project, new FfmpegGraphOptions
        {
            OutputPath = @"D:\out\render.mp4",
            MediaBaseDirectory = TestProjects.MediaDirectory,
            Preset = RenderPreset.Hd30
        });

        Assert.Contains("scale=1280:720:flags=lanczos", graph.FilterComplex);
        Assert.Contains("fps=30", graph.FilterComplex);
        Assert.Equal("8000k", ArgumentAfter(graph.OutputArgs, "-maxrate"));
        Assert.Equal("16000k", ArgumentAfter(graph.OutputArgs, "-bufsize"));
        Assert.Equal("23", ArgumentAfter(graph.OutputArgs, "-crf"));
    }

    [Fact]
    public void InvalidPresetBitrate_Throws()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("a.mp4", 0, 2)));
        var preset = RenderPreset.Hd30 with { VideoBitrateKbps = 60_000 };

        Assert.Throws<ArgumentOutOfRangeException>(() => Build(project, new FfmpegGraphOptions
        {
            OutputPath = @"D:\out\render.mp4",
            MediaBaseDirectory = TestProjects.MediaDirectory,
            Preset = preset
        }));
    }

    [Fact]
    public void EmptyTimeline_Throws() =>
        Assert.Throws<InvalidOperationException>(() => Build(TestProjects.Project()));

    [Fact]
    public void UnsafeMediaPath_ThrowsValidationException()
    {
        var project = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media(@"..\fora.mp4", 0, 2)));

        Assert.Throws<ProjectValidationException>(() => Build(project));
    }

    [Fact]
    public void Effects_AreCompiledIntoTheSegmentChain()
    {
        var item = TestProjects.Media("a.mp4", 0, 2);
        item.Effects.Add(new EffectInstance { TypeId = EffectPresets.Mirror });
        item.Effects.Add(new EffectInstance { TypeId = EffectPresets.Blur, Parameters = { ["sigma"] = "3" } });
        var project = TestProjects.Project().With(TestProjects.Track(TrackKind.Video, "V", item));

        var graph = Build(project);

        Assert.Contains("hflip,gblur=sigma=3", graph.FilterComplex);
    }

    [Fact]
    public void FilterPath_EscapesWindowsDriveSpacesAndQuotes()
    {
        var quoted = FfmpegFilterPath.Quote(@"C:\Meus Vídeos\it's.ass");

        Assert.Equal(@"'C\:/Meus Vídeos/it'\''s.ass'", quoted);
    }
}
