namespace Clipwave.Core.Models;

public enum ClipTrigger
{
    Manual,
    AutoAudio,
    AutoScene,
    AutoEvent
}

public enum ClipSort
{
    Newest,
    Oldest,
    Largest,
    Longest
}

public enum CaptureCodec
{
    Auto,
    H264,
    Vp9
}

public enum CaptureSourceKind
{
    Window,
    Screen
}

public enum CaptureMode
{
    Auto,
    Window,
    Display
}

public static class CaptureModes
{
    public static bool IsValid(string? value) =>
        value is not null && value.Trim().ToLowerInvariant() is "auto" or "window" or "display";

    public static CaptureMode Parse(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "window" => CaptureMode.Window,
            "display" => CaptureMode.Display,
            _ => CaptureMode.Auto
        };
}

public enum HotkeyAction
{
    SaveClip,
    ToggleBuffer,
    ToggleAutoClip
}
