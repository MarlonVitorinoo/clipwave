using System.Diagnostics;
using Clipwave.Core.Models;
using ScreenRecorderLib;

namespace Clipwave.Core.Capture;

/// <summary>
/// Lists what can be recorded right now: monitors and top-level windows.
/// Never throws: without a GPU/desktop session the lists are simply empty,
/// which keeps the app usable (the UI just has nothing to pick).
/// </summary>
public sealed class CaptureSourceCatalog
{
    public IReadOnlyList<CaptureSourceInfo> ListSources()
    {
        var sources = new List<CaptureSourceInfo>();

        try
        {
            foreach (var display in Recorder.GetDisplays())
            {
                var name = string.IsNullOrWhiteSpace(display.FriendlyName) ? display.DeviceName : display.FriendlyName;
                sources.Add(new CaptureSourceInfo(display.DeviceName, name, CaptureSourceKind.Screen));
            }
        }
        catch
        {
            // no desktop session / capture unsupported
        }

        try
        {
            foreach (var window in Recorder.GetWindows())
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(window.Title))
                    {
                        continue;
                    }

                    sources.Add(new CaptureSourceInfo(
                        $"window:{window.Handle}",
                        window.Title,
                        CaptureSourceKind.Window,
                        null,
                        window.Pid is { } pid ? ProcessNameOf(pid) : null));
                }
                catch
                {
                    // one dead window must not kill the list
                }
            }
        }
        catch
        {
            // window enumeration needs a desktop too
        }

        return sources;
    }

    /// <summary>Executable name (e.g. <c>game.exe</c>) for a window's process, when it is still alive.</summary>
    public static string? ProcessNameOf(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName + ".exe";
        }
        catch
        {
            return null;
        }
    }
}
