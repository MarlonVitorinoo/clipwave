using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Clipwave.Core.Capture;

public sealed record FfmpegProbeInfo(
    TimeSpan Duration,
    int Width,
    int Height,
    string? VideoCodec,
    bool HasAudio,
    double? Fps = null,
    string? AudioCodec = null,
    int? BitrateKbps = null);

public sealed class FfmpegException : Exception
{
    public FfmpegException(string message, int exitCode = -1, string details = "")
        : base(message)
    {
        ExitCode = exitCode;
        Details = details;
    }

    public int ExitCode { get; }

    /// <summary>Last lines of ffmpeg stderr, useful for logs (never contains secrets).</summary>
    public string Details { get; }
}

public interface IFfmpegTool
{
    string FfmpegPath { get; }
    bool IsAvailable { get; }

    Task<FfmpegProbeInfo> ProbeAsync(string input, CancellationToken cancellationToken = default);
    Task TrimAsync(string input, string output, TimeSpan start, TimeSpan duration, CancellationToken cancellationToken = default);

    /// <summary>Frame-accurate trim: seeks after the input, so h264/aac are re-encoded.</summary>
    Task TrimPreciseAsync(string input, string output, TimeSpan start, TimeSpan duration, CancellationToken cancellationToken = default);

    Task ChangeSpeedAsync(string input, string output, double speed, CancellationToken cancellationToken = default);
    Task SetVolumeAsync(string input, string output, double volumeDb, CancellationToken cancellationToken = default);
    Task MuteAudioAsync(string input, string output, CancellationToken cancellationToken = default);
    Task ExportMp4Async(string input, string output, CancellationToken cancellationToken = default);
    Task ThumbnailAsync(string input, string output, TimeSpan at, CancellationToken cancellationToken = default);
    Task ExtractTailAsync(string input, string output, TimeSpan window, TimeSpan endOffset = default, CancellationToken cancellationToken = default);
    Task RemuxToMp4Async(string input, string output, CancellationToken cancellationToken = default);
    Task ConcatAsync(IReadOnlyList<string> inputs, string output, CancellationToken cancellationToken = default);
}

/// <summary>
/// ffmpeg wrapper: locates the bundled binary, serializes every invocation
/// (one process at a time keeps I/O predictable) and turns failures into
/// <see cref="FfmpegException"/> with the real stderr tail.
/// </summary>
public sealed class FfmpegTool : IFfmpegTool
{
    public const string EnvVar = "CLIPWAVE_FFMPEG";

    private readonly SemaphoreSlim _queue = new(1, 1);
    private readonly string? _ffmpegPath;
    private readonly TimeSpan _timeout;

    public FfmpegTool(string? ffmpegPath = null, TimeSpan? timeout = null)
    {
        _ffmpegPath = ffmpegPath ?? Locate();
        _timeout = timeout ?? TimeSpan.FromMinutes(5);
    }

    public string FfmpegPath => _ffmpegPath ?? throw new InvalidOperationException(
        $"ffmpeg not found. Run scripts/fetch-ffmpeg.ps1 or set {EnvVar}.");

    public bool IsAvailable => _ffmpegPath is not null && File.Exists(_ffmpegPath);

    /// <summary>CLIPWAVE_FFMPEG wins, then tools/ffmpeg/ffmpeg.exe walking up from the app directory.</summary>
    public static string? Locate()
    {
        var fromEnv = Environment.GetEnvironmentVariable(EnvVar);
        if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv))
        {
            return fromEnv;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 8 && dir is not null; depth++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tools", "ffmpeg", "ffmpeg.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var local = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        return File.Exists(local) ? local : null;
    }

    public async Task<FfmpegProbeInfo> ProbeAsync(string input, CancellationToken cancellationToken = default)
    {
        // ffmpeg exits 1 without an output file; the media info on stderr is still what we want.
        var stderr = await RunAsync(new[] { "-hide_banner", "-i", input }, cancellationToken, allowFailure: true).ConfigureAwait(false);
        return ParseProbe(stderr) ?? throw new FfmpegException($"could not read media info from {input}", details: Tail(stderr));
    }

    public Task TrimAsync(string input, string output, TimeSpan start, TimeSpan duration, CancellationToken cancellationToken = default) =>
        RunAsync(new[]
        {
            "-hide_banner", "-y",
            "-ss", Seconds(start), "-i", input, "-t", Seconds(duration),
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "160k",
            "-movflags", "+faststart", output
        }, cancellationToken);

    public Task TrimPreciseAsync(string input, string output, TimeSpan start, TimeSpan duration, CancellationToken cancellationToken = default) =>
        RunAsync(new[]
        {
            "-hide_banner", "-y",
            // -ss after -i decodes from the start: frame-accurate, at the cost of re-encoding.
            "-i", input, "-ss", Seconds(start), "-t", Seconds(duration),
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "160k",
            "-movflags", "+faststart", output
        }, cancellationToken);

    public async Task ChangeSpeedAsync(string input, string output, double speed, CancellationToken cancellationToken = default)
    {
        if (speed is <= 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "speed must be in (0, 100]");
        }

        var info = await ProbeAsync(input, cancellationToken).ConfigureAwait(false);
        var setpts = $"setpts=PTS/{(speed).ToString("0.####", CultureInfo.InvariantCulture)}";
        var filter = info.HasAudio
            ? $"[0:v]{setpts}[v];[0:a]{AtempoChain(speed)}[a]"
            : $"[0:v]{setpts}[v]";
        var arguments = new List<string>
        {
            "-hide_banner", "-y", "-i", input, "-filter_complex", filter, "-map", "[v]"
        };
        if (info.HasAudio)
        {
            arguments.AddRange(new[] { "-map", "[a]", "-c:a", "aac", "-b:a", "160k" });
        }

        arguments.AddRange(new[]
        {
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", output
        });
        await RunAsync(arguments, cancellationToken).ConfigureAwait(false);
    }

    public async Task SetVolumeAsync(string input, string output, double volumeDb, CancellationToken cancellationToken = default)
    {
        var info = await ProbeAsync(input, cancellationToken).ConfigureAwait(false);
        var arguments = new List<string> { "-hide_banner", "-y", "-i", input, "-c:v", "copy" };
        if (info.HasAudio)
        {
            arguments.AddRange(new[]
            {
                "-af", $"volume={volumeDb.ToString("0.##", CultureInfo.InvariantCulture)}dB",
                "-c:a", "aac", "-b:a", "160k"
            });
        }
        else
        {
            arguments.Add("-an");
        }

        arguments.AddRange(new[] { "-movflags", "+faststart", output });
        await RunAsync(arguments, cancellationToken).ConfigureAwait(false);
    }

    public async Task MuteAudioAsync(string input, string output, CancellationToken cancellationToken = default) =>
        await RunAsync(new[]
        {
            "-hide_banner", "-y", "-i", input, "-c:v", "copy", "-an",
            "-movflags", "+faststart", output
        }, cancellationToken).ConfigureAwait(false);

    public Task ExportMp4Async(string input, string output, CancellationToken cancellationToken = default) =>
        RunAsync(new[]
        {
            "-hide_banner", "-y", "-i", input,
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "160k",
            "-movflags", "+faststart", output
        }, cancellationToken);

    public Task ThumbnailAsync(string input, string output, TimeSpan at, CancellationToken cancellationToken = default) =>
        RunAsync(new[]
        {
            "-hide_banner", "-y",
            "-ss", Seconds(at), "-i", input,
            "-frames:v", "1",
            "-vf", "scale=640:-2:force_original_aspect_ratio=decrease",
            output
        }, cancellationToken);

    /// <summary>
    /// Copies the last <paramref name="window"/> of a (possibly still growing) recording.
    /// Two passes: remux to a complete file first, then seek - seeking directly in a live
    /// fragmented file lands at the wrong byte offset because its duration is not final.
    /// </summary>
    public async Task ExtractTailAsync(string input, string output, TimeSpan window, TimeSpan endOffset = default, CancellationToken cancellationToken = default)
    {
        var temp = output + ".src.mp4";
        try
        {
            try
            {
                await RunAsync(new[] { "-hide_banner", "-y", "-i", input, "-c", "copy", "-movflags", "+faststart", temp }, cancellationToken).ConfigureAwait(false);
            }
            catch (FfmpegException)
            {
                // A truncated last fragment can make the copy exit non-zero after writing usable data.
                if (!File.Exists(temp) || new FileInfo(temp).Length < 1024)
                {
                    throw;
                }
            }

            var info = await ProbeAsync(temp, cancellationToken).ConfigureAwait(false);
            var end = info.Duration - endOffset;
            if (end > info.Duration)
            {
                end = info.Duration;
            }

            var start = end - window;
            if (start < TimeSpan.Zero)
            {
                start = TimeSpan.Zero;
            }

            var length = end - start;
            if (length <= TimeSpan.Zero)
            {
                throw new FfmpegException("the buffered recording is shorter than the requested window");
            }

            await RunAsync(new[]
            {
                "-hide_banner", "-y",
                "-ss", Seconds(start), "-i", temp, "-t", Seconds(length),
                "-c", "copy", "-movflags", "+faststart", output
            }, cancellationToken).ConfigureAwait(false);

            if (!File.Exists(output) || new FileInfo(output).Length < 1024)
            {
                // Stream copy starts at the previous keyframe; if none exists yet, re-encode instead.
                await RunAsync(new[]
                {
                    "-hide_banner", "-y",
                    "-ss", Seconds(start), "-i", temp, "-t", Seconds(length),
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", "22",
                    "-c:a", "aac", "-b:a", "160k",
                    "-movflags", "+faststart", output
                }, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            TryDelete(temp);
        }
    }

    public Task RemuxToMp4Async(string input, string output, CancellationToken cancellationToken = default) =>
        RunAsync(new[] { "-hide_banner", "-y", "-i", input, "-c", "copy", "-movflags", "+faststart", output }, cancellationToken);

    public async Task ConcatAsync(IReadOnlyList<string> inputs, string output, CancellationToken cancellationToken = default)
    {
        if (inputs.Count == 0)
        {
            throw new ArgumentException("no inputs to concatenate", nameof(inputs));
        }

        var listFile = output + ".concat.txt";
        try
        {
            var builder = new StringBuilder();
            foreach (var input in inputs)
            {
                var path = Path.GetFullPath(input).Replace('\\', '/').Replace("'", "'\\''");
                builder.AppendLine(CultureInfo.InvariantCulture, $"file '{path}'");
            }

            await File.WriteAllTextAsync(listFile, builder.ToString(), cancellationToken).ConfigureAwait(false);
            await RunAsync(new[]
            {
                "-hide_banner", "-y",
                "-f", "concat", "-safe", "0", "-i", listFile,
                "-c", "copy", "-movflags", "+faststart", output
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            TryDelete(listFile);
        }
    }

    public static FfmpegProbeInfo? ParseProbe(string stderr)
    {
        var duration = Regex.Match(stderr, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
        if (!duration.Success)
        {
            return null;
        }

        var span = new TimeSpan(0, int.Parse(duration.Groups[1].Value), int.Parse(duration.Groups[2].Value),
            0, (int)(double.Parse(duration.Groups[3].Value, CultureInfo.InvariantCulture) * 1000));
        var video = Regex.Match(stderr, @"Video:\s*([\w-]+).*?,\s*(\d{2,5})x(\d{2,5})");
        var fps = Regex.Match(stderr, @"(\d+(?:\.\d+)?)\s+fps");
        var audio = Regex.Match(stderr, @"Audio:\s*([\w-]+)");
        var bitrate = Regex.Match(stderr, @"bitrate:\s*(\d+)\s*kb/s");
        return new FfmpegProbeInfo(
            span,
            video.Success ? int.Parse(video.Groups[2].Value) : 0,
            video.Success ? int.Parse(video.Groups[3].Value) : 0,
            video.Success ? video.Groups[1].Value : null,
            audio.Success,
            fps.Success ? double.Parse(fps.Groups[1].Value, CultureInfo.InvariantCulture) : null,
            audio.Success ? audio.Groups[1].Value : null,
            bitrate.Success ? int.Parse(bitrate.Groups[1].Value, CultureInfo.InvariantCulture) : null);
    }

    /// <summary>atempo only accepts 0.5-2.0 per instance; chain instances for larger factors.</summary>
    internal static string AtempoChain(double speed)
    {
        var parts = new List<string>();
        var remaining = speed;
        while (remaining > 2)
        {
            parts.Add("atempo=2");
            remaining /= 2;
        }

        while (remaining < 0.5)
        {
            parts.Add("atempo=0.5");
            remaining /= 0.5;
        }

        parts.Add($"atempo={remaining.ToString("0.####", CultureInfo.InvariantCulture)}");
        return string.Join(',', parts);
    }

    private async Task<string> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken, bool allowFailure = false)
    {
        await _queue.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var startInfo = new ProcessStartInfo(FfmpegPath)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo) ?? throw new FfmpegException("could not start ffmpeg");
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_timeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // already gone
                }

                throw new FfmpegException($"ffmpeg timed out after {_timeout.TotalSeconds:0}s");
            }

            var stderr = await stderrTask.ConfigureAwait(false);
            await stdoutTask.ConfigureAwait(false);
            if (process.ExitCode != 0 && !allowFailure)
            {
                throw new FfmpegException($"ffmpeg failed (exit {process.ExitCode}): {Tail(stderr)}", process.ExitCode, Tail(stderr));
            }

            return stderr;
        }
        finally
        {
            _queue.Release();
        }
    }

    private static string Seconds(TimeSpan value) => value.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Tail(string stderr) =>
        string.Join(" | ", stderr.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).TakeLast(4));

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
