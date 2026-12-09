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

    [Fact]
    public void Capture_Foreground_Defaults_Are_Applied()
    {
        var capture = NewStore().Current.Capture;

        Assert.True(capture.AutoDetectForeground);
        Assert.Equal("auto", capture.CaptureMode);
        Assert.Null(capture.PreferredSourceId);
    }

    [Fact]
    public void Legacy_Settings_Without_New_Capture_Keys_Merge_With_Defaults()
    {
        var file = _dir.Sub("legacy", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{ "capture": { "fps": 30 } }""");

        var capture = new SettingsStore(file).Current.Capture;

        Assert.Equal(30, capture.Fps);
        Assert.True(capture.AutoDetectForeground);
        Assert.Equal("auto", capture.CaptureMode);
    }

    [Fact]
    public void Capture_Mode_And_Preferred_Source_Round_Trip()
    {
        var store = NewStore();
        store.Patch(new
        {
            capture = new
            {
                captureMode = "window",
                preferredSourceId = "window:1234",
                autoDetectForeground = false
            }
        });

        var capture = NewStore().Current.Capture;

        Assert.Equal("window", capture.CaptureMode);
        Assert.Equal("window:1234", capture.PreferredSourceId);
        Assert.False(capture.AutoDetectForeground);
    }

    [Fact]
    public void Capture_Mode_Rejects_Unknown_Values()
    {
        var store = NewStore();

        Assert.Throws<ArgumentException>(() => store.Patch(new { capture = new { captureMode = "monitor" } }));
        Assert.Equal("auto", store.Current.Capture.CaptureMode);
    }

    [Fact]
    public void Reset_Clears_Foreground_Capture_Fields()
    {
        var store = NewStore();
        store.Patch(new
        {
            capture = new
            {
                autoDetectForeground = false,
                captureMode = "display",
                preferredSourceId = "window:1234"
            }
        });

        var reset = store.Reset();

        Assert.True(reset.Capture.AutoDetectForeground);
        Assert.Equal("auto", reset.Capture.CaptureMode);
        Assert.Null(reset.Capture.PreferredSourceId);
    }

    [Fact]
    public void Updates_Defaults_Are_Applied()
    {
        var updates = NewStore().Current.Updates;

        Assert.True(updates.AutoCheck);
        Assert.Equal("", updates.FeedUrl);
        Assert.Equal("stable", updates.Channel);
        Assert.Equal("", updates.SkippedVersion);
    }

    [Fact]
    public void Updates_Round_Trip()
    {
        var store = NewStore();
        store.Patch(new
        {
            updates = new
            {
                autoCheck = false,
                feedUrl = "https://api.github.com/repos/japaflowstudio/clipwave",
                skippedVersion = "0.3.0"
            }
        });

        var updates = NewStore().Current.Updates;

        Assert.False(updates.AutoCheck);
        Assert.Equal("https://api.github.com/repos/japaflowstudio/clipwave", updates.FeedUrl);
        Assert.Equal("0.3.0", updates.SkippedVersion);
        Assert.Equal("stable", updates.Channel);
    }

    [Fact]
    public void Updates_Reject_Invalid_Feed_Url_And_Channel()
    {
        var store = NewStore();

        Assert.Throws<ArgumentException>(() => store.Patch(new { updates = new { feedUrl = "not a url" } }));
        Assert.Throws<ArgumentException>(() => store.Patch(new { updates = new { channel = "nightly" } }));
        Assert.Throws<ArgumentException>(() => store.Patch(new { updates = new { skippedVersion = "abc" } }));
        Assert.Equal("", store.Current.Updates.FeedUrl);
    }
}
