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
    public async Task Add_BuildsSafeFileNameInsideGameFolder()
    {
        var store = NewStore();

        var clip = await Add(store, "Séíx's Game: Ação! (2024)", trigger: ClipTrigger.AutoEvent);

        Assert.Equal(
            Path.Combine("Séíx's Game- Ação! (2024)", "seix-s-game-acao-2024_2024-05-06_07-08-09_auto-event.mp4"),
            clip.FileName);
        Assert.Equal(ClipTrigger.AutoEvent, clip.Trigger);
        Assert.Equal("Séíx's Game: Ação! (2024)", clip.Game);
        Assert.True(File.Exists(Path.Combine(store.ClipsDirectory, clip.FileName)));
        Assert.Equal("video", await File.ReadAllTextAsync(Path.Combine(store.ClipsDirectory, clip.FileName)));
    }

    [Fact]
    public async Task Add_DedupesSameName()
    {
        var store = NewStore();

        var first = await Add(store, "Valorant");
        var second = await Add(store, "Valorant");

        Assert.StartsWith(Path.Combine("Valorant", ""), first.FileName);
        Assert.Equal(Path.GetDirectoryName(first.FileName), Path.GetDirectoryName(second.FileName));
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

        Assert.Equal(ClipMeta.UnnamedGame, Path.GetDirectoryName(clip.FileName));
        Assert.StartsWith("clip_2024-05-06_07-08-09_manual", Path.GetFileName(clip.FileName));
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
        Assert.False(Directory.Exists(Path.GetDirectoryName(file)));
        Assert.True(Directory.Exists(store.ClipsDirectory));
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
    public async Task GetGameFolderPath_StaysInsideClipsDirectory()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant");
        var root = Path.GetFullPath(store.ClipsDirectory);

        Assert.Equal(
            Path.GetDirectoryName(Path.Combine(root, clip.FileName)),
            store.GetGameFolderPath("valorant"));
        Assert.Equal(Path.Combine(root, ClipMeta.UnnamedGame), store.GetGameFolderPath(null));

        // Traversal text is sanitized into a leaf folder: the result never leaves the clips root.
        foreach (var game in new[] { "..\\..\\Windows", "../..", "C:\\Windows", "..", "CON" })
        {
            var path = store.GetGameFolderPath(game);
            Assert.StartsWith(root + Path.DirectorySeparatorChar, path);
            Assert.Equal(root, Path.GetDirectoryName(path));
        }

        // Resolving a folder must not create it: only revealing or saving does.
        Assert.False(Directory.Exists(store.GetGameFolderPath("Ghost")));
    }

    [Fact]
    public async Task ListGames_ReturnsDistinctSortedNonEmptyGames()
    {
        var store = NewStore();
        await Add(store, "Valorant");
        await Add(store, "valorant");
        await Add(store, "Minecraft");
        await Add(store, "");

        Assert.Equal(new[] { "Minecraft", ClipMeta.UnnamedGame, "Valorant" }, store.ListGames());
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
    [InlineData("""{ "id": "abc", "fileName": "..\\victim.mp4", "title": "t" }""")]
    [InlineData("""{ "id": "abc", "fileName": "C:\\victim.mp4", "title": "t" }""")]
    [InlineData("""{ "id": "abc", "fileName": "Valorant\\..\\..\\victim.mp4", "title": "t" }""")]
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

    [Theory]
    [InlineData("Valorant", "Valorant")]
    [InlineData("  Counter-Strike 2  ", "Counter-Strike 2")]
    [InlineData("Ação 2", "Ação 2")]
    [InlineData("A/B:C*D?E\"F<G>H|I", "A-B-C-D-E-F-G-H-I")]
    [InlineData("CON", "CON_")]
    [InlineData("con", "con_")]
    [InlineData("PRN.txt", "PRN_.txt")]
    [InlineData("Game...", "Game")]
    [InlineData("", ClipMeta.UnnamedGame)]
    [InlineData("   ", ClipMeta.UnnamedGame)]
    [InlineData("...", ClipMeta.UnnamedGame)]
    public void GameFolderName_Sanitizes(string input, string expected) =>
        Assert.Equal(expected, ClipStore.GameFolderName(input));

    [Fact]
    public void GameFolderName_CapsLength()
    {
        var name = ClipStore.GameFolderName(new string('a', 80));

        Assert.Equal(60, name.Length);
    }

    [Fact]
    public async Task Add_ReusesFolderIgnoringCase()
    {
        var store = NewStore();

        var first = await Add(store, "Valorant");
        var second = await Add(store, "valorant");

        Assert.Equal(Path.GetDirectoryName(first.FileName), Path.GetDirectoryName(second.FileName));
        Assert.Single(Directory.GetDirectories(_dir.Sub("clips")));
    }

    [Fact]
    public async Task Boot_MigratesLooseClipsIntoGameFolders_Idempotently()
    {
        Directory.CreateDirectory(_dir.Sub("clips"));
        Directory.CreateDirectory(_dir.Sub("thumbnails"));
        await File.WriteAllTextAsync(_dir.Sub("clips", "a.mp4"), "a");
        await File.WriteAllTextAsync(_dir.Sub("clips", "b.mp4"), "b");
        await File.WriteAllTextAsync(_dir.Sub("clips.json"), """
            { "version": 1, "clips": [
              { "id": "one", "fileName": "a.mp4", "title": "A", "game": "Valorant" },
              { "id": "two", "fileName": "b.mp4", "title": "B" },
              { "id": "three", "fileName": "missing.mp4", "title": "C", "game": "Ghost" }
            ] }
            """);

        var store = NewStore();

        var one = store.Get("one")!;
        Assert.Equal(Path.Combine("Valorant", "a.mp4"), one.FileName);
        Assert.True(File.Exists(Path.Combine(store.ClipsDirectory, one.FileName)));
        Assert.False(File.Exists(_dir.Sub("clips", "a.mp4")));
        // Old entries have no capture metadata: labels stay empty instead of throwing.
        Assert.Null(one.QualityLabel);
        Assert.Null(one.ResolutionLabel);

        var two = store.Get("two")!;
        Assert.Equal(Path.Combine(ClipMeta.UnnamedGame, "b.mp4"), two.FileName);
        Assert.Equal(ClipMeta.UnnamedGame, two.Game);

        // A missing file must not break the boot or fabricate a path.
        Assert.Equal("missing.mp4", store.Get("three")!.FileName);

        var reopened = NewStore();
        Assert.Equal(one.FileName, reopened.Get("one")!.FileName);
        Assert.Equal(two.FileName, reopened.Get("two")!.FileName);
        Assert.Equal(2, Directory.GetDirectories(_dir.Sub("clips")).Length);
    }

    [Fact]
    public async Task Boot_MigrationDedupesInsideFolderWithoutOverwriting()
    {
        Directory.CreateDirectory(_dir.Sub("clips", "Valorant"));
        Directory.CreateDirectory(_dir.Sub("thumbnails"));
        await File.WriteAllTextAsync(_dir.Sub("clips", "a.mp4"), "loose");
        await File.WriteAllTextAsync(_dir.Sub("clips", "Valorant", "a.mp4"), "existing");
        await File.WriteAllTextAsync(_dir.Sub("clips.json"), """
            { "version": 1, "clips": [
              { "id": "one", "fileName": "a.mp4", "title": "A", "game": "Valorant" }
            ] }
            """);

        var store = NewStore();

        var migrated = store.Get("one")!;
        Assert.Equal(Path.Combine("Valorant", "a-2.mp4"), migrated.FileName);
        Assert.Equal("loose", await File.ReadAllTextAsync(Path.Combine(store.ClipsDirectory, migrated.FileName)));
        Assert.Equal("existing", await File.ReadAllTextAsync(_dir.Sub("clips", "Valorant", "a.mp4")));
    }

    [Fact]
    public async Task Update_GameMovesFileToNewFolder()
    {
        var store = NewStore();
        var clip = await Add(store, "Valorant");
        var oldPath = Path.Combine(store.ClipsDirectory, clip.FileName);

        var updated = store.Update(clip.Id, new ClipUpdate { Game = "Minecraft" });

        Assert.Equal(Path.Combine("Minecraft", Path.GetFileName(clip.FileName)), updated.FileName);
        Assert.False(File.Exists(oldPath));
        Assert.False(Directory.Exists(Path.Combine(store.ClipsDirectory, "Valorant")));
        Assert.True(File.Exists(Path.Combine(store.ClipsDirectory, updated.FileName)));
        Assert.Equal("Minecraft", NewStore().Get(clip.Id)!.Game);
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
