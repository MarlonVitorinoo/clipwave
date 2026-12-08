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

public enum HotkeyAction
{
    SaveClip,
    ToggleBuffer,
    ToggleAutoClip
}
