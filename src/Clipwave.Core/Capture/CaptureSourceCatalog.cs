using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Clipwave.Core.Models;
using ScreenRecorderLib;

namespace Clipwave.Core.Capture;

/// <summary>A monitor as the recorder sees it, with its index and screen-space bounds.</summary>
public sealed record DisplayInfo(int Index, string DeviceName, string FriendlyName, Rectangle Bounds);

/// <summary>Chosen capture source plus why it was chosen and whether it is a fallback.</summary>
/// <param name="Source">Null only when no capture source exists at all (headless session).</param>
public sealed record CaptureResolution(CaptureSourceInfo? Source, string Reason, bool FellBack);

/// <summary>
/// Lists what can be recorded right now (monitors and top-level windows) and picks the
/// best source for a foreground window. Never throws: without a GPU/desktop session the
/// lists are simply empty, which keeps the app usable (the UI just has nothing to pick).
/// </summary>
public sealed class CaptureSourceCatalog
{
    public IReadOnlyList<CaptureSourceInfo> ListSources()
    {
        var sources = new List<CaptureSourceInfo>();

        foreach (var display in GetDisplays())
        {
            var name = string.IsNullOrWhiteSpace(display.FriendlyName) ? display.DeviceName : display.FriendlyName;
            sources.Add(new CaptureSourceInfo(display.DeviceName, name, CaptureSourceKind.Screen));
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

    /// <summary>Monitors with their index and bounds; empty when there is no desktop session.</summary>
    public IReadOnlyList<DisplayInfo> GetDisplays()
    {
        var displays = new List<DisplayInfo>();
        var monitorBounds = MonitorBoundsByDevice();

        try
        {
            var index = 0;
            foreach (var display in Recorder.GetDisplays())
            {
                try
                {
                    var rect = display.SourceRect;
                    var bounds = monitorBounds.TryGetValue(display.DeviceName, out var monitor) && !monitor.IsEmpty
                        ? monitor
                        : rect.Width > 0 && rect.Height > 0
                            ? new Rectangle(
                                (int)Math.Round(rect.Left),
                                (int)Math.Round(rect.Top),
                                (int)Math.Round(rect.Width),
                                (int)Math.Round(rect.Height))
                            : new Rectangle((int)Math.Round(display.Position.Left), (int)Math.Round(display.Position.Top), 0, 0);

                    displays.Add(new DisplayInfo(index++, display.DeviceName, display.FriendlyName, bounds));
                }
                catch
                {
                    // one bad display must not kill the list
                }
            }
        }
        catch
        {
            // no desktop session / capture unsupported
        }

        return displays;
    }

    /// <summary>Screen-space bounds of each monitor, keyed by device name (e.g. <c>\\.\DISPLAY1</c>).</summary>
    private static Dictionary<string, Rectangle> MonitorBoundsByDevice()
    {
        var bounds = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
            {
                try
                {
                    var info = new Native.MonitorInfoEx { Size = Marshal.SizeOf<Native.MonitorInfoEx>() };
                    if (Native.GetMonitorInfo(monitor, ref info))
                    {
                        bounds[info.Device] = info.Monitor.ToRectangle();
                    }
                }
                catch
                {
                    // keep enumerating the other monitors
                }

                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            // no desktop session
        }

        return bounds;
    }

    /// <summary>
    /// Finds the recordable window that belongs to a process, matching by process id
    /// first, then process name, then window title. Returns null when nothing matches.
    /// </summary>
    public CaptureSourceInfo? FindSourceForProcess(int processId, string processName)
    {
        try
        {
            var wanted = NormalizeProcessName(processName);
            CaptureSourceInfo? byTitle = null;

            foreach (var window in Recorder.GetWindows())
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(window.Title))
                    {
                        continue;
                    }

                    var name = window.Pid is { } pid ? ProcessNameOf(pid) : null;
                    var matchesProcess = (processId > 0 && window.Pid == processId) ||
                                         (!string.IsNullOrEmpty(wanted) &&
                                          string.Equals(NormalizeProcessName(name), wanted, StringComparison.OrdinalIgnoreCase));
                    var source = new CaptureSourceInfo($"window:{window.Handle}", window.Title, CaptureSourceKind.Window, null, name);

                    if (matchesProcess)
                    {
                        return source;
                    }

                    if (byTitle is null && !string.IsNullOrEmpty(wanted) &&
                        window.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        byTitle = source;
                    }
                }
                catch
                {
                    // one dead window must not kill the search
                }
            }

            return byTitle;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Resolves the best source against the live source lists.</summary>
    public CaptureResolution ResolveBestSource(ForegroundWindowInfo foreground, CaptureMode mode, string? preferredSourceId = null) =>
        ResolveBestSource(foreground, mode, ListSources(), GetDisplays(), preferredSourceId);

    /// <summary>
    /// Pure resolution over given source lists:
    /// a manual <paramref name="preferredSourceId"/> wins; <c>display</c> mode and exclusive
    /// fullscreen use the monitor; otherwise the process window is preferred over the monitor.
    /// </summary>
    public static CaptureResolution ResolveBestSource(
        ForegroundWindowInfo foreground,
        CaptureMode mode,
        IReadOnlyList<CaptureSourceInfo> sources,
        IReadOnlyList<DisplayInfo> displays,
        string? preferredSourceId = null)
    {
        var preferredMiss = string.Empty;
        if (!string.IsNullOrWhiteSpace(preferredSourceId))
        {
            var preferred = sources.FirstOrDefault(
                s => string.Equals(s.Id, preferredSourceId, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null)
            {
                return new CaptureResolution(preferred, $"manual selection: {preferred.Name}", false);
            }

            preferredMiss = $" (preferred source '{preferredSourceId}' not found)";
        }

        if (mode == CaptureMode.Display)
        {
            return DisplayResolution(foreground, sources, displays, $"display mode{preferredMiss}", false);
        }

        if (mode == CaptureMode.Auto && foreground.WindowState == ForegroundWindowState.FullscreenExclusive)
        {
            return DisplayResolution(
                foreground,
                sources,
                displays,
                $"exclusive fullscreen: monitor of {foreground.ProcessName}{preferredMiss}",
                false);
        }

        var window = FindWindowSource(sources, foreground);
        if (window is not null)
        {
            // A missed manual pick is reported even when the automatic path succeeds.
            return new CaptureResolution(window, $"window of {foreground.ProcessName}{preferredMiss}", preferredMiss.Length > 0);
        }

        var reason = mode == CaptureMode.Window
            ? "window mode but the window was not found; using the display"
            : "window not found; using the display";
        return DisplayResolution(foreground, sources, displays, reason + preferredMiss, true);
    }

    private static CaptureSourceInfo? FindWindowSource(IReadOnlyList<CaptureSourceInfo> sources, ForegroundWindowInfo foreground)
    {
        var windows = sources.Where(s => s.Kind == CaptureSourceKind.Window).ToList();
        var wanted = NormalizeProcessName(foreground.ProcessName);

        var byProcess = windows.FirstOrDefault(s =>
            !string.IsNullOrEmpty(wanted) &&
            string.Equals(NormalizeProcessName(s.ProcessName), wanted, StringComparison.OrdinalIgnoreCase));
        return byProcess ?? windows.FirstOrDefault(
            s => string.Equals(s.Name, foreground.WindowTitle, StringComparison.OrdinalIgnoreCase));
    }

    private static CaptureResolution DisplayResolution(
        ForegroundWindowInfo foreground,
        IReadOnlyList<CaptureSourceInfo> sources,
        IReadOnlyList<DisplayInfo> displays,
        string reason,
        bool fellBack)
    {
        var screens = sources.Where(s => s.Kind == CaptureSourceKind.Screen).ToList();
        if (screens.Count == 0)
        {
            return new CaptureResolution(null, reason + "; no display available", true);
        }

        var monitor = foreground.MonitorBounds;
        var display = displays.FirstOrDefault(d => d.Bounds.Width > 0 && d.Bounds == monitor)
                      ?? displays.FirstOrDefault(d => d.Bounds.Width > 0 && d.Bounds.IntersectsWith(monitor));

        var screen = display is null
            ? null
            : screens.FirstOrDefault(s => string.Equals(s.Id, display.DeviceName, StringComparison.OrdinalIgnoreCase));

        return new CaptureResolution(screen ?? screens[0], reason, fellBack);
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

    private static string NormalizeProcessName(string? name)
    {
        var value = name?.Trim() ?? string.Empty;
        return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
    }

    private static class Native
    {
        public delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
        }

        // MONITORINFOEX: MONITORINFO followed by the monitor device name.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MonitorInfoEx
        {
            public int Size;
            public Rect Monitor;
            public Rect Work;
            public int Flags;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Device;
        }

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);
    }
}
