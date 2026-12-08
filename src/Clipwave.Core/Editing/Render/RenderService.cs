using System.Diagnostics;
using System.Globalization;
using System.Text;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Render;

/// <summary>One render request; <see cref="MediaBaseDirectory"/> is the folder the project paths are relative to.</summary>
public sealed class RenderJob
{
    public required ClipProject Project { get; init; }
    public required string OutputPath { get; init; }
    public required string MediaBaseDirectory { get; init; }
    public RenderPreset? Preset { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(30);
}

public sealed record RenderProgress(string OutputPath, double Percent, TimeSpan Processed, TimeSpan Total, double Fps, double Speed);

public sealed record RenderResult(string OutputPath, TimeSpan Duration, int Width, int Height, bool HasAudio, TimeSpan Elapsed);

public sealed class RenderException : Exception
{
    public RenderException(string message, string outputPath, int exitCode = -1, string? logPath = null, Exception? inner = null)
        : base(message, inner)
    {
        OutputPath = outputPath;
        ExitCode = exitCode;
        LogPath = logPath;
    }

    public string OutputPath { get; }
    public int ExitCode { get; }

    /// <summary>stderr + arguments of the failed job, written next to the output (null when not written).</summary>
    public string? LogPath { get; }
}

/// <summary>
/// Serialized render queue. Jobs run one at a time; progress comes from ffmpeg's
/// <c>-progress pipe:1</c> stream, and the result is written to a scratch file on the same
/// volume, probed, and only then renamed over the final path - a failed or cancelled render
/// never leaves a half file under the requested name.
/// </summary>
public sealed class RenderService
{
    private readonly IFfmpegTool _ffmpeg;
    private readonly string? _workDirectory;
    private readonly SemaphoreSlim _queue = new(1, 1);

    public RenderService(IFfmpegTool ffmpeg, string? workDirectory = null)
    {
        _ffmpeg = ffmpeg ?? throw new ArgumentNullException(nameof(ffmpeg));
        _workDirectory = workDirectory;
    }

    /// <summary>Raised on the thread that awaits the job, once per ffmpeg progress update.</summary>
    public event Action<RenderProgress>? RenderProgress;

    public event Action<RenderResult>? RenderCompleted;

    public event Action<RenderException>? RenderFailed;

    /// <summary>
    /// Enqueues a job and completes when it is rendered. Cancelling kills the ffmpeg process
    /// tree and throws <see cref="OperationCanceledException"/>; a job that exceeds its
    /// timeout fails with <see cref="RenderException"/>.
    /// </summary>
    public async Task<RenderResult> RenderAsync(RenderJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(job.Project);
        if (string.IsNullOrWhiteSpace(job.OutputPath)) throw new ArgumentException("saída do render vazia", nameof(job));
        if (string.IsNullOrWhiteSpace(job.MediaBaseDirectory)) throw new ArgumentException("pasta de mídia do projeto vazia", nameof(job));
        if (!_ffmpeg.IsAvailable)
        {
            throw new InvalidOperationException(
                $"ffmpeg não encontrado. Rode scripts/fetch-ffmpeg.ps1 ou defina {FfmpegTool.EnvVar}.");
        }

        await _queue.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RunAsync(job, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _queue.Release();
        }
    }

    private async Task<RenderResult> RunAsync(RenderJob job, CancellationToken cancellationToken)
    {
        var outputPath = Path.GetFullPath(job.OutputPath);
        if (!outputPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("a saída do render deve ser um arquivo .mp4", nameof(job));
        }

        var directory = Path.GetDirectoryName(outputPath)!;
        Directory.CreateDirectory(directory);

        // Scratch file on the same volume: the final step is an atomic rename.
        var tempPath = outputPath + ".clipwave-tmp.mp4";
        var subtitlePath = outputPath + ".clipwave.ass";
        var logDirectory = _workDirectory ?? directory;
        Directory.CreateDirectory(logDirectory);
        var logPath = Path.Combine(logDirectory, Path.GetFileNameWithoutExtension(outputPath) + ".render.log");
        TryDelete(logPath);
        var started = Stopwatch.StartNew();

        var graph = FfmpegGraphBuilder.Build(job.Project, new FfmpegGraphOptions
        {
            OutputPath = tempPath,
            MediaBaseDirectory = job.MediaBaseDirectory,
            Preset = job.Preset,
            SubtitlePath = subtitlePath
        });

        try
        {
            if (graph.SubtitleContent is not null)
            {
                await File.WriteAllTextAsync(subtitlePath, graph.SubtitleContent, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            }

            await RunFfmpegAsync(graph, outputPath, TimeSpan.FromSeconds(job.Project.Duration), logPath, job.Timeout, cancellationToken).ConfigureAwait(false);

            var info = await _ffmpeg.ProbeAsync(tempPath, cancellationToken).ConfigureAwait(false);
            if (info.Duration <= TimeSpan.Zero || info.Width <= 0 || info.Height <= 0)
            {
                throw new RenderException("o arquivo renderizado não tem vídeo válido", outputPath, logPath: logPath);
            }

            File.Move(tempPath, outputPath, overwrite: true);
            var result = new RenderResult(outputPath, info.Duration, info.Width, info.Height, info.HasAudio, started.Elapsed);
            RenderCompleted?.Invoke(result);
            return result;
        }
        catch (RenderException error)
        {
            RenderFailed?.Invoke(error);
            throw;
        }
        finally
        {
            TryDelete(tempPath);
            TryDelete(subtitlePath);
        }
    }

    private async Task RunFfmpegAsync(
        FfmpegGraph graph,
        string outputPath,
        TimeSpan total,
        string logPath,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "-hide_banner", "-nostats", "-progress", "pipe:1" };
        foreach (var input in graph.Inputs)
        {
            arguments.Add("-i");
            arguments.Add(input);
        }

        arguments.Add("-filter_complex");
        arguments.Add(graph.FilterComplex);
        arguments.AddRange(graph.OutputArgs);

        var startInfo = new ProcessStartInfo(_ffmpeg.FfmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo) ?? throw new RenderException("não foi possível iniciar o ffmpeg", outputPath);
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        var progress = new FfmpegProgress();
        try
        {
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync(timeoutSource.Token).ConfigureAwait(false)) is not null)
            {
                if (!progress.Apply(line)) continue;
                var percent = total.TotalSeconds <= 0
                    ? 0
                    : Math.Clamp(progress.OutTime.TotalSeconds / total.TotalSeconds * 100, 0, 100);
                RenderProgress?.Invoke(new RenderProgress(outputPath, percent, progress.OutTime, total, progress.Fps, progress.Speed));
            }

            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            var cancelledStderr = await ReadStderr(stderrTask).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            WriteLog(logPath, arguments, cancelledStderr, null);
            throw new RenderException($"render excedeu o limite de {timeout.TotalMinutes:0} minuto(s)", outputPath, logPath: logPath);
        }

        var errorOutput = await stderrTask.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            WriteLog(logPath, arguments, errorOutput, process.ExitCode);
            throw new RenderException(
                $"ffmpeg falhou (código {process.ExitCode}): {Tail(errorOutput)}",
                outputPath,
                process.ExitCode,
                logPath);
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch
        {
            // already gone
        }
    }

    private static async Task<string> ReadStderr(Task<string> stderrTask)
    {
        try
        {
            return await stderrTask.ConfigureAwait(false);
        }
        catch
        {
            return "";
        }
    }

    private static string Tail(string stderr) =>
        string.Join(" | ", stderr.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).TakeLast(4));

    private static void WriteLog(string path, IReadOnlyList<string> arguments, string stderr, int? exitCode)
    {
        try
        {
            var builder = new StringBuilder();
            builder.AppendLine(CultureInfo.InvariantCulture, $"exit: {(exitCode?.ToString(CultureInfo.InvariantCulture) ?? "timeout/cancelado")}");
            builder.AppendLine("args:");
            foreach (var argument in arguments)
            {
                builder.AppendLine("  " + argument);
            }

            builder.AppendLine("stderr:");
            builder.AppendLine(stderr);
            File.WriteAllText(path, builder.ToString());
        }
        catch
        {
            // the log is diagnostic only; never mask the render error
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
            // best effort cleanup
        }
    }
}
