using Clipwave.Core.Capture;

namespace Clipwave.Core.Editing.Playback;

/// <summary>A file the MediaElement can open, and whether it had to be converted first.</summary>
public sealed record PlaybackSource(string Path, bool Converted);

/// <summary>
/// Makes any clip playable by WPF's MediaElement: formats Media Foundation cannot open
/// (WebM/VP9/Opus, MKV, ...) are transcoded to MP4 H.264/AAC with ffmpeg into a
/// <see cref="PlaybackCache"/> keyed by path + size + mtime. Old entries are cleaned on start.
/// </summary>
public sealed class MediaPlaybackService
{
    private static readonly TimeSpan MaxCacheAge = TimeSpan.FromDays(14);

    private readonly IFfmpegTool _ffmpeg;
    private readonly PlaybackCache _cache;

    public MediaPlaybackService(IFfmpegTool ffmpeg, string cacheDirectory)
    {
        _ffmpeg = ffmpeg ?? throw new ArgumentNullException(nameof(ffmpeg));
        _cache = new PlaybackCache(cacheDirectory);
        try
        {
            _cache.Cleanup(MaxCacheAge);
        }
        catch
        {
            // The cache is an optimization; a locked file must not stop the app from starting.
        }
    }

    public PlaybackCache Cache => _cache;

    /// <summary>
    /// Returns a path MediaElement can play: the original when supported, otherwise a cached
    /// MP4 conversion. Throws <see cref="FileNotFoundException"/> when the source is gone and
    /// <see cref="FfmpegException"/> when the conversion fails.
    /// </summary>
    public async Task<PlaybackSource> PrepareAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("a mídia não existe mais no disco", path);
        }

        string? videoCodec = null;
        string? audioCodec = null;
        if (_ffmpeg.IsAvailable)
        {
            try
            {
                var info = await _ffmpeg.ProbeAsync(path, cancellationToken).ConfigureAwait(false);
                videoCodec = info.VideoCodec;
                audioCodec = info.AudioCodec;
            }
            catch (FfmpegException)
            {
                // Unreadable header: fall back to the extension decision and let the
                // conversion (or MediaElement) report the real error.
            }
        }

        if (!MediaPlaybackSupport.NeedsConversion(path, videoCodec, audioCodec))
        {
            return new PlaybackSource(path, Converted: false);
        }

        var key = PlaybackCache.KeyFor(new FileInfo(path));
        if (_cache.Find(key) is { } cached)
        {
            return new PlaybackSource(cached, Converted: true);
        }

        if (!_ffmpeg.IsAvailable)
        {
            throw new InvalidOperationException("ffmpeg indisponível para preparar este vídeo para reprodução.");
        }

        var temp = _cache.TempPathFor(key);
        try
        {
            await _ffmpeg.ExportMp4Async(path, temp, cancellationToken).ConfigureAwait(false);
            return new PlaybackSource(_cache.Store(key, temp), Converted: true);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // best effort
        }
    }
}
