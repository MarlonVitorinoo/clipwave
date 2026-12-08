using System.Text;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;
using Xunit;

namespace Clipwave.Tests;

public sealed class ClipStoreTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private ClipStore NewStore(DateTimeOffset? now = null) => new(new ClipStoreOptions
    {
        ClipsDir = _dir.Sub("clips"),
        ThumbnailsDir = _dir.Sub("thumbnails"),
        IndexFile = _dir.Sub("clips.json"),
        Now = () => now ?? new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero)
    });

    private static Task<ClipMeta> Add(ClipStore store, string game, string content = "video", ClipTrigger trigger = ClipTrigger.Manual, double? duration = null)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        return store.AddAsync(
            new ClipDraft { Game = game, Trigger = trigger, DurationSec = duration },
            new MemoryStream(bytes));
    }

    [Fact]
    public async Task Add_BuildsSafeFileName()
    {
        var store = NewStore();

        var clip = await Add(store, "Séíx's Game: Ação! (2024)", trigger: ClipTrigger.AutoEvent);

        Assert.Equal("seix-s-game-acao-2024_2024-05-06_07-08-09_auto-event.mp4", clip.FileName);
        Assert.Equal(ClipTrigger.AutoEvent, clip.Trigger);
        Assert.True(File.Exists(Path.Combine(store.ClipsDirectory, clip.FileName)));
        Assert.Equal("video", await File.ReadAllTextAsync(Path.Combine(store.ClipsDirectory, clip.FileName)));
    }

    [Fact]
    public async Task Add_DedupesSameName()
    {
        var store = NewStore();

        var first = await Add(store, "Valorant");
        var second = await Add(store, "Valorant");

        Assert.EndsWith("_manual.mp4", first.FileName);
        Assert.EndsWith("_manual-2.mp4", second.FileName);
    }

    [Fact]
    public async Task Add_UsesFallbackSlugAndExtension()
    {
        var store = NewStore();

        var clip = await store.AddAsync(
            new ClipDraft { Title = "Clip", Ext = "../MKV" },
            new MemoryStream(new byte[] { 1, 2, 3 }));

        Assert.StartsWith("clip_2024-05-06_07-08-09_manual", clip.FileName);
        Assert.EndsWith(".mkv", clip.FileName);
        Assert.Equal(3, clip.SizeBytes);
    }

    [Fact]
    public async Task List_FiltersSortsAndPaginates()
    {
        var store = NewStore();
        var small = await Add(store, "Valorant", "a", duration: 10);
        var medium = await Add(store, "Minecraft", "bb", duration: 30);
        var large = await Add(store, "Valorant", "ccc", duration: 20);
        store.Update(medium.Id, new ClipUpdate { Favorite = true, Tags = new[] { "chill" } });

        var byGame = store.List(new ClipFilter { Game = "valorant" });
        Assert.Equal(2, byGame.Total);

        var favorites = store.List(new ClipFilter { Favorite = true });
        Assert.Single(favorites.Items);
        Assert.Equal(medium.Id, favorites.Items[0].Id);

        var search = store.List(new ClipFilter { Search = "chill" });
        Assert.Equal(medium.Id, Assert.Single(search.Items).Id);

        var largest = store.List(new ClipFilter { Sort = ClipSort.Largest });
        Assert.Equal(large.Id, largest.Items[0].Id);

        var oldest = store.List(new ClipFilter { Sort = ClipSort.Oldest });
        Assert.Equal(small.Id, oldest.Items[0].Id);

        var longest = store.List(new ClipFilter { Sort = ClipSort.Longest });
        Assert.Equal(medium.Id, longest.Items[0].Id);

        var page = store.List(new ClipFilter { Page = 2, PageSize = 2 });
        Assert.Equal(3, page.Total);
        Assert.Single(page.Items);
        Assert.Equal(2, page.Page);
    }

    [Fact]
    public async Task Update_PersistsAcrossInstances()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant");

        store.Update(clip.Id, new ClipUpdate { Title = "Ace 1v5", Favorite = true });

        var reloaded = NewStore().Get(clip.Id);
        Assert.NotNull(reloaded);
        Assert.Equal("Ace 1v5", reloaded!.Title);
        Assert.True(reloaded.Favorite);
    }

    [Fact]
    public async Task Delete_RemovesIndexAndFile()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant");
        var file = Path.Combine(store.ClipsDirectory, clip.FileName);

        Assert.True(await store.DeleteAsync(clip.Id));
        Assert.False(await store.DeleteAsync(clip.Id));
        Assert.False(File.Exists(file));
        Assert.Null(store.Get(clip.Id));
        Assert.Equal(0, store.List().Total);
    }

    [Fact]
    public async Task CorruptIndex_IsQuarantined()
    {
        var store = NewStore();
        await Add(store, "Valorant");
        var indexFile = _dir.Sub("clips.json");
        await File.WriteAllTextAsync(indexFile, "{ nope");

        var reopened = NewStore();

        Assert.Equal(0, reopened.List().Total);
        Assert.Single(Directory.GetFiles(_dir.Sub(""), "clips.json.corrupt-*"));
    }

    [Fact]
    public async Task GetFilePath_ResolvesInsideClipsDirectory()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant");

        Assert.Equal(Path.Combine(store.ClipsDirectory, clip.FileName), store.GetFilePath(clip.Id));
        Assert.Null(store.GetFilePath("missing"));
    }

    [Fact]
    public async Task ListGames_ReturnsDistinctSortedNonEmptyGames()
    {
        var store = NewStore();
        await Add(store, "Valorant");
        await Add(store, "valorant");
        await Add(store, "Minecraft");
        await Add(store, "");

        Assert.Equal(new[] { "Minecraft", "Valorant" }, store.ListGames());
    }

    [Fact]
    public async Task AutomaticFilter_SplitsManualAndAutoTriggers()
    {
        var store = NewStore();
        await Add(store, "A", trigger: ClipTrigger.Manual);
        await Add(store, "B", trigger: ClipTrigger.AutoAudio);
        await Add(store, "C", trigger: ClipTrigger.AutoEvent);

        Assert.Equal(2, store.List(new ClipFilter { Automatic = true }).Total);
        Assert.Equal(1, store.List(new ClipFilter { Automatic = false }).Total);
    }

    [Fact]
    public async Task ThumbnailUpdate_Persists()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant");

        store.Update(clip.Id, new ClipUpdate { ThumbnailFile = "cover.jpg" });

        Assert.Equal("cover.jpg", NewStore().Get(clip.Id)!.ThumbnailFile);
    }

    [Fact]
    public async Task ReplaceMedia_SwapsFileAndMetadata()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant", "old", duration: 5);

        var replaced = await store.ReplaceMediaAsync(
            clip.Id,
            new MemoryStream(Encoding.UTF8.GetBytes("new-content")),
            durationSec: 12);

        Assert.Equal("new-content", await File.ReadAllTextAsync(Path.Combine(store.ClipsDirectory, clip.FileName)));
        Assert.Equal(12, replaced.DurationSec);
        Assert.Equal(11, replaced.SizeBytes);

        var reloaded = NewStore().Get(clip.Id)!;
        Assert.Equal(12, reloaded.DurationSec);
        Assert.Equal(11, reloaded.SizeBytes);
    }

    [Fact]
    public async Task ReplaceMedia_UnknownClipThrows()
    {
        var store = NewStore();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.ReplaceMediaAsync("missing", new MemoryStream(new byte[] { 1 })));
    }

    [Fact]
    public async Task ConcurrentAdds_GetDistinctFileNames()
    {
        var store = NewStore();
        var gated = new GatedStream();

        // Parked inside the copy, so its .part file is already open when the second add runs.
        var first = store.AddAsync(new ClipDraft { Game = "Valorant" }, gated);
        var second = store.AddAsync(new ClipDraft { Game = "Valorant" }, new MemoryStream(Encoding.UTF8.GetBytes("second")));

        gated.Release();
        var a = await first;
        var b = await second;

        Assert.NotEqual(a.FileName, b.FileName);
        Assert.Equal(2, store.List().Total);
        Assert.True(File.Exists(Path.Combine(store.ClipsDirectory, a.FileName)));
        Assert.True(File.Exists(Path.Combine(store.ClipsDirectory, b.FileName)));
    }

    [Theory]
    [InlineData("""{ "id": "abc", "fileName": "safe.mp4", "title": "t", "thumbnailFile": "../victim.jpg" }""")]
    [InlineData("""{ "id": "../evil", "fileName": "safe.mp4", "title": "t" }""")]
    public async Task Index_WithTraversalNames_IsQuarantined(string entry)
    {
        Directory.CreateDirectory(_dir.Sub("clips"));
        Directory.CreateDirectory(_dir.Sub("thumbnails"));
        var victim = _dir.Sub("victim.jpg");
        await File.WriteAllTextAsync(victim, "keep me");
        await File.WriteAllTextAsync(_dir.Sub("clips.json"), $$"""
            { "version": 1, "clips": [ {{entry}} ] }
            """);

        var store = NewStore();

        Assert.Equal(0, store.List().Total);
        Assert.Single(Directory.GetFiles(_dir.Sub(""), "clips.json.corrupt-*"));
        await store.DeleteAsync("abc");
        Assert.True(File.Exists(victim));
    }

    /// <summary>Reads block until the test releases them: lets two adds really overlap.</summary>
    private sealed class GatedStream : Stream
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate.TrySetResult();

        public override int Read(byte[] buffer, int offset, int count) => 0;

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => GateAsync();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(GateAsync());

        private async Task<int> GateAsync()
        {
            await _gate.Task;
            return 0;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0;
        public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }
}
