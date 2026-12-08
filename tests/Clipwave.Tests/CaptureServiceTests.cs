using Clipwave.Core.Capture;
using Xunit;

namespace Clipwave.Tests;

public sealed class CaptureServiceTests : IDisposable
{
    private readonly TestDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Stop_CleansRollingFiles_ButKeepsRecentSaves()
    {
        var buffer = _dir.Sub("buffer");
        var saved = Path.Combine(buffer, "saved");
        Directory.CreateDirectory(saved);

        var rolling = Path.Combine(buffer, "rolling_2026-01-01_00-00-00_000.mp4");
        var recent = Path.Combine(saved, "clipwave_recent_manual.mp4");
        var stale = Path.Combine(saved, "clipwave_stale_manual.mp4");
        File.WriteAllText(rolling, "x");
        File.WriteAllText(recent, "x");
        File.WriteAllText(stale, "x");
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow - TimeSpan.FromHours(2));

        using var service = new CaptureService(new FakeFfmpegTool(), buffer);
        service.Stop();

        Assert.False(File.Exists(rolling));
        // A recent save may still be on its way into the library: it must survive.
        Assert.True(File.Exists(recent));
        Assert.False(File.Exists(stale));
    }
}
