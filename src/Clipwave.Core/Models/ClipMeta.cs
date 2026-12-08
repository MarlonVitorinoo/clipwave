using System.Globalization;
using System.Text.Json.Serialization;

namespace Clipwave.Core.Models;

public sealed class ClipMeta
{
    /// <summary>Folder name used when the game is unknown.</summary>
    public const string UnnamedGame = "Sem jogo";

    /// <summary>URL-safe identifier; also the stem of the generated thumbnail.</summary>
    public string Id { get; set; } = "";

    /// <summary>Path relative to the clips directory, e.g. <c>Valorant\clipwave_....mp4</c>.</summary>
    public string FileName { get; set; } = "";

    public string Title { get; set; } = "";
    public string? Game { get; set; }
    public ClipTrigger Trigger { get; set; } = ClipTrigger.Manual;

    /// <summary>Game event subtype, e.g. "kill", "ace", "goal".</summary>
    public string? EventType { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public double? DurationSec { get; set; }
    public long SizeBytes { get; set; }
    public bool Favorite { get; set; }
    public List<string> Tags { get; set; } = new();

    /// <summary>File name inside the thumbnails directory.</summary>
    public string? ThumbnailFile { get; set; }

    public string? SourceName { get; set; }
    public int? AudioTracks { get; set; }

    /// <summary>
    /// Per-track audio files when the capture wrote the game and the microphone separately.
    /// Null for the classic single mixed track; paths are relative to the clips directory.
    /// </summary>
    public ClipAudioTracks? AudioTracksInfo { get; set; }

    // Capture metadata, filled from an ffmpeg probe after the file is saved.
    // Nullable so indexes written by older versions stay valid.
    public double? Fps { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public int? BitrateKbps { get; set; }

    /// <summary><c>1920×1080</c> when both dimensions are known.</summary>
    [JsonIgnore]
    public string? ResolutionLabel => Width is > 0 && Height is > 0 ? $"{Width}×{Height}" : null;

    /// <summary>Short badge, e.g. <c>1080p · 60 fps · 20 Mbps · H.264</c>; null without metadata.</summary>
    [JsonIgnore]
    public string? QualityLabel
    {
        get
        {
            var parts = new List<string>(4);
            if (Height is > 0)
            {
                parts.Add($"{Height}p");
            }

            if (Fps is > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Fps.Value:0.##} fps"));
            }

            if (BitrateKbps is > 0)
            {
                parts.Add(BitrateKbps.Value >= 1000
                    ? string.Create(CultureInfo.InvariantCulture, $"{BitrateKbps.Value / 1000.0:0.#} Mbps")
                    : $"{BitrateKbps.Value} kbps");
            }

            if (!string.IsNullOrWhiteSpace(VideoCodec))
            {
                parts.Add(CodecLabel(VideoCodec!));
            }

            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }

    private static string CodecLabel(string codec) => codec.Trim().ToLowerInvariant() switch
    {
        "h264" => "H.264",
        "hevc" or "h265" => "H.265",
        "av1" => "AV1",
        "vp8" => "VP8",
        "vp9" => "VP9",
        "mpeg4" => "MPEG-4",
        var other => other.ToUpperInvariant()
    };
}

/// <summary>
/// Audio sidecar files of one recording. ScreenRecorderLib 7.0.1 writes a single mixed
/// audio stream (<c>Recorder.Record</c> has no second output), so these stay null today;
/// the shape is here so capture and editor can adopt separate tracks without a format break.
/// </summary>
public sealed class ClipAudioTracks
{
    /// <summary>Relative to the clips directory, like <see cref="ClipMeta.FileName"/>.</summary>
    public string? GameAudioFile { get; set; }

    public string? MicAudioFile { get; set; }
}

public sealed class ClipFilter
{
    /// <summary>Matches title, game, tags, file name and source name.</summary>
    public string? Search { get; init; }

    public string? Game { get; init; }
    public bool? Favorite { get; init; }

    /// <summary>True keeps only auto-triggered clips, false only manual ones.</summary>
    public bool? Automatic { get; init; }

    public ClipTrigger? Trigger { get; init; }
    public string? Tag { get; init; }
    public ClipSort Sort { get; init; } = ClipSort.Newest;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed record ClipListPage(IReadOnlyList<ClipMeta> Items, int Total, int Page, int PageSize);

public sealed record ClipStats(int Total, int Favorites, long TotalBytes);

/// <summary>Fields a capture pipeline or an auto-clip rule may set when saving a clip.</summary>
public sealed class ClipDraft
{
    public string? Title { get; init; }
    public string? Game { get; init; }
    public ClipTrigger? Trigger { get; init; }
    public string? EventType { get; init; }
    public double? DurationSec { get; init; }
    public string? SourceName { get; init; }
    public int? AudioTracks { get; init; }
    public ClipAudioTracks? AudioTracksInfo { get; init; }
    public double? Fps { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public int? BitrateKbps { get; init; }

    /// <summary>Container extension without the dot; defaults to mp4.</summary>
    public string? Ext { get; init; }
}

/// <summary>Fields editable after a clip exists. Null means "leave unchanged".</summary>
public sealed class ClipUpdate
{
    public string? Title { get; init; }
    public string? Game { get; init; }
    public bool? Favorite { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public ClipTrigger? Trigger { get; init; }
    public string? EventType { get; init; }
    public double? DurationSec { get; init; }
    public string? ThumbnailFile { get; init; }
    public double? Fps { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public int? BitrateKbps { get; init; }
}
