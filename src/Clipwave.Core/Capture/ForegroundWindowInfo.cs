using System.Drawing;

namespace Clipwave.Core.Capture;

/// <summary>How a window is presented on its monitor.</summary>
/// <remarks>Named <c>ForegroundWindowState</c> to avoid colliding with WPF's <c>System.Windows.WindowState</c>.</remarks>
public enum ForegroundWindowState
{
    FullscreenExclusive,
    BorderlessFullscreen,
    Windowed
}

/// <summary>
/// Snapshot of the window in the foreground: its process and the monitor it occupies.
/// Rectangles are in the same DPI coordinate space as the monitor metrics.
/// </summary>
public sealed record ForegroundWindowInfo(
    int ProcessId,
    string ProcessName,
    string WindowTitle,
    string? ExecutablePath,
    Rectangle WindowBounds,
    Rectangle ClientBounds,
    Rectangle MonitorBounds,
    ForegroundWindowState WindowState,
    bool IsForeground = true);
