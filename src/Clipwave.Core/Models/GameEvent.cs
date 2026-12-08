namespace Clipwave.Core.Models;

public sealed record GameEvent
{
    public string? Game { get; init; }

    /// <summary>Event kind, e.g. "kill", "ace", "goal", "victory".</summary>
    public required string Type { get; init; }

    public string? Detail { get; init; }

    /// <summary>Stamped by the app when the event arrives.</summary>
    public DateTimeOffset Ts { get; init; } = DateTimeOffset.Now;
}

public sealed record CaptureSourceInfo(
    string Id,
    string Name,
    CaptureSourceKind Kind,
    string? ThumbnailDataUrl = null,
    string? ProcessName = null);

public sealed record HotkeyConflict(HotkeyAction Action, string Accelerator);

public sealed record BufferState(bool Active, int BufferSeconds);
