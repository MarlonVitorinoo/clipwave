using System.Diagnostics;
using Clipwave.Core.Capture;
using Xunit;

namespace Clipwave.Tests;

/// <summary>Generates a tiny real video with ffmpeg for tests that need media.</summary>
internal static class TestVideo
{
    public static async Task GenerateAsync(FfmpegTool tool, string path, int seconds = 2)
    {
        var startInfo = new ProcessStartInfo(tool.FfmpegPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
                 {
                     "-hide_banner", "-y",
                     "-f", "lavfi", "-i", $"testsrc=duration={seconds}:size=320x240:rate=30",
                     "-f", "lavfi", "-i", $"sine=duration={seconds}",
                     "-shortest", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", path
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, stderr);
    }
}
