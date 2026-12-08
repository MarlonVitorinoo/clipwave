using Clipwave.Core.Models;
using ScreenRecorderLib;

namespace Clipwave.Core.Capture;

/// <summary>
/// Translates Clipwave settings into a ScreenRecorderLib <see cref="RecorderOptions"/>.
/// Every option below is set explicitly, with the reason it exists.
/// </summary>
public static class CaptureOptionsFactory
{
    public static RecorderOptions Create(AppSettings settings, CaptureSourceInfo source)
    {
        var options = RecorderOptions.Default;
        options.SourceOptions.RecordingSources.Clear();
        options.SourceOptions.RecordingSources.Add(ResolveSource(source));
        ConfigureVideo(options, settings);
        ConfigureAudio(options, settings);
        return options;
    }

    private static RecordingSourceBase ResolveSource(CaptureSourceInfo source)
    {
        if (source.Kind == CaptureSourceKind.Window)
        {
            var handle = ParseWindowHandle(source.Id);
            var window = Recorder.GetWindows().FirstOrDefault(w => w.Handle == handle)
                         ?? throw new InvalidOperationException($"janela não encontrada (fechada?): {source.Name}");
            // Cursor on, Win11 capture border off.
            window.IsCursorCaptureEnabled = true;
            window.IsBorderRequired = false;
            return window;
        }

        var display = Recorder.GetDisplays()
                          .FirstOrDefault(d => string.Equals(d.DeviceName, source.Id, StringComparison.OrdinalIgnoreCase))
                      ?? throw new InvalidOperationException($"monitor não encontrado: {source.Id}");
        // Cursor on, capture border off.
        display.IsCursorCaptureEnabled = true;
        display.IsBorderRequired = false;
        return display;
    }

    public static IntPtr ParseWindowHandle(string id)
    {
        var text = id.StartsWith("window:", StringComparison.OrdinalIgnoreCase) ? id["window:".Length..] : id;
        return long.TryParse(text, out var value) ? new IntPtr(value) : throw new ArgumentException($"invalid window source id: {id}", nameof(id));
    }

    private static void ConfigureVideo(RecorderOptions options, AppSettings settings)
    {
        var video = options.VideoEncoderOptions;

        // H.264 is the only codec the app model offers; Vp9 is not supported by ScreenRecorderLib
        // (it can write H.264 or H.265), so Auto and Vp9 both land on H.264.
        video.Encoder = new H264VideoEncoder
        {
            // CBR keeps the rolling buffer's disk usage predictable.
            BitrateMode = H264BitrateControlMode.CBR,
            // High profile: better compression at the same bitrate for desktop GPUs.
            EncoderProfile = H264Profile.High
        };

        video.Framerate = Math.Clamp(settings.Capture.Fps, 1, 240);
        video.Bitrate = Math.Clamp(settings.Capture.BitrateMbps, 1, 200) * 1_000_000;

        // Hardware first; ScreenRecorderLib falls back to the Media Foundation software encoder.
        video.IsHardwareEncodingEnabled = true;
        // Fragmented MP4: a file that is still being written stays readable up to its last
        // complete fragment, which is exactly what tail extraction from the replay buffer needs.
        video.IsFragmentedMp4Enabled = true;
        video.IsMp4FastStartEnabled = true;
        // WGC only delivers frames when the screen changes; duplicating frames to force a
        // constant rate burns CPU/GPU for no visible gain.
        video.IsFixedFramerate = false;
        video.IsLowLatencyEnabled = false;
        // Throttling must stay enabled: disabling it can queue frames until memory runs out.
        video.IsThrottlingDisabled = false;

        options.OutputOptions.RecorderMode = RecorderMode.Video;

        // OutputFrameSize is left empty so the source's native size is used. The
        // capture.resolution setting is validated but only "native" is honored today;
        // HDR is not exposed by ScreenRecorderLib 7.0.1 at all (WGC tone-maps it).
    }

    private static void ConfigureAudio(RecorderOptions options, AppSettings settings)
    {
        var audio = options.AudioOptions;
        audio.AudioSources.Clear();

        // System/game output: WASAPI loopback of the default render device.
        if (settings.Audio.GameEnabled && settings.Audio.GameVolume > 0)
        {
            var loopback = Safe(() => LoopbackAudioSource.Default);
            if (loopback is not null)
            {
                loopback.Volume = settings.Audio.GameVolume / 100f;
                audio.AudioSources.Add(loopback);
            }
        }

        // Microphone, routed by device name when the stored id matches one.
        if (settings.Audio.MicEnabled && settings.Audio.MicVolume > 0)
        {
            var mic = ResolveMic(settings.Audio.MicDeviceId);
            if (mic is not null)
            {
                mic.Volume = settings.Audio.MicVolume / 100f;
                audio.AudioSources.Add(mic);
            }
        }

        audio.IsAudioEnabled = audio.AudioSources.Count > 0;
        // One mixed stereo track: ScreenRecorderLib 7.0.1 only exposes Record(Stream|string|IStream)
        // - a single output - so settings.Audio.SeparateTracks cannot be honored here. When a version
        // with a separate audio output is adopted, record the mic stream to its own file and register
        // it through ClipMeta.AudioTracksInfo (gameAudioFile/micAudioFile).
        audio.Channels = AudioChannels.Stereo;
        audio.Bitrate = AudioBitrate.bitrate_192kbps;
    }

    private static CaptureAudioSource? ResolveMic(string? deviceId)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                var match = Recorder.GetSystemAudioCaptureDevices().FirstOrDefault(
                    d => string.Equals(d.DeviceName, deviceId, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(d.FriendlyName, deviceId, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    return new CaptureAudioSource { DeviceName = match.DeviceName };
                }
            }

            return CaptureAudioSource.Default;
        }
        catch
        {
            return null;
        }
    }

    private static T? Safe<T>(Func<T> read) where T : class
    {
        try
        {
            return read();
        }
        catch
        {
            return null;
        }
    }
}
