using Clipwave.Core.Storage;
using Xunit;

namespace Clipwave.Tests;

public sealed class StorageRelocationServiceTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private (StorageRelocationService Service, SettingsStore Settings, AppPaths Paths) NewService()
    {
        var paths = AppPaths.Create(_dir.Sub("data"));
        var settings = new SettingsStore(_dir.Sub("settings", "settings.json"));
        return (new StorageRelocationService(paths, settings), settings, paths);
    }

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void ValidateTarget_RefusesSystemDrive()
    {
        var (service, _, _) = NewService();

        var result = service.ValidateTarget(@"C:\Clipwave");

        Assert.False(result.IsValid);
        Assert.Contains("C:", result.Error);
        Assert.False(Directory.Exists(@"C:\Clipwave"));
    }

    [Fact]
    public void ValidateTarget_RefusesRelativePath()
    {
        var (service, _, _) = NewService();

        var result = service.ValidateTarget(@"clips\moved");

        Assert.False(result.IsValid);
        Assert.Contains("absoluto", result.Error);
    }

    [Fact]
    public void ValidateTarget_CreatesFolderAndAcceptsWritablePath()
    {
        var (service, _, _) = NewService();
        var target = _dir.Sub("new-folder");

        var result = service.ValidateTarget(target);

        Assert.True(result.IsValid);
        Assert.Null(result.Error);
        Assert.True(Directory.Exists(target));
        Assert.Empty(Directory.GetFiles(target));
    }

    [Fact]
    public void ValidateTarget_RefusesFolderInsideCurrentLibrary()
    {
        var (service, _, paths) = NewService();

        var result = service.ValidateTarget(Path.Combine(paths.Clips, "inside"));

        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Relocate_MovesEverythingAndUpdatesSettings()
    {
        var (service, settings, paths) = NewService();
        WriteFile(Path.Combine(paths.Clips, "Valorant", "ace.mp4"), "clip-one");
        WriteFile(Path.Combine(paths.Clips, "loose.mp4"), "clip-two");
        WriteFile(Path.Combine(paths.Thumbnails, "ace.jpg"), "thumb");
        WriteFile(Path.Combine(paths.Data, "clips.json"), "[{\"id\":\"1\"}]");
        var target = _dir.Sub("moved");

        await service.RelocateAsync(target, moveExisting: true);

        Assert.Equal("clip-one", File.ReadAllText(Path.Combine(target, "Valorant", "ace.mp4")));
        Assert.Equal("clip-two", File.ReadAllText(Path.Combine(target, "loose.mp4")));
        Assert.Equal("thumb", File.ReadAllText(Path.Combine(target, "thumbnails", "ace.jpg")));
        Assert.Equal("[{\"id\":\"1\"}]", File.ReadAllText(Path.Combine(target, "clips.json")));
        Assert.Equal(Path.GetFullPath(target), Path.GetFullPath(settings.Current.Storage.ClipsDir));
        Assert.Equal(Path.GetFullPath(target), Path.GetFullPath(service.ClipsDirectory));
        Assert.False(File.Exists(Path.Combine(paths.Clips, "Valorant", "ace.mp4")));
        Assert.False(File.Exists(Path.Combine(paths.Thumbnails, "ace.jpg")));
        Assert.False(File.Exists(Path.Combine(paths.Data, "clips.json")));
    }

    [Fact]
    public async Task Relocate_FromCustomLocation_DoesNotDuplicateThumbnailsOrIndex()
    {
        var (service, settings, _) = NewService();
        var first = _dir.Sub("first");
        await service.RelocateAsync(first, moveExisting: false);
        WriteFile(Path.Combine(first, "Game", "clip.mp4"), "clip");
        WriteFile(Path.Combine(first, "thumbnails", "clip.jpg"), "thumb");
        WriteFile(Path.Combine(first, "clips.json"), "index");
        var second = _dir.Sub("second");

        await service.RelocateAsync(second, moveExisting: true);

        Assert.Equal("clip", File.ReadAllText(Path.Combine(second, "Game", "clip.mp4")));
        Assert.Equal("thumb", File.ReadAllText(Path.Combine(second, "thumbnails", "clip.jpg")));
        Assert.Equal("index", File.ReadAllText(Path.Combine(second, "clips.json")));
        Assert.False(File.Exists(Path.Combine(second, "thumbnails", "thumbnails", "clip.jpg")));
        Assert.Equal(Path.GetFullPath(second), Path.GetFullPath(settings.Current.Storage.ClipsDir));
    }

    [Fact]
    public async Task Relocate_FailureMidMove_KeepsEverySourceFileAndSetting()
    {
        var (service, settings, paths) = NewService();
        var first = Path.Combine(paths.Clips, "a.mp4");
        var locked = Path.Combine(paths.Clips, "b.mp4");
        WriteFile(first, "clip-a");
        WriteFile(locked, "clip-b");
        var target = _dir.Sub("moved");

        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => service.RelocateAsync(target, moveExisting: true));
        }

        Assert.Equal("clip-a", File.ReadAllText(first));
        Assert.Equal("clip-b", File.ReadAllText(locked));
        Assert.Equal("", settings.Current.Storage.ClipsDir);
        Assert.Empty(Directory.GetFiles(target, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Relocate_WithoutMoving_OnlyChangesTheSetting()
    {
        var (service, settings, paths) = NewService();
        var source = Path.Combine(paths.Clips, "keep.mp4");
        WriteFile(source, "stays");
        var target = _dir.Sub("future");

        await service.RelocateAsync(target, moveExisting: false);

        Assert.Equal("stays", File.ReadAllText(source));
        Assert.Empty(Directory.GetFiles(target, "*", SearchOption.AllDirectories));
        Assert.Equal(Path.GetFullPath(target), Path.GetFullPath(settings.Current.Storage.ClipsDir));
        Assert.Equal(Path.GetFullPath(target), Path.GetFullPath(service.ClipsDirectory));
        Assert.Equal(Path.Combine(Path.GetFullPath(target), "thumbnails"), service.ThumbnailsDirectory);
    }
}
