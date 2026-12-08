namespace Clipwave.Core.Editing.Playback;

/// <summary>
/// What WPF's <c>MediaElement</c> (Media Foundation) can play on Windows. MP4/MOV with
/// H.264 video and AAC/MP3 audio play directly; WebM/VP9/Opus, MKV and friends must be
/// converted to MP4 first. Pure, so the decision is unit-testable without a screen.
/// </summary>
public static class MediaPlaybackSupport
{
    private static readonly HashSet<string> PlayableContainers = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".mp3", ".m4a", ".wav", ".aac", ".wma"
    };

    private static readonly HashSet<string> NeedsConversionContainers = new(StringComparer.OrdinalIgnoreCase)
    {
        ".webm", ".mkv", ".avi", ".flv", ".wmv", ".ts", ".ogv", ".gif"
    };

    private static readonly HashSet<string> SupportedVideoCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "h264", "avc1", "mpeg4", "mjpeg"
    };

    private static readonly HashSet<string> SupportedAudioCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "aac", "mp3", "mp2", "ac3", "pcm_s16le", "pcm_s24le", "pcm_u8", "wmav2"
    };

    /// <summary>
    /// True when the file must be transcoded/remuxed before MediaElement can open it.
    /// Codecs are optional: when only the extension is known, the container decides.
    /// </summary>
    public static bool NeedsConversion(string? extensionOrPath, string? videoCodec = null, string? audioCodec = null)
    {
        var extension = Normalize(extensionOrPath);
        if (extension.Length == 0)
        {
            return true;
        }

        if (NeedsConversionContainers.Contains(extension))
        {
            return true;
        }

        if (!PlayableContainers.Contains(extension))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(videoCodec) && !SupportedVideoCodecs.Contains(videoCodec.Trim()))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(audioCodec) && !SupportedAudioCodecs.Contains(audioCodec.Trim());
    }

    /// <summary>Lower-case extension with the dot; accepts a path or an extension.</summary>
    public static string Normalize(string? pathOrExtension)
    {
        if (string.IsNullOrWhiteSpace(pathOrExtension))
        {
            return "";
        }

        var value = pathOrExtension.Trim();
        if (!value.StartsWith('.'))
        {
            value = Path.GetExtension(value) ?? "";
        }

        return value.ToLowerInvariant();
    }
}
