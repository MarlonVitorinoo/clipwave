using System.Text;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;
using Xunit;

namespace Clipwave.Tests;

public sealed class ClipEditServiceTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private ClipStore NewStore() => new(new ClipStoreOptions
    {
        ClipsDir = _dir.Sub("clips"),
        ThumbnailsDir = _dir.Sub("thumbnails"),
        IndexFile = _dir.Sub("clips.json")
    });

    private async Task<ClipMeta> AddVideoAsync(ClipStore store, FfmpegTool ffmpeg)
    {
        await TestVideo.GenerateAsync(ffmpeg, _dir.Sub("source.mp4"));
        await using var stream = File.OpenRead(_dir.Sub("source.mp4"));
        return await store.AddAsync(new ClipDraft { Game = "Valorant", Title = "Source" }, stream);
    }

    [Fact]
    public async Task Trim_CreatesNewClipAndKeepsOriginal()
    {
        var ffmpeg = new FfmpegTool();
        if (!ffmpeg.IsAvailable)
        {
            return;
        }

        var store = NewStore();
        var source = await AddVideoAsync(store, ffmpeg);
        var service = new ClipEditService(store, ffmpeg, _dir.Sub("edit-tmp"));

        var created = await service.ApplyAsync(source.Id, new ClipEditRequest
        {
            Kind = ClipEditKind.Trim,
            Start = TimeSpan.FromSeconds(0.5),
            Duration = TimeSpan.FromSeconds(1)
        });

        Assert.NotEqual(source.Id, created.Id);
        Assert.Equal(2, store.List().Total);
        Assert.NotNull(store.Get(source.Id));
        Assert.True(File.Exists(store.GetFilePath(source.Id)!));
        Assert.True(File.Exists(store.GetFilePath(created.Id)!));
        Assert.InRange(created.DurationSec!.Value, 0.8, 1.3);
        Assert.Equal(320, created.Width);
        Assert.Equal(240, created.Height);
        Assert.False(Directory.Exists(_dir.Sub("edit-tmp")));
    }

    [Fact]
    public async Task InvalidRequest_KeepsOriginalAndCleansTemp()
    {
        var ffmpeg = new FfmpegTool();
        if (!ffmpeg.IsAvailable)
        {
            return;
        }

        var store = NewStore();
        var source = await AddVideoAsync(store, ffmpeg);
        var service = new ClipEditService(store, ffmpeg, _dir.Sub("edit-tmp"));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ApplyAsync(source.Id, new ClipEditRequest
        {
            Kind = ClipEditKind.Speed,
            Speed = 0
        }));

        Assert.Single(store.List().Items);
        Assert.True(File.Exists(store.GetFilePath(source.Id)!));
        Assert.False(Directory.Exists(_dir.Sub("edit-tmp")));
    }

    [Fact]
    public async Task FfmpegFailure_KeepsOriginalAndCleansTemp()
    {
        var ffmpeg = new FfmpegTool();
        if (!ffmpeg.IsAvailable)
        {
            return;
        }

        var store = NewStore();
        var source = await store.AddAsync(
            new ClipDraft { Game = "Valorant" },
            new MemoryStream(Encoding.UTF8.GetBytes("not a video")));
        var service = new ClipEditService(store, ffmpeg, _dir.Sub("edit-tmp"));

        await Assert.ThrowsAnyAsync<Exception>(() => service.ApplyAsync(source.Id, new ClipEditRequest
        {
            Kind = ClipEditKind.Export
        }));

        Assert.Single(store.List().Items);
        Assert.True(File.Exists(store.GetFilePath(source.Id)!));
        Assert.False(Directory.Exists(_dir.Sub("edit-tmp")));
    }
}
