using System.Globalization;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing.Captions;
using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Render;

/// <summary>
/// Compiled ffmpeg invocation: one <c>-i</c> per entry of <see cref="Inputs"/> (in order),
/// the <see cref="FilterComplex"/> text, and the output arguments (maps, codecs, target file).
/// The subtitle file, when present, must be written to <see cref="SubtitlePath"/> before ffmpeg runs.
/// </summary>
public sealed record FfmpegGraph(
    IReadOnlyList<string> Inputs,
    string FilterComplex,
    IReadOnlyList<string> OutputArgs,
    string? SubtitlePath,
    string? SubtitleContent);

public sealed class FfmpegGraphOptions
{
    /// <summary>Where ffmpeg writes the result; also where the .ass file goes when no explicit path is given.</summary>
    public required string OutputPath { get; init; }

    /// <summary>Directory of the .cwproj file; every project media path resolves against it.</summary>
    public required string MediaBaseDirectory { get; init; }

    public string? SubtitlePath { get; init; }

    /// <summary>Optional export target; without it the project canvas and CRF are used as-is.</summary>
    public RenderPreset? Preset { get; init; }
}

/// <summary>
/// Turns a <see cref="ClipProject"/> into an ffmpeg graph. Pure: no files are touched, so
/// every decision (filters, order, escaping, maps) is unit-testable as strings.
///
/// Layout: a black canvas of the project size/duration is the base; every video item is
/// trimmed, sped up, scaled/padded and overlaid at its start; overlay tracks use movie=;
/// text and captions are burned through one ASS file; audio items are trimmed, resampled,
/// delayed to their start and mixed per track (with optional sidechain ducking of music
/// under the microphone); the final mix is mapped to AAC.
/// Video items are video-only: embedded clip audio is not mixed - put the same file on an
/// audio track to hear it.
/// </summary>
public static class FfmpegGraphBuilder
{
    public static FfmpegGraph Build(ClipProject project, FfmpegGraphOptions options)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(options);
        ProjectValidator.ThrowIfInvalid(project);

        var width = project.Width;
        var height = project.Height;
        var fps = project.Fps;
        var duration = project.Duration;
        if (duration <= 0)
        {
            throw new InvalidOperationException("timeline vazia: não há nada para renderizar");
        }

        if (options.Preset is not null)
        {
            ValidatePreset(options.Preset);
        }

        var inputs = new List<string>();
        var filters = new List<string>();
        var counter = 0;

        string Next(string prefix) => prefix + (counter++).ToString(CultureInfo.InvariantCulture);

        // One input per item: reusing an input pad inside a filtergraph is not allowed, and
        // splitting every shared source would cost more than reopening the file.
        int AddInput(string sourcePath)
        {
            inputs.Add(ProjectPaths.Resolve(options.MediaBaseDirectory, sourcePath));
            return inputs.Count - 1;
        }

        // ---- video canvas + video tracks ----
        var video = Next("base");
        filters.Add(Inv($"color=c=black:s={width}x{height}:r={fps}:d={F(duration)}[{video}]"));

        foreach (var track in project.Tracks.Where(track => track.Kind == TrackKind.Video && !track.Muted))
        {
            foreach (var item in track.Items)
            {
                if (item.Muted) continue;
                var input = AddInput(item.SourcePath!);
                var chain = new List<string>
                {
                    Inv($"trim=start={F(item.SourceIn)}:end={F(item.SourceOut)}"),
                    Math.Abs(item.Speed - 1) < 0.0001 ? "setpts=PTS-STARTPTS" : Inv($"setpts=(PTS-STARTPTS)/{F(item.Speed)}"),
                    Inv($"fps={fps}"),
                    Inv($"scale={width}:{height}:force_original_aspect_ratio=decrease"),
                    Inv($"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=black")
                };
                chain.AddRange(EffectPresets.ToFilters(item.Effects, new EffectContext(item.Duration, width, height, fps)));
                chain.Add(Inv($"setpts=PTS+{F(item.TimelineStart)}/TB"));

                var segment = Next("seg");
                filters.Add($"[{input}:v]{string.Join(',', chain)}[{segment}]");
                var composite = Next("mix");
                filters.Add(Inv(
                    $"[{video}][{segment}]overlay=eof_action=pass:enable='between(t,{F(item.TimelineStart)},{F(item.TimelineEnd)})'[{composite}]"));
                video = composite;
            }
        }

        // ---- image/GIF overlay tracks ----
        foreach (var track in project.Tracks.Where(track => track.Kind == TrackKind.Overlay && !track.Muted))
        {
            foreach (var item in track.Items)
            {
                if (item.Muted) continue;
                var resolved = ProjectPaths.Resolve(options.MediaBaseDirectory, item.SourcePath!);
                var movie = Next("ovl");
                filters.Add(Inv(
                    $"movie={FfmpegFilterPath.Quote(resolved)},scale=w='min(iw,{width})':h='min(ih,{height})':force_original_aspect_ratio=decrease,setpts=PTS+{F(item.TimelineStart)}/TB[{movie}]"));
                var composite = Next("mix");
                filters.Add(Inv(
                    $"[{video}][{movie}]overlay=x=(W-w)/2:y=(H-h)/2:eof_action=repeat:enable='between(t,{F(item.TimelineStart)},{F(item.TimelineEnd)})'[{composite}]"));
                video = composite;
            }
        }

        // ---- burned text and captions ----
        string? subtitlePath = null;
        string? subtitleContent = null;
        if (AssWriter.HasSubtitles(project))
        {
            subtitleContent = AssWriter.Write(project);
            subtitlePath = options.SubtitlePath ?? Path.ChangeExtension(options.OutputPath, ".ass");
            var subtitled = Next("sub");
            filters.Add($"[{video}]subtitles={FfmpegFilterPath.Quote(subtitlePath)}[{subtitled}]");
            video = subtitled;
        }

        // ---- final video format (and export preset scaling) ----
        var tail = new List<string>();
        if (options.Preset is not null && (options.Preset.Width != width || options.Preset.Height != height))
        {
            tail.Add(Inv($"scale={options.Preset.Width}:{options.Preset.Height}:flags=lanczos"));
        }

        if (options.Preset is not null && options.Preset.Fps != fps)
        {
            tail.Add(Inv($"fps={options.Preset.Fps}"));
        }

        tail.Add("format=yuv420p");
        filters.Add($"[{video}]{string.Join(',', tail)}[vout]");

        // ---- audio tracks ----
        var audioBuses = new List<(TimelineTrack Track, string Label)>();
        foreach (var track in project.Tracks.Where(track => track.Kind == TrackKind.Audio && !track.Muted))
        {
            var labels = new List<string>();
            foreach (var item in track.Items)
            {
                if (item.Muted) continue;
                var input = AddInput(item.SourcePath!);
                var chain = new List<string>
                {
                    Inv($"atrim=start={F(item.SourceIn)}:end={F(item.SourceOut)}"),
                    "asetpts=PTS-STARTPTS",
                    "aresample=48000",
                    "aformat=channel_layouts=stereo"
                };
                if (Math.Abs(item.Speed - 1) > 0.0001) chain.Add(FfmpegTool.AtempoChain(item.Speed));
                if (Math.Abs(item.Volume - 100) > 0.0001) chain.Add(Inv($"volume={F(item.Volume / 100)}"));
                if (item.TimelineStart > 0) chain.Add(Inv($"adelay={Milliseconds(item.TimelineStart)}:all=1"));

                var label = Next("aud");
                filters.Add($"[{input}:a]{string.Join(',', chain)}[{label}]");
                labels.Add(label);
            }

            if (labels.Count == 0) continue;

            var bus = labels[0];
            if (labels.Count > 1)
            {
                var mixed = Next("abus");
                filters.Add($"[{string.Join("][", labels)}]amix=inputs={labels.Count}:duration=longest:normalize=0[{mixed}]");
                bus = mixed;
            }

            if (Math.Abs(track.Volume - 100) > 0.0001)
            {
                var adjusted = Next("avol");
                filters.Add(Inv($"[{bus}]volume={F(track.Volume / 100)}[{adjusted}]"));
                bus = adjusted;
            }

            audioBuses.Add((track, bus));
        }

        // ---- optional ducking: music compressed under the microphone mix ----
        var finalLabels = new List<string>();
        var ducked = audioBuses.Where(bus => bus.Track.DuckToVoice).ToList();
        var voices = audioBuses
            .Where(bus => bus.Track.AudioRole == AudioTrackRole.Microphone && !bus.Track.DuckToVoice)
            .ToList();

        if (ducked.Count > 0 && voices.Count > 0)
        {
            var voice = voices[0].Label;
            if (voices.Count > 1)
            {
                var voiceMix = Next("voice");
                filters.Add($"[{string.Join("][", voices.Select(v => v.Label))}]amix=inputs={voices.Count}:duration=longest:normalize=0[{voiceMix}]");
                voice = voiceMix;
            }

            var split = Enumerable.Range(0, ducked.Count + 1).Select(_ => Next("vsplit")).ToList();
            filters.Add($"[{voice}]asplit={split.Count}[{string.Join("][", split)}]");

            foreach (var bus in audioBuses)
            {
                var duckIndex = ducked.IndexOf(bus);
                if (duckIndex >= 0)
                {
                    var compressed = Next("duck");
                    filters.Add(Inv(
                        $"[{bus.Label}][{split[duckIndex + 1]}]sidechaincompress=threshold=0.03:ratio=8:attack=5:release=250:makeup=1[{compressed}]"));
                    finalLabels.Add(compressed);
                }
                else if (!voices.Contains(bus))
                {
                    finalLabels.Add(bus.Label);
                }
            }

            // The first split copy is the voice mix itself going into the final soundtrack.
            finalLabels.Add(split[0]);
        }
        else
        {
            finalLabels.AddRange(audioBuses.Select(bus => bus.Label));
        }

        string? audioOut = null;
        if (finalLabels.Count == 1)
        {
            audioOut = finalLabels[0];
        }
        else if (finalLabels.Count > 1)
        {
            audioOut = "aout";
            filters.Add($"[{string.Join("][", finalLabels)}]amix=inputs={finalLabels.Count}:duration=longest:normalize=0[{audioOut}]");
        }

        // ---- output ----
        var output = new List<string> { "-y", "-map", "[vout]" };
        if (audioOut is not null)
        {
            output.AddRange(new[] { "-map", $"[{audioOut}]", "-c:a", "aac", "-b:a", $"{project.Export.AudioBitrateKbps}k" });
        }
        else
        {
            output.Add("-an");
        }

        output.AddRange(new[]
        {
            "-c:v", project.Export.Codec,
            "-preset", project.Export.Preset,
            "-crf", (options.Preset?.Crf ?? project.Export.Crf).ToString(CultureInfo.InvariantCulture),
            "-pix_fmt", "yuv420p"
        });

        if (options.Preset is not null)
        {
            output.AddRange(new[]
            {
                "-maxrate", $"{options.Preset.VideoBitrateKbps}k",
                "-bufsize", $"{options.Preset.VideoBitrateKbps * 2}k"
            });
        }

        output.AddRange(new[] { "-movflags", "+faststart", "-t", F(duration), options.OutputPath });

        return new FfmpegGraph(inputs, string.Join(";", filters), output, subtitlePath, subtitleContent);
    }

    private static void ValidatePreset(RenderPreset preset)
    {
        if (preset.Width < ProjectLimits.MinDimension || preset.Height < ProjectLimits.MinDimension ||
            preset.Width > ProjectLimits.MaxDimension || preset.Height > ProjectLimits.MaxDimension ||
            preset.Width % 2 != 0 || preset.Height % 2 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), $"resolução inválida: {preset.Width}x{preset.Height}");
        }

        if (preset.Fps is < ProjectLimits.MinFps or > ProjectLimits.MaxFps)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), $"fps inválido: {preset.Fps}");
        }

        if (preset.VideoBitrateKbps is < 8_000 or > 50_000)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), $"bitrate deve ficar entre 8 e 50 Mbps: {preset.VideoBitrateKbps}");
        }

        if (preset.Crf is < 0 or > 51)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), $"crf inválido: {preset.Crf}");
        }
    }

    private static string Milliseconds(double seconds) =>
        ((long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

    private static string F(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
