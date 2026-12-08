using System.Drawing;

namespace Clipwave.Core.Capture;

/// <summary>
/// Pure heuristic that classifies a window from its rectangles and Win32 style flags.
/// Rectangles must come from the same DPI awareness context as the monitor metrics
/// (the caller passes the monitor the window is actually on), so scaling cancels out.
/// </summary>
public static class WindowStateClassifier
{
    // WS_BORDER | WS_DLGFRAME - a normal window frame.
    private const long WsCaption = 0x00C00000;

    // Tolerance absorbs DPI rounding between window and monitor rectangles.
    private const int Tolerance = 2;

    public static ForegroundWindowState Classify(Rectangle windowBounds, Rectangle clientBounds, Rectangle monitorBounds, long style)
    {
        if (monitorBounds.Width <= 0 || monitorBounds.Height <= 0 || !Covers(windowBounds, monitorBounds))
        {
            return ForegroundWindowState.Windowed;
        }

        if ((style & WsCaption) != 0)
        {
            // Covers the monitor but kept normal window chrome: borderless window.
            return ForegroundWindowState.BorderlessFullscreen;
        }

        // Captionless and the client area itself spans the monitor: exclusive fullscreen.
        return Covers(clientBounds, monitorBounds) ? ForegroundWindowState.FullscreenExclusive : ForegroundWindowState.BorderlessFullscreen;
    }

    /// <summary>True when <paramref name="inner"/> spans <paramref name="outer"/> (within DPI tolerance).</summary>
    public static bool Covers(Rectangle inner, Rectangle outer) =>
        inner.Left <= outer.Left + Tolerance &&
        inner.Top <= outer.Top + Tolerance &&
        inner.Right >= outer.Right - Tolerance &&
        inner.Bottom >= outer.Bottom - Tolerance;
}
