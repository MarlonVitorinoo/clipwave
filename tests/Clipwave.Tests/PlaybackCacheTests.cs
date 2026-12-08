using Clipwave.Core.Editing.Playback;
using Xunit;

namespace Clipwave.Tests;

public sealed class PlaybackCacheTests
{
    [Fact]
    public void KeyFor_IsStableAndPathSizeAndTimeSensitive()
    {
        var time = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var key = PlaybackCache.KeyFor(@"D:\clips\a.mp4", 100, time);

        Assert.Equal(key, PlaybackCache.KeyFor(@"D:\clips\a.mp4", 100, time));
        Assert.NotEqual(key, PlaybackCache.KeyFor(@"D:\clips\b.mp4", 100, time));
        Assert.NotEqual(key, PlaybackCache.KeyFor(@"D:\clips\a.mp4", 101, time));
        Assert.NotEqual(key, PlaybackCache.KeyFor(@"D:\clips\a.mp4", 100, time.AddSeconds(1)));
        Assert.Equal(20, key.Length);
    }

    [Fact]
    public void KeyFor_FileInfo_UsesTheFileIdentity()
    {
        using var directory = new TestDirectory();
        var path = directory.Sub("clip.mp4");
        File.WriteAllBytes(path, new byte[64]);
        var file = new FileInfo(path);

        Assert.Equal(
            PlaybackCache.KeyFor(path, file.Length, file.LastWriteTimeUtc),
            PlaybackCache.KeyFor(file));
    }

    [Fact]
    public void StoreThenFind_RoundTrips()
    {
        using var directory = new TestDirectory();
        var cache = new PlaybackCache(directory.Sub("playback"));
        var temp = cache.TempPathFor("abc");
        File.WriteAllText(temp, "mp4");

        var stored = cache.Store("abc", temp);

        Assert.Equal(stored, cache.Find("abc"));
        Assert.True(File.Exists(stored));
        Assert.False(File.Exists(temp));
        Assert.Null(cache.Find("nao-existe"));
    }

    [Fact]
    public void Remove_DeletesTheEntry()
    {
        using var directory = new TestDirectory();
        var cache = new PlaybackCache(directory.Sub("playback"));
        var temp = cache.TempPathFor("abc");
        File.WriteAllText(temp, "mp4");
        cache.Store("abc", temp);

        cache.Remove("abc");

        Assert.Null(cache.Find("abc"));
    }

    [Fact]
    public void Cleanup_DeletesEntriesOlderThanMaxAge()
    {
        using var directory = new TestDirectory();
        var cache = new PlaybackCache(directory.Sub("playback"));
        var oldTemp = cache.TempPathFor("velho");
        var newTemp = cache.TempPathFor("novo");
        File.WriteAllText(oldTemp, "old");
        File.WriteAllText(newTemp, "new");
        var old = cache.Store("velho", oldTemp);
        cache.Store("novo", newTemp);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-30));

        var removed = cache.Cleanup(TimeSpan.FromDays(7));

        Assert.Equal(1, removed);
        Assert.Null(cache.Find("velho"));
        Assert.NotNull(cache.Find("novo"));
    }

    [Fact]
    public void Cleanup_TrimsToMaxBytesOldestFirst()
    {
        using var directory = new TestDirectory();
        var cache = new PlaybackCache(directory.Sub("playback"));
        for (var index = 0; index < 3; index++)
        {
            var temp = cache.TempPathFor($"item{index}");
            File.WriteAllBytes(temp, new byte[100]);
            cache.Store($"item{index}", temp);
            File.SetLastWriteTimeUtc(cache.PathFor($"item{index}"), DateTime.UtcNow.AddMinutes(-10 + index));
        }

        var removed = cache.Cleanup(TimeSpan.FromDays(7), maxBytes: 150);

        Assert.Equal(2, removed);
        Assert.NotNull(cache.Find("item2"));
        Assert.Null(cache.Find("item0"));
        Assert.Null(cache.Find("item1"));
    }

    [Fact]
    public void Cleanup_MissingDirectory_DoesNothing()
    {
        using var directory = new TestDirectory();
        var cache = new PlaybackCache(directory.Sub("nunca-criada"));

        Assert.Equal(0, cache.Cleanup(TimeSpan.FromDays(1)));
    }
}
