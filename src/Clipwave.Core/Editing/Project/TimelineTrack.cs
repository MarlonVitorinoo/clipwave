namespace Clipwave.Core.Editing.Project;

/// <summary>What a track carries. Video and Overlay draw, Audio sounds, Text/Captions are burned in.</summary>
public enum TrackKind
{
    Video,
    Audio,
    Text,
    Captions,
    Overlay
}

/// <summary>What an audio track carries; the microphone role is what music ducking listens to.</summary>
public enum AudioTrackRole
{
    None,
    Game,
    Microphone,
    Music,
    Other
}

/// <summary>
/// One timeline lane. <see cref="Muted"/> means "off": audio is silenced, video/overlay/text
/// of the track is not drawn. <see cref="Volume"/> is a percentage (100 = unchanged).
/// </summary>
public sealed class TimelineTrack
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public TrackKind Kind { get; set; } = TrackKind.Video;
    public string Name { get; set; } = "";
    public bool Muted { get; set; }
    public double Volume { get; set; } = 100;
    public bool Locked { get; set; }

    /// <summary>Only meaningful for <see cref="TrackKind.Audio"/>.</summary>
    public AudioTrackRole AudioRole { get; set; }

    /// <summary>Music track: compress under the microphone mix while someone is talking.</summary>
    public bool DuckToVoice { get; set; }

    /// <summary>Items are kept sorted by <see cref="TimelineItem.TimelineStart"/>.</summary>
    public List<TimelineItem> Items { get; set; } = new();
}
