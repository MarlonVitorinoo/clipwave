using Clipwave.Core.Library;
using Clipwave.Core.Models;
using Xunit;

namespace Clipwave.Tests;

public sealed class GameLibraryTests
{
    private static ClipMeta Clip(
        string? game,
        DateTimeOffset createdAt,
        double? duration = null,
        long size = 0,
        string title = "clip",
        string? thumbnail = null,
        double? fps = null,
        int? height = null,
        string? codec = null) => new()
    {
        Id = title,
        FileName = $"{(string.IsNullOrWhiteSpace(game) ? ClipMeta.UnnamedGame : game)}\\{title}.mp4",
        Title = title,
        Game = game,
        CreatedAt = createdAt,
        DurationSec = duration,
        SizeBytes = size,
        ThumbnailFile = thumbnail,
        Fps = fps,
        Height = height,
        VideoCodec = codec
    };

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Summarize_GroupsCaseInsensitive_AndKeepsNewestCasing()
    {
        var clips = new[]
        {
            Clip("Valorant", T0),
            Clip("valorant", T0.AddHours(1)),
            Clip(" VALORANT ", T0.AddHours(2))
        };

        var entry = Assert.Single(GameLibrary.Summarize(clips));

        Assert.Equal(3, entry.ClipCount);
        Assert.Equal("VALORANT", entry.Name);
    }

    [Fact]
    public void Summarize_EmptyGameFallsBackToUnnamed()
    {
        var clips = new[]
        {
            Clip(null, T0),
            Clip("", T0.AddMinutes(1)),
            Clip("   ", T0.AddMinutes(2))
        };

        var entry = Assert.Single(GameLibrary.Summarize(clips));

        Assert.Equal(ClipMeta.UnnamedGame, entry.Name);
        Assert.Equal(3, entry.ClipCount);
    }

    [Fact]
    public void Summarize_SumsDurationAndSize_IgnoringNullDurations()
    {
        var clips = new[]
        {
            Clip("Hades II", T0, duration: 10, size: 100),
            Clip("hades ii", T0.AddMinutes(1), duration: null, size: 200),
            Clip("Hades II", T0.AddMinutes(2), duration: 5.5, size: 300)
        };

        var entry = Assert.Single(GameLibrary.Summarize(clips));

        Assert.Equal(15.5, entry.TotalDurationSec);
        Assert.Equal(600, entry.TotalSizeBytes);
    }

    [Fact]
    public void Summarize_LatestClipDrivesCoverQualityAndDate()
    {
        var older = Clip("Elden Ring", T0, thumbnail: "old.jpg", fps: 30, height: 720);
        var newest = Clip("Elden Ring", T0.AddDays(1), thumbnail: "new.jpg", fps: 60, height: 1080, codec: "h264");

        var entry = Assert.Single(GameLibrary.Summarize(new[] { older, newest }));

        Assert.Equal(newest.CreatedAt, entry.LastClipAt);
        Assert.Equal("new.jpg", entry.ThumbnailFile);
        Assert.Equal(60, entry.LatestFps);
        Assert.Contains("1080p", entry.LatestQualityLabel);
        Assert.Contains("60 fps", entry.LatestQualityLabel);
        Assert.Same(newest, entry.RecentClips[0]);
    }

    [Fact]
    public void Summarize_RecentClipsAreCappedAndNewestFirst()
    {
        var clips = Enumerable.Range(0, 5)
            .Select(i => Clip("Hades II", T0.AddMinutes(i), title: $"clip-{i}"))
            .ToArray();

        var entry = Assert.Single(GameLibrary.Summarize(clips, recentLimit: 2));

        Assert.Equal(new[] { "clip-4", "clip-3" }, entry.RecentClips.Select(clip => clip.Id));
    }

    [Fact]
    public void Summarize_SortsByRecentByDefault()
    {
        var clips = new[]
        {
            Clip("A", T0),
            Clip("B", T0.AddHours(2)),
            Clip("C", T0.AddHours(1))
        };

        var names = GameLibrary.Summarize(clips).Select(entry => entry.Name);

        Assert.Equal(new[] { "B", "C", "A" }, names);
    }

    [Fact]
    public void Summarize_SortsByMostClips()
    {
        var clips = new[]
        {
            Clip("A", T0),
            Clip("B", T0.AddMinutes(1)),
            Clip("B", T0.AddMinutes(2)),
            Clip("B", T0.AddMinutes(3)),
            Clip("C", T0.AddMinutes(4)),
            Clip("C", T0.AddMinutes(5))
        };

        var names = GameLibrary.Summarize(clips, sort: GameSort.MostClips).Select(entry => entry.Name);

        Assert.Equal(new[] { "B", "C", "A" }, names);
    }

    [Fact]
    public void Summarize_SortsByName()
    {
        var clips = new[] { Clip("Zelda", T0), Clip("Ação", T0), Clip("Minecraft", T0) };

        var names = GameLibrary.Summarize(clips, sort: GameSort.Name).Select(entry => entry.Name);

        Assert.Equal(new[] { "Ação", "Minecraft", "Zelda" }, names);
    }

    [Fact]
    public void Summarize_SortsBySize()
    {
        var clips = new[]
        {
            Clip("A", T0, size: 10),
            Clip("B", T0, size: 300),
            Clip("C", T0, size: 100)
        };

        var names = GameLibrary.Summarize(clips, sort: GameSort.Size).Select(entry => entry.Name);

        Assert.Equal(new[] { "B", "C", "A" }, names);
    }

    [Theory]
    [InlineData("acao")]
    [InlineData("AÇÃO")]
    [InlineData("Ação")]
    public void Summarize_SearchIgnoresAccentsAndCase(string search)
    {
        var clips = new[] { Clip("Ação", T0), Clip("Zelda", T0) };

        var entry = Assert.Single(GameLibrary.Summarize(clips, search));

        Assert.Equal("Ação", entry.Name);
    }

    [Fact]
    public void Summarize_SearchWithoutMatchReturnsEmpty()
    {
        var clips = new[] { Clip("Ação", T0) };

        Assert.Empty(GameLibrary.Summarize(clips, "nexus"));
    }

    [Fact]
    public void Totals_CountsGamesClipsAndBytes()
    {
        var clips = new[]
        {
            Clip("A", T0, size: 10),
            Clip("a", T0, size: 20),
            Clip("B", T0, size: 30),
            Clip(null, T0, size: 40)
        };

        var totals = GameLibrary.Totals(clips);

        Assert.Equal(3, totals.Games);
        Assert.Equal(4, totals.Clips);
        Assert.Equal(100, totals.SizeBytes);
    }

    [Fact]
    public void MonogramSeed_IsStableAndCaseInsensitive()
    {
        var seed = GameMonogram.Seed("Valorant");

        Assert.Equal(seed, GameMonogram.Seed("Valorant"));
        Assert.Equal(seed, GameMonogram.Seed("valorant"));
        Assert.Equal(seed, GameMonogram.Seed("  VALORANT  "));
        Assert.NotEqual(seed, GameMonogram.Seed("Minecraft"));
        Assert.Equal(GameMonogram.Seed(ClipMeta.UnnamedGame), GameMonogram.Seed(null));
    }

    [Theory]
    [InlineData("Valorant", "VA")]
    [InlineData("Elden Ring", "ER")]
    [InlineData("Sem jogo", "SJ")]
    [InlineData("X", "X")]
    [InlineData("", "?")]
    public void MonogramInitials_AreDerivedFromTheName(string? game, string expected) =>
        Assert.Equal(expected, GameMonogram.Initials(game));

    [Theory]
    [InlineData(0, "0 s")]
    [InlineData(45, "45 s")]
    [InlineData(90, "1 min 30 s")]
    [InlineData(3600 + 14 * 60, "1 h 14 min")]
    public void FormatDuration_IsHumanReadable(double seconds, string expected) =>
        Assert.Equal(expected, GameLibrary.FormatDuration(seconds));
}
