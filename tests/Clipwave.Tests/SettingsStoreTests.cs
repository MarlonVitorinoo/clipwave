using Clipwave.Core.Models;
using Clipwave.Core.Storage;
using Xunit;

namespace Clipwave.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private SettingsStore NewStore() => new(_dir.Sub("settings", "settings.json"));

    [Fact]
    public void MissingFile_YieldsDefaults()
    {
        var settings = NewStore().Current;

        Assert.Equal(60, settings.Capture.Fps);
        Assert.Equal(120, settings.Replay.BufferSeconds);
        Assert.Equal("pt-BR", settings.Ui.Language);
        Assert.True(settings.AutoClip.EventApi);
        Assert.Equal(47100, settings.Privacy.EventApiPort);
    }

    [Fact]
    public void Patch_MergesOnlyProvidedKeys_AndPersists()
    {
        var store = NewStore();

        var patched = store.Patch(new { replay = new { bufferSeconds = 90 } });

        Assert.Equal(90, patched.Replay.BufferSeconds);
        Assert.Equal(60, patched.Capture.Fps);
        Assert.Equal(90, NewStore().Current.Replay.BufferSeconds);
    }

    [Fact]
    public void Patch_KeepsSiblingDefaultsInsideTouchedSection()
    {
        var store = NewStore();

        var patched = store.Patch(new { ui = new { language = "en" } });

        Assert.Equal("en", patched.Ui.Language);
        Assert.False(patched.Ui.StartMinimized);
        Assert.Equal(60, patched.Capture.Fps);
    }

    [Fact]
    public void Patch_RejectsOutOfRangeValues()
    {
        var store = NewStore();

        Assert.Throws<ArgumentException>(() => store.Patch(new { replay = new { bufferSeconds = 5 } }));
        Assert.Equal(120, store.Current.Replay.BufferSeconds);
    }

    [Fact]
    public void Reset_RestoresDefaults()
    {
        var store = NewStore();
        store.Patch(new { capture = new { fps = 144 }, replay = new { bufferSeconds = 300 } });

        var reset = store.Reset();

        Assert.Equal(60, reset.Capture.Fps);
        Assert.Equal(120, reset.Replay.BufferSeconds);
        Assert.Equal(120, NewStore().Current.Replay.BufferSeconds);
    }

    [Fact]
    public void InvalidJson_FallsBackToDefaults()
    {
        var file = _dir.Sub("broken", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{ this is not json");

        var store = new SettingsStore(file);

        Assert.Equal(60, store.Current.Capture.Fps);
        Assert.Equal(120, store.Current.Replay.BufferSeconds);
    }

    [Fact]
    public void OutOfRangeStoredValue_FallsBackToDefaults()
    {
        var file = _dir.Sub("range", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{ "replay": { "bufferSeconds": 9999 } }""");

        var store = new SettingsStore(file);

        Assert.Equal(120, store.Current.Replay.BufferSeconds);
    }

    [Fact]
    public void Changed_IsRaisedWithSnapshot()
    {
        var store = NewStore();
        AppSettings? seen = null;
        store.Changed += snapshot => seen = snapshot;

        store.Patch(new { autoClip = new { enabled = true } });

        Assert.NotNull(seen);
        Assert.True(seen!.AutoClip.Enabled);
    }
}
