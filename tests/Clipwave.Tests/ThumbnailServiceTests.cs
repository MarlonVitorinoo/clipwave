using Clipwave.Core.Capture;
using Clipwave.Core.Logging;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;
using Xunit;

namespace Clipwave.Tests;

public sealed class ThumbnailServiceTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Generate_CreatesThumbnailPersistsItAndSurvivesReload()
    {
        var tool = new FfmpegTool();
        if (!tool.IsAvailable)
        {
            // ffmpeg is fetched by scripts/fetch-ffmpeg.ps1; without it there is nothing to test.
            return;
        }

        var video = _dir.Sub("source.mp4");
        await TestVideo.GenerateAsync(tool, video);

        var clipsDir = _dir.Sub("clips");
        var thumbsDir = _dir.Sub("thumbnails");
        var indexFile = _dir.Sub("clips.json");
        var store = new ClipStore(new ClipStoreOptions { ClipsDir = clipsDir, ThumbnailsDir = thumbsDir, IndexFile = indexFile });

        ClipMeta clip;
        await using (var content = File.OpenRead(video))
        {
            clip = await store.AddAsync(new ClipDraft { Game = "Test" }, content);
        }

        var service = new ThumbnailService(tool, store, thumbsDir, new AppLogger(_dir.Sub("logs")));

        var thumbnail = await service.GenerateAsync(clip);

        Assert.NotNull(thumbnail);
        var file = Path.Combine(thumbsDir, thumbnail!);
        Assert.True(File.Exists(file));
        Assert.True(new FileInfo(file).Length > 0);

        var reloaded = new ClipStore(new ClipStoreOptions { ClipsDir = clipsDir, ThumbnailsDir = thumbsDir, IndexFile = indexFile })
            .Get(clip.Id)!;
        Assert.Equal(thumbnail, reloaded.ThumbnailFile);
        Assert.NotNull(reloaded.DurationSec);
        Assert.InRange(reloaded.DurationSec!.Value, 1.5, 2.5);

        // Already generated: a second call is a cheap no-op.
        Assert.Equal(thumbnail, await service.GenerateAsync(reloaded));
    }

    [Fact]
    public async Task FailedRegeneration_KeepsTheExistingThumbnail()
    {
        var clipsDir = _dir.Sub("clips");
        var thumbsDir = _dir.Sub("thumbnails");
        var store = new ClipStore(new ClipStoreOptions { ClipsDir = clipsDir, ThumbnailsDir = thumbsDir, IndexFile = _dir.Sub("clips.json") });
        ClipMeta clip;
        await using (var content = new MemoryStream(new byte[] { 1, 2, 3 }))
        {
            clip = await store.AddAsync(new ClipDraft { Game = "Test" }, content);
        }

        var existing = Path.Combine(thumbsDir, $"{clip.Id}.jpg");
        await File.WriteAllTextAsync(existing, "old-cover");
        store.Update(clip.Id, new ClipUpdate { ThumbnailFile = $"{clip.Id}.jpg" });
        clip = store.Get(clip.Id)!;

        var ffmpeg = new FakeFfmpegTool
        {
            OnThumbnail = async (_, output, _) =>
            {
                await File.WriteAllTextAsync(output, "half-written");
                throw new IOException("ffmpeg died");
            }
        };
        var service = new ThumbnailService(ffmpeg, store, thumbsDir, new AppLogger(_dir.Sub("logs")));

        var result = await service.GenerateAsync(clip, force: true);

        Assert.Null(result);
        Assert.Equal("old-cover", await File.ReadAllTextAsync(existing));
        Assert.False(File.Exists(existing + ".tmp.jpg"));
    }

    [Fact]
    public void PickTime_StaysInsideShortClips()
    {
        Assert.Equal(1, ThumbnailService.PickTime(TimeSpan.FromSeconds(30)).TotalSeconds, 3);
        Assert.Equal(0.4, ThumbnailService.PickTime(TimeSpan.FromSeconds(2)).TotalSeconds, 3);
        Assert.True(ThumbnailService.PickTime(TimeSpan.FromSeconds(0.1)) < TimeSpan.FromSeconds(0.1));
        Assert.Equal(1, ThumbnailService.PickTime(TimeSpan.Zero).TotalSeconds, 3);
    }
}
