using Clipwave.Core.Editing.Playback;
using Xunit;

namespace Clipwave.Tests;

public sealed class MediaPlaybackSupportTests
{
    [Theory]
    [InlineData(@"D:\clips\a.mp4")]
    [InlineData(@"D:\clips\a.MP4")]
    [InlineData("a.mov")]
    [InlineData("a.m4v")]
    public void PlayableContainers_DoNotNeedConversion(string path) =>
        Assert.False(MediaPlaybackSupport.NeedsConversion(path));

    [Theory]
    [InlineData(@"D:\clips\a.webm")]
    [InlineData(@"D:\clips\a.mkv")]
    [InlineData(@"D:\clips\a.avi")]
    [InlineData(@"D:\clips\a.gif")]
    [InlineData(@"D:\clips\a.desconhecido")]
    [InlineData(null)]
    [InlineData("")]
    public void OddContainers_NeedConversion(string? path) =>
        Assert.True(MediaPlaybackSupport.NeedsConversion(path));

    [Theory]
    [InlineData("h264", "aac")]
    [InlineData("H264", "AAC")]
    [InlineData("avc1", null)]
    public void KnownSupportedCodecs_PlayDirectly(string video, string? audio) =>
        Assert.False(MediaPlaybackSupport.NeedsConversion("a.mp4", video, audio));

    [Theory]
    [InlineData("vp9", "opus")]
    [InlineData("av1", "aac")]
    [InlineData("h264", "vorbis")]
    [InlineData("hevc", null)]
    public void UnsupportedCodecs_NeedConversion(string video, string? audio) =>
        Assert.True(MediaPlaybackSupport.NeedsConversion("a.mp4", video, audio));

    [Fact]
    public void Normalize_AcceptsPathsAndExtensions()
    {
        Assert.Equal(".mp4", MediaPlaybackSupport.Normalize(@"C:\a\b.MP4"));
        Assert.Equal(".webm", MediaPlaybackSupport.Normalize(".WebM"));
        Assert.Equal("", MediaPlaybackSupport.Normalize("sem-extensao"));
    }
}
