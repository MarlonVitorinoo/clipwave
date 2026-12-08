using Clipwave.Core.Capture;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.Core.Editing;

public enum ClipEditKind
{
    Trim,
    Speed,
    Volume,
    Mute,
    Export
}

/// <summary>One edit to apply to a clip. Fields not used by <see cref="Kind"/> are ignored.</summary>
public sealed record ClipEditRequest
{
    public required ClipEditKind Kind { get; init; }
    public TimeSpan Start { get; init; }
    public TimeSpan Duration { get; init; }
    public double Speed { get; init; } = 1;
    public double VolumeDb { get; init; }
}

/// <summary>
/// Runs an edit into a scratch file on the same volume as the library, validates the
/// result with a probe and only then publishes it as a NEW clip. The original clip is
/// never opened for writing, so any failure leaves it untouched.
/// </summary>
public sealed class ClipEditService
{
    private readonly IClipStore _clips;
    private readonly IFfmpegTool _ffmpeg;
    private readonly string _tempDirectory;

    public ClipEditService(IClipStore clips, IFfmpegTool ffmpeg, string? tempDirectory = null)
    {
        _clips = clips;
        _ffmpeg = ffmpeg;
        _tempDirectory = tempDirectory ??
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(clips.ClipsDirectory))!, ".edit-tmp");
    }

    public string TempDirectory => _tempDirectory;

    public async Task<ClipMeta> ApplyAsync(string clipId, ClipEditRequest request, CancellationToken cancellationToken = default)
    {
        var source = _clips.Get(clipId) ?? throw new InvalidOperationException($"clip not found: {clipId}");
        var input = _clips.GetFilePath(clipId) ?? throw new InvalidOperationException($"clip path is unsafe: {clipId}");
        if (!File.Exists(input))
        {
            throw new FileNotFoundException("clip media file not found", input);
        }

        Directory.CreateDirectory(_tempDirectory);
        var temp = Path.Combine(_tempDirectory, $"{Guid.NewGuid():N}.mp4");
        try
        {
            switch (request.Kind)
            {
                case ClipEditKind.Trim:
                    if (request.Start < TimeSpan.Zero || request.Duration <= TimeSpan.Zero)
                    {
                        throw new ArgumentOutOfRangeException(nameof(request), "trim needs a non-negative start and a positive duration");
                    }

                    await _ffmpeg.TrimPreciseAsync(input, temp, request.Start, request.Duration, cancellationToken).ConfigureAwait(false);
                    break;
                case ClipEditKind.Speed:
                    await _ffmpeg.ChangeSpeedAsync(input, temp, request.Speed, cancellationToken).ConfigureAwait(false);
                    break;
                case ClipEditKind.Volume:
                    await _ffmpeg.SetVolumeAsync(input, temp, request.VolumeDb, cancellationToken).ConfigureAwait(false);
                    break;
                case ClipEditKind.Mute:
                    await _ffmpeg.MuteAudioAsync(input, temp, cancellationToken).ConfigureAwait(false);
                    break;
                case ClipEditKind.Export:
                    await _ffmpeg.ExportMp4Async(input, temp, cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(request), request.Kind, "unknown edit kind");
            }

            var info = await _ffmpeg.ProbeAsync(temp, cancellationToken).ConfigureAwait(false);
            if (info.Duration <= TimeSpan.Zero)
            {
                throw new FfmpegException("edited clip has no playable duration");
            }

            ClipMeta created;
            await using (var stream = File.OpenRead(temp))
            {
                created = await _clips.AddAsync(new ClipDraft
                {
                    Title = $"{source.Title} (editado)",
                    Game = source.Game,
                    Trigger = source.Trigger,
                    EventType = source.EventType,
                    DurationSec = info.Duration.TotalSeconds,
                    SourceName = source.SourceName,
                    AudioTracks = source.AudioTracks,
                    Fps = info.Fps,
                    Width = info.Width > 0 ? info.Width : null,
                    Height = info.Height > 0 ? info.Height : null,
                    VideoCodec = info.VideoCodec,
                    AudioCodec = info.AudioCodec,
                    BitrateKbps = info.BitrateKbps
                }, stream, cancellationToken).ConfigureAwait(false);
            }

            return created;
        }
        finally
        {
            TryDelete(temp);
            try
            {
                if (Directory.Exists(_tempDirectory) && !Directory.EnumerateFileSystemEntries(_tempDirectory).Any())
                {
                    Directory.Delete(_tempDirectory);
                }
            }
            catch
            {
                // best effort scratch cleanup
            }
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
            // best effort scratch cleanup
        }
    }
}
