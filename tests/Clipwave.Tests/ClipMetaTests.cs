using Clipwave.Core.Models;
using Xunit;

namespace Clipwave.Tests;
public sealed class ClipMetaTests
{
    [Fact]
    public void QualityLabel_CombinesProbedFields()
    {
        var clip = new ClipMeta
        {
            Width = 1920,
            Height = 1080,
            Fps = 60,
            BitrateKbps = 20000,
            VideoCodec = "h264"
        };

        Assert.Equal("1920×1080", clip.ResolutionLabel);
        Assert.Equal("1080p · 60 fps · 20 Mbps · H.264", clip.QualityLabel);
    }

    [Fact]
    public void QualityLabel_FormatsFractionalFpsAndLowBitrate()
    {
        var clip = new ClipMeta { Height = 720, Fps = 29.97, BitrateKbps = 800, VideoCodec = "hevc" };

        Assert.Equal("720p · 29.97 fps · 800 kbps · H.265", clip.QualityLabel);
    }

    [Fact]
    public void Labels_AreNullWithoutMetadata()
    {
        var clip = new ClipMeta();

        Assert.Null(clip.QualityLabel);
        Assert.Null(clip.ResolutionLabel);
    }

    [Fact]
    public void AudioTracksInfo_RoundTripsThroughTheClipIndexJson()
    {
        var clip = new ClipMeta
        {
            AudioTracksInfo = new ClipAudioTracks { GameAudioFile = "jogo/game.m4a", MicAudioFile = "mic/mic.wav" }
        };

        var json = System.Text.Json.JsonSerializer.Serialize(clip, Clipwave.Core.Storage.JsonDefaults.Options);
        var loaded = System.Text.Json.JsonSerializer.Deserialize<ClipMeta>(json, Clipwave.Core.Storage.JsonDefaults.Options)!;

        Assert.Contains("\"audioTracksInfo\"", json);
        Assert.Equal("jogo/game.m4a", loaded.AudioTracksInfo!.GameAudioFile);
        Assert.Equal("mic/mic.wav", loaded.AudioTracksInfo.MicAudioFile);
    }
}
