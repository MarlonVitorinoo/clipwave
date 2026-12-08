using Clipwave.Core.Capture;
using Xunit;

namespace Clipwave.Tests;

public class ForegroundWindowWatcherTests
{
    [Theory]
    [InlineData("explorer", "Program Manager", false, false)]
    [InlineData("explorer.exe", "Desktop", false, false)]
    [InlineData("cs2", "Counter-Strike 2", false, true)]
    [InlineData("cs2.exe", "Counter-Strike 2", false, true)]
    [InlineData("cs2", "", false, false)]
    [InlineData("cs2", "Counter-Strike 2", true, false)]
    [InlineData(null, "Protected window", false, false)]
    [InlineData("Clipwave", "Clipwave", false, false)]
    public void Candidate_Filter(string? processName, string windowTitle, bool isToolWindow, bool expected) =>
        Assert.Equal(expected, ForegroundWindowWatcher.IsCaptureCandidate(processName, windowTitle, isToolWindow));

    [Fact]
    public void Dispose_Is_Safe_And_Idempotent_Without_A_Desktop()
    {
        var watcher = new ForegroundWindowWatcher(TimeSpan.FromMilliseconds(10));
        var seen = 0;
        watcher.ForegroundChanged += _ => seen++;

        _ = watcher.Current; // may be null when the session has no foreground window

        watcher.Dispose();
        watcher.Dispose();
        _ = seen;
    }
}
