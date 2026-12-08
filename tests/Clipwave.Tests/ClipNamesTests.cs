using Clipwave.Core.Capture;
using Xunit;
using Clipwave.Core.Models;

namespace Clipwave.Tests;

public class ClipNamesTests
{
    [Fact]
    public void Builds_a_windows_safe_name_from_accented_text()
    {
        using var dir = new TestDirectory();
        var path = ClipNames.Create(dir.Root, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), "Ação épica!", ClipTrigger.AutoAudio);

        Assert.Equal("clipwave_acao-epica_2026-01-02_03-04-05_auto-audio.mp4", Path.GetFileName(path));
    }

    [Fact]
    public void Falls_back_to_clip_when_the_game_is_empty()
    {
        using var dir = new TestDirectory();
        var path = ClipNames.Create(dir.Root, DateTimeOffset.Now, "   ", ClipTrigger.Manual);

        Assert.StartsWith("clipwave_clip_", Path.GetFileName(path));
        Assert.EndsWith("_manual.mp4", Path.GetFileName(path));
    }

    [Fact]
    public void Dedupes_existing_files()
    {
        using var dir = new TestDirectory();
        var at = new DateTimeOffset(2026, 5, 6, 7, 8, 9, TimeSpan.Zero);

        var first = ClipNames.Create(dir.Root, at, "Hades", ClipTrigger.AutoEvent);
        File.WriteAllText(first, "x");
        var second = ClipNames.Create(dir.Root, at, "Hades", ClipTrigger.AutoEvent);
        File.WriteAllText(second, "x");
        var third = ClipNames.Create(dir.Root, at, "Hades", ClipTrigger.AutoEvent);

        Assert.Equal("clipwave_hades_2026-05-06_07-08-09_auto-event.mp4", Path.GetFileName(first));
        Assert.Equal("clipwave_hades_2026-05-06_07-08-09_auto-event-2.mp4", Path.GetFileName(second));
        Assert.Equal("clipwave_hades_2026-05-06_07-08-09_auto-event-3.mp4", Path.GetFileName(third));
    }
}
