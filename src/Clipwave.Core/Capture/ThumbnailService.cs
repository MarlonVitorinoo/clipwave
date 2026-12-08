using Clipwave.Core.Logging;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.Core.Capture;

/// <summary>
/// Generates real clip thumbnails through ffmpeg and records them in the clip index.
/// Calls are serialized (ffmpeg runs one at a time anyway) and every failure is
/// logged and swallowed: a missing thumbnail must never cost the clip.
/// </summary>
public sealed class ThumbnailService
{
    private readonly IFfmpegTool _ffmpeg;
    private readonly IClipStore _clips;
    private readonly AppLogger _logger;
    private readonly string _thumbnailsDir;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ThumbnailService(IFfmpegTool ffmpeg, IClipStore clips, string thumbnailsDir, AppLogger logger)
    {
        _ffmpeg = ffmpeg;
        _clips = clips;
        _logger = logger;
        _thumbnailsDir = thumbnailsDir;
    }

    /// <summary>Returns the thumbnail file name, or null when it could not be produced.</summary>
    public async Task<string?> GenerateAsync(ClipMeta clip, bool force = false, CancellationToken cancellationToken = default)
    {
        if (!_ffmpeg.IsAvailable)
        {
            return null;
        }

        if (!force && HasThumbnail(clip))
        {
            return clip.ThumbnailFile;
        }

        var source = _clips.GetFilePath(clip.Id);
        if (source is null || !File.Exists(source))
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another caller may have finished while this one waited in the queue.
            var current = _clips.Get(clip.Id);
            if (current is null)
            {
                return null;
            }

            if (!force && HasThumbnail(current))
            {
                return current.ThumbnailFile;
            }

            var info = await _ffmpeg.ProbeAsync(source, cancellationToken).ConfigureAwait(false);
            var fileName = $"{current.Id}.jpg";
            var output = Path.Combine(_thumbnailsDir, fileName);
            Directory.CreateDirectory(_thumbnailsDir);

            // Write beside the final file and swap only on success: a failed regeneration
            // must not destroy the cover the clip already has. The .jpg suffix keeps
            // ffmpeg's muxer guess working.
            var pending = output + ".tmp.jpg";
            try
            {
                await _ffmpeg.ThumbnailAsync(source, pending, PickTime(info.Duration), cancellationToken).ConfigureAwait(false);
                File.Move(pending, output, overwrite: true);
            }
            catch
            {
                TryDelete(pending);
                throw;
            }

            try
            {
                _clips.Update(current.Id, new ClipUpdate
                {
                    ThumbnailFile = fileName,
                    DurationSec = current.DurationSec ?? info.Duration.TotalSeconds
                });
            }
            catch (InvalidOperationException)
            {
                // The clip was deleted while ffmpeg ran: do not leave an orphan thumbnail.
                TryDelete(output);
                return null;
            }

            return fileName;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            _logger.Warn($"thumbnail failed for clip {clip.Id}: {error.Message}");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>1s into the clip, or 20% of shorter clips, always inside the media.</summary>
    public static TimeSpan PickTime(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return TimeSpan.FromSeconds(1);
        }

        var seconds = Math.Min(1.0, duration.TotalSeconds * 0.2);
        seconds = Math.Clamp(seconds, 0.05, Math.Max(0.05, duration.TotalSeconds - 0.05));
        return TimeSpan.FromSeconds(seconds);
    }

    private bool HasThumbnail(ClipMeta clip) =>
        !string.IsNullOrEmpty(clip.ThumbnailFile) && File.Exists(Path.Combine(_thumbnailsDir, clip.ThumbnailFile));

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
