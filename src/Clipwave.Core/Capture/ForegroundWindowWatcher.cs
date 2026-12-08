using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Clipwave.Core.Capture;

public interface IForegroundWindowWatcher : IDisposable
{
    ForegroundWindowInfo? Current { get; }

    /// <summary>Raised on change; null means nothing capturable is in front (desktop, own window, protected app).</summary>
    event Action<ForegroundWindowInfo?>? ForegroundChanged;
}

/// <summary>
/// Polls the foreground window (~1 s) and reports changes, including when nothing
/// capturable is in front. Never throws to the caller: protected processes, dead windows
/// and a missing desktop simply produce no event. The current snapshot is replayed to new subscribers.
/// </summary>
public sealed class ForegroundWindowWatcher : IForegroundWindowWatcher
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1);

    private readonly Timer _timer;
    private readonly object _gate = new();
    private Action<ForegroundWindowInfo?>? _changed;
    private ForegroundWindowInfo? _current;
    private bool _disposed;

    public ForegroundWindowWatcher(TimeSpan? interval = null)
    {
        var period = interval ?? DefaultInterval;
        _timer = new Timer(_ => Poll(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Poll(); // immediate initial snapshot, before any timer tick
        _timer.Change(period, period);
    }

    public ForegroundWindowInfo? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public event Action<ForegroundWindowInfo?>? ForegroundChanged
    {
        add
        {
            if (value is null)
            {
                return;
            }

            ForegroundWindowInfo? current;
            lock (_gate)
            {
                _changed += value;
                current = _current;
            }

            // Immediate initial event for late subscribers.
            if (current is not null)
            {
                InvokeSafely(value, current);
            }
        }
        remove
        {
            lock (_gate)
            {
                _changed -= value;
            }
        }
    }

    /// <summary>
    /// Pure filter for what counts as a capture candidate. Tooltips/tool windows,
    /// untitled windows and protected processes (whose name cannot be read) are out,
    /// as are the shell (explorer) and Clipwave itself.
    /// </summary>
    public static bool IsCaptureCandidate(string? processName, string? windowTitle, bool isToolWindow)
    {
        if (isToolWindow || string.IsNullOrWhiteSpace(windowTitle) || string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        var name = processName.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return !name.Equals("explorer", StringComparison.OrdinalIgnoreCase) &&
               !name.Equals("clipwave", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _changed = null;
            _current = null;
        }

        _timer.Dispose();
    }

    private void Poll()
    {
        try
        {
            var info = ReadForeground();

            Action<ForegroundWindowInfo?>? handlers;
            lock (_gate)
            {
                if (_disposed || _current == info)
                {
                    return;
                }

                _current = info;
                handlers = _changed;
            }

            InvokeSafely(handlers, info);
        }
        catch
        {
            // Runs on a timer thread: an exception here would take the whole app down.
        }
    }

    private static void InvokeSafely(Action<ForegroundWindowInfo?>? handlers, ForegroundWindowInfo? info)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Action<ForegroundWindowInfo?> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(info);
            }
            catch
            {
                // A bad subscriber must not stop the watcher or the other subscribers.
            }
        }
    }

    private static ForegroundWindowInfo? ReadForeground()
    {
        try
        {
            var hwnd = Native.GetForegroundWindow();
            if (hwnd == IntPtr.Zero || !Native.IsWindowVisible(hwnd))
            {
                return null;
            }

            Native.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0)
            {
                return null;
            }

            var title = WindowText(hwnd);
            var className = ClassName(hwnd);
            var exStyle = Native.GetWindowLongPtr(hwnd, Native.GwlExStyle).ToInt64();
            var isToolWindow = (exStyle & Native.WsExToolWindow) != 0 ||
                               string.Equals(className, "tooltips_class32", StringComparison.OrdinalIgnoreCase);

            var (processName, executablePath) = ProcessInfo(pid);
            if (!IsCaptureCandidate(processName, title, isToolWindow))
            {
                return null;
            }

            Native.GetWindowRect(hwnd, out var windowRect);
            Native.GetClientRect(hwnd, out var clientRect);
            var clientOrigin = new Native.Point();
            Native.ClientToScreen(hwnd, ref clientOrigin);
            var clientBounds = Rectangle.FromLTRB(
                clientOrigin.X,
                clientOrigin.Y,
                clientOrigin.X + (clientRect.Right - clientRect.Left),
                clientOrigin.Y + (clientRect.Bottom - clientRect.Top));

            var monitorBounds = MonitorBounds(hwnd);
            var windowBounds = windowRect.ToRectangle();
            if (monitorBounds.IsEmpty)
            {
                monitorBounds = windowBounds;
            }

            var style = Native.GetWindowLongPtr(hwnd, Native.GwlStyle).ToInt64();
            var state = WindowStateClassifier.Classify(windowBounds, clientBounds, monitorBounds, style);

            return new ForegroundWindowInfo(
                pid,
                processName!,
                title,
                executablePath,
                windowBounds,
                clientBounds,
                monitorBounds,
                state);
        }
        catch
        {
            return null;
        }
    }

    private static Rectangle MonitorBounds(IntPtr hwnd)
    {
        try
        {
            var monitor = Native.MonitorFromWindow(hwnd, Native.MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero)
            {
                return Rectangle.Empty;
            }

            var info = new Native.MonitorInfo { Size = Marshal.SizeOf<Native.MonitorInfo>() };
            return Native.GetMonitorInfo(monitor, ref info) ? info.Monitor.ToRectangle() : Rectangle.Empty;
        }
        catch
        {
            return Rectangle.Empty;
        }
    }

    private static (string? Name, string? Path) ProcessInfo(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            string? path = null;
            try
            {
                path = process.MainModule?.FileName;
            }
            catch
            {
                // Access denied on a protected process: the name may still be readable.
            }

            return (process.ProcessName, path);
        }
        catch
        {
            return (null, null);
        }
    }

    private static string WindowText(IntPtr hwnd)
    {
        var length = Native.GetWindowTextLength(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(length + 1);
        return Native.GetWindowText(hwnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : string.Empty;
    }

    private static string ClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        return Native.GetClassName(hwnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : string.Empty;
    }

    private static class Native
    {
        public const int GwlStyle = -16;
        public const int GwlExStyle = -20;
        public const long WsExToolWindow = 0x00000080;
        public const uint MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Point
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MonitorInfo
        {
            public int Size;
            public Rect Monitor;
            public Rect Work;
            public int Flags;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder name, int maxCount);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

        // The project is x64-only (native capture interop), so the W variant is always present.
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
