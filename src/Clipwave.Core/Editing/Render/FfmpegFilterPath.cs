namespace Clipwave.Core.Editing.Render;

/// <summary>
/// Escapes a Windows path for use as a filter option value (subtitles=, movie=...).
/// ffmpeg has two escaping layers: single quotes protect the path from the filtergraph
/// parser, then \: protects the drive colon from the option parser. An apostrophe in the
/// path closes the quote, so it is re-emitted as the classic '\'' sequence.
/// </summary>
public static class FfmpegFilterPath
{
    public static string Quote(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalized = Path.GetFullPath(path).Replace('\\', '/');
        var escaped = normalized
            .Replace(":", "\\:")
            .Replace("'", "'\\''");
        return "'" + escaped + "'";
    }
}
