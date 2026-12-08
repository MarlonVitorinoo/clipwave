using System.ComponentModel;
using System.Runtime.InteropServices;
using Clipwave.Core.Models;

namespace Clipwave.Core.Capture;

public interface IHotkeyManager : IDisposable
{
    event Action<HotkeyAction>? Pressed;
    event Action<HotkeyConflict>? Conflict;

    IReadOnlyList<HotkeyConflict> Conflicts { get; }

    bool Register(HotkeyAction action, string accelerator);
    void Unregister(HotkeyAction action);
}

/// <summary>
/// Global hotkeys through Win32 RegisterHotKey, on a message-only window owned by
/// Core (no WPF window needed). The window lives on the thread that constructs the
/// manager, so that thread must pump messages (the WPF UI thread does).
/// </summary>
public sealed class HotkeyManager : IHotkeyManager
{
    private const string ClassName = "ClipwaveHotkeyWindow";
    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int ErrorHotkeyAlreadyRegistered = 1409;

    private static readonly object ClassGate = new();
    private static readonly Dictionary<IntPtr, HotkeyManager> Windows = new();
    private static WndProc? _wndProc; // rooted: the OS keeps the raw pointer
    private static ushort _classAtom;

    private readonly Dictionary<HotkeyAction, int> _registered = new();
    private readonly List<HotkeyConflict> _conflicts = new();
    private readonly IntPtr _hwnd;
    private bool _disposed;

    public HotkeyManager()
    {
        EnsureClass();
        _hwnd = CreateWindowExW(0, ClassName, "", 0, 0, 0, 0, 0, new IntPtr(-3) /* HWND_MESSAGE */,
            IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "could not create the hotkey message window");
        }

        Windows[_hwnd] = this;
    }

    public event Action<HotkeyAction>? Pressed;
    public event Action<HotkeyConflict>? Conflict;

    public IReadOnlyList<HotkeyConflict> Conflicts => _conflicts;

    public bool Register(HotkeyAction action, string accelerator)
    {
        if (!TryParse(accelerator, out var modifiers, out var virtualKey))
        {
            throw new ArgumentException($"invalid hotkey accelerator: {accelerator}", nameof(accelerator));
        }

        Unregister(action);
        var id = (int)action + 1;
        if (RegisterHotKey(_hwnd, id, modifiers | ModNoRepeat, virtualKey))
        {
            _registered[action] = id;
            return true;
        }

        var error = Marshal.GetLastWin32Error();
        if (error == ErrorHotkeyAlreadyRegistered)
        {
            var conflict = new HotkeyConflict(action, accelerator);
            _conflicts.Add(conflict);
            Conflict?.Invoke(conflict);
            return false;
        }

        throw new Win32Exception(error, $"could not register hotkey {accelerator}");
    }

    public void Unregister(HotkeyAction action)
    {
        if (_registered.Remove(action, out var id))
        {
            UnregisterHotKey(_hwnd, id);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var id in _registered.Values)
        {
            UnregisterHotKey(_hwnd, id);
        }

        _registered.Clear();
        Windows.Remove(_hwnd);
        DestroyWindow(_hwnd);
    }

    /// <summary>Parses "F8", "Ctrl+Shift+S", "Alt+F4". Modifiers: Ctrl, Shift, Alt, Win.</summary>
    public static bool TryParse(string accelerator, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(accelerator))
        {
            return false;
        }

        var parts = accelerator.Split('+', StringSplitOptions.TrimEntries);
        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control": modifiers |= 0x0002; break;
                case "shift": modifiers |= 0x0004; break;
                case "alt": modifiers |= 0x0001; break;
                case "win":
                case "windows":
                case "meta": modifiers |= 0x0008; break;
                default: return false;
            }
        }

        return TryParseKey(parts[^1], out virtualKey);
    }

    private static bool TryParseKey(string key, out uint virtualKey)
    {
        virtualKey = 0;
        var lower = key.ToLowerInvariant();
        if (NamedKeys.TryGetValue(lower, out virtualKey))
        {
            return true;
        }

        if (lower.Length >= 2 && lower[0] == 'f' && int.TryParse(lower[1..], out var fn) && fn is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            return true;
        }

        if (lower.Length == 1 && char.IsAsciiLetterOrDigit(lower[0]))
        {
            virtualKey = char.ToUpperInvariant(lower[0]);
            return true;
        }

        return false;
    }

    private static readonly Dictionary<string, uint> NamedKeys = new()
    {
        ["space"] = 0x20, ["tab"] = 0x09, ["enter"] = 0x0D, ["return"] = 0x0D,
        ["esc"] = 0x1B, ["escape"] = 0x1B, ["backspace"] = 0x08,
        ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D,
        ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22,
        ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
        ["printscreen"] = 0x2C, ["pause"] = 0x13
    };

    private static void EnsureClass()
    {
        lock (ClassGate)
        {
            if (_classAtom != 0)
            {
                return;
            }

            _wndProc = WindowProc;
            var windowClass = new WndClassEx
            {
                cbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                lpfnWndProc = _wndProc,
                hInstance = GetModuleHandleW(null),
                lpszClassName = ClassName
            };

            _classAtom = RegisterClassExW(ref windowClass);
            if (_classAtom == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "could not register the hotkey window class");
            }
        }
    }

    private static IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmHotkey && Windows.TryGetValue(hwnd, out var manager))
        {
            var action = (HotkeyAction)((int)wParam - 1);
            manager.Pressed?.Invoke(action);
            return IntPtr.Zero;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint cbSize;
        public uint style;
        public WndProc lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WndClassEx windowClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}
