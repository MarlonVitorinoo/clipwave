using Clipwave.Core.Models;
using Clipwave.Core.Updates;

namespace Clipwave.Core.Storage;

/// <summary>Rejects out-of-range values before they reach disk, mirroring the old zod schema.</summary>
public static class SettingsValidation
{
    public static void Validate(AppSettings settings)
    {
        var capture = settings.Capture;
        if (capture.Fps is not (30 or 60 or 120 or 144))
        {
            throw new ArgumentException("capture.fps must be 30, 60, 120 or 144");
        }

        if (capture.BitrateMbps is < 1 or > 200)
        {
            throw new ArgumentException("capture.bitrateMbps must be between 1 and 200");
        }

        if (capture.Resolution is not ("native" or "1080p" or "1440p" or "4k"))
        {
            throw new ArgumentException("capture.resolution must be native, 1080p, 1440p or 4k");
        }

        if (!CaptureModes.IsValid(capture.CaptureMode))
        {
            throw new ArgumentException("capture.captureMode must be auto, window or display");
        }

        var audio = settings.Audio;
        if (audio.MicVolume is < 0 or > 100 || audio.GameVolume is < 0 or > 100)
        {
            throw new ArgumentException("audio volumes must be between 0 and 100");
        }

        if (settings.Replay.BufferSeconds is < 15 or > 600)
        {
            throw new ArgumentException("replay.bufferSeconds must be between 15 and 600");
        }

        var autoClip = settings.AutoClip;
        if (autoClip.Sensitivity is < 1 or > 10)
        {
            throw new ArgumentException("autoClip.sensitivity must be between 1 and 10");
        }

        if (autoClip.CooldownSec is < 0 or > 3600)
        {
            throw new ArgumentException("autoClip.cooldownSec must be between 0 and 3600");
        }

        if (settings.Privacy.EventApiPort is < 1024 or > 65535)
        {
            throw new ArgumentException("privacy.eventApiPort must be between 1024 and 65535");
        }

        if (settings.Ui.Language is not ("pt-BR" or "en"))
        {
            throw new ArgumentException("ui.language must be pt-BR or en");
        }

        var updates = settings.Updates;
        if (updates.Channel is not "stable")
        {
            throw new ArgumentException("updates.channel must be stable");
        }

        if (!string.IsNullOrWhiteSpace(updates.FeedUrl) &&
            (!Uri.TryCreate(updates.FeedUrl.Trim(), UriKind.Absolute, out var feed) ||
             (feed.Scheme != Uri.UriSchemeHttp && feed.Scheme != Uri.UriSchemeHttps)))
        {
            throw new ArgumentException("updates.feedUrl must be an absolute http(s) URL or empty");
        }

        if (!string.IsNullOrWhiteSpace(updates.SkippedVersion) && !UpdateVersion.TryParse(updates.SkippedVersion, out _))
        {
            throw new ArgumentException("updates.skippedVersion must be a valid version or empty");
        }
    }
}
