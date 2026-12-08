using Clipwave.Core.Logging;
using Clipwave.Core.Models;
using ScreenRecorderLib;

namespace Clipwave.Core.Capture;

public interface ICaptureService : IDisposable
{
    /// <summary>A finished replay file, ready to be published into the library.</summary>
    event Action<string>? ReplaySaved;

    event Action<bool>? BufferStateChanged;

    /// <summary>Human-readable failure; the app keeps running with the buffer off.</summary>
    event Action<string>? CaptureError;

    bool IsRunning { get; }
    int BufferSeconds { get; }

    /// <summary>Starts continuous replay recording for <paramref name="source"/>.</summary>
    void Start(CaptureSourceInfo source, AppSettings settings);

    void Stop();

    /// <summary>
    /// Extracts the last <paramref name="window"/> into a new clip file and returns its path.
    /// Recording keeps running while the tail is copied.
    /// </summary>
    Task<string> SaveReplay(TimeSpan window, ClipTrigger trigger, string? game = null, string? eventType = null);
}

/// <summary>
/// Continuous replay buffer. Video is recorded into rolling fragmented-MP4 segments
/// (fragmented so a file that is still being written stays readable). Saving copies
/// the requested tail with ffmpeg without stopping the capture; old segments are
/// pruned so disk use stays around two buffers.
/// </summary>
public sealed class CaptureService : ICaptureService
{
    /// <summary>Data that has not reached a complete MP4 fragment yet is skipped at the live tail.</summary>
    private static readonly TimeSpan TailSafety = TimeSpan.FromSeconds(1.5);

    /// <summary>A saved replay younger than this may still be on its way into the library.</summary>
    private static readonly TimeSpan SavedFileGrace = TimeSpan.FromHours(1);

    private readonly IFfmpegTool _ffmpeg;
    private readonly string _bufferDirectory;
    private readonly AppLogger? _logger;
    private readonly object _gate = new();
    private readonly List<Segment> _segments = new();

    private Recorder? _recorder;
    private FileStream? _stream;
    private Segment? _current;
    private Timer? _rotation;
    private AppSettings? _settings;
    private int _activeSaves;

    public CaptureService(IFfmpegTool ffmpeg, string bufferDirectory, AppLogger? logger = null)
    {
        _ffmpeg = ffmpeg;
        _bufferDirectory = bufferDirectory;
        _logger = logger;
    }

    public event Action<string>? ReplaySaved;
    public event Action<bool>? BufferStateChanged;
    public event Action<string>? CaptureError;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _recorder is not null;
            }
        }
    }

    public int BufferSeconds
    {
        get
        {
            lock (_gate)
            {
                return _settings?.Replay.BufferSeconds ?? 0;
            }
        }
    }

    public void Start(CaptureSourceInfo source, AppSettings settings)
    {
        if (!_ffmpeg.IsAvailable)
        {
            throw new InvalidOperationException($"ffmpeg não encontrado ({FfmpegTool.EnvVar} ou tools/ffmpeg). Rode scripts/fetch-ffmpeg.ps1.");
        }

        lock (_gate)
        {
            if (_recorder is not null)
            {
                throw new InvalidOperationException("o replay buffer já está em execução");
            }

            Directory.CreateDirectory(_bufferDirectory);
            CleanRollingFiles();
            _settings = settings;
            try
            {
                StartSegmentLocked(source);
            }
            catch
            {
                _settings = null;
                throw;
            }

            // buffer + slack: by the time a segment rotates the next one already covers a full window.
            var rotation = TimeSpan.FromSeconds(Math.Max(30, settings.Replay.BufferSeconds + 15));
            // A failed rotation may have left the previous timer behind.
            _rotation?.Dispose();
            _rotation = new Timer(_ => Rotate(source), null, rotation, rotation);
        }

        _logger?.Info($"replay buffer started on {source.Name}");
        BufferStateChanged?.Invoke(true);
    }

    public void Stop()
    {
        Timer? rotation;
        lock (_gate)
        {
            rotation = _rotation;
            _rotation = null;
        }

        rotation?.Dispose();

        bool wasRunning;
        lock (_gate)
        {
            wasRunning = _recorder is not null;
            StopSegmentLocked();
            _segments.Clear();
            _settings = null;
            CleanRollingFiles();
        }

        if (wasRunning)
        {
            _logger?.Info("replay buffer stopped");
            BufferStateChanged?.Invoke(false);
        }
    }

    public async Task<string> SaveReplay(TimeSpan window, ClipTrigger trigger, string? game = null, string? eventType = null)
    {
        List<(string Path, DateTime Start, DateTime End)> snapshot;
        DateTime now;
        lock (_gate)
        {
            if (_recorder is null || _current is null)
            {
                throw new InvalidOperationException("o replay buffer não está em execução");
            }

            now = DateTime.Now;
            var current = _current;
            snapshot = _segments
                .Select(s => (Path: s.Path, Start: s.Start, End: s == current ? now - TailSafety : s.End))
                .Where(s => s.End > s.Start)
                .ToList();
            _activeSaves++;
        }

        var parts = new List<string>();
        string? target = null;
        try
        {
            var savedDirectory = Path.Combine(_bufferDirectory, "saved");
            Directory.CreateDirectory(savedDirectory);
            target = ClipNames.Create(savedDirectory, DateTimeOffset.Now, game, trigger);
            var windowStart = now - window;
            foreach (var segment in snapshot.Where(s => s.End > windowStart).OrderBy(s => s.Start))
            {
                var from = segment.Start > windowStart ? segment.Start : windowStart;
                var to = segment.End;
                if (to - from < TimeSpan.FromMilliseconds(200))
                {
                    continue;
                }

                var part = target + $".part{parts.Count}.mp4";
                await _ffmpeg.ExtractTailAsync(segment.Path, part, to - from).ConfigureAwait(false);
                parts.Add(part);
            }

            if (parts.Count == 0)
            {
                throw new InvalidOperationException("ainda não há gravação suficiente no buffer - aguarde alguns segundos");
            }

            if (parts.Count == 1)
            {
                File.Move(parts[0], target, overwrite: true);
            }
            else
            {
                await _ffmpeg.ConcatAsync(parts, target).ConfigureAwait(false);
            }
        }
        catch
        {
            if (target is not null)
            {
                TryDelete(target);
            }

            throw;
        }
        finally
        {
            foreach (var part in parts)
            {
                TryDelete(part);
            }

            lock (_gate)
            {
                _activeSaves--;
            }
        }

        _logger?.Info($"replay saved: {Path.GetFileName(target!)} ({trigger}{(eventType is null ? "" : $"/{eventType}")})");
        ReplaySaved?.Invoke(target!);
        return target!;
    }

    public void Dispose() => Stop();

    private void StartSegmentLocked(CaptureSourceInfo source)
    {
        var now = DateTime.Now;
        var path = Path.Combine(_bufferDirectory, $"rolling_{now:yyyyMMdd_HHmmss_fff}.mp4");
        // FileShare.Read is what lets ffmpeg read the file while the recorder keeps writing it.
        var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
        var options = CaptureOptionsFactory.Create(_settings!, source);
        var recorder = Recorder.CreateRecorder(options);
        recorder.OnRecordingFailed += (_, args) =>
        {
            _logger?.Error($"capture failed: {args.Error}");
            CaptureError?.Invoke(args.Error);
        };

        try
        {
            recorder.Record(stream);
        }
        catch
        {
            recorder.Dispose();
            stream.Dispose();
            throw;
        }

        _recorder = recorder;
        _stream = stream;
        _current = new Segment(path, now);
        _segments.Add(_current);
    }

    private void StopSegmentLocked()
    {
        var recorder = _recorder;
        var stream = _stream;
        _recorder = null;
        _stream = null;
        _current = null;
        if (recorder is null)
        {
            return;
        }

        try
        {
            recorder.Stop();
            WaitForIdle(recorder, TimeSpan.FromSeconds(5));
        }
        catch (Exception error)
        {
            _logger?.Warn($"recorder stop failed: {error.Message}");
        }
        finally
        {
            try
            {
                recorder.Dispose();
            }
            catch
            {
                // native teardown is best effort
            }

            stream?.Dispose();
        }
    }

    private void Rotate(CaptureSourceInfo source)
    {
        try
        {
            lock (_gate)
            {
                if (_recorder is null)
                {
                    return;
                }

                // Stop-then-start leaves a short gap (encoder finalize + startup), which is the
                // accepted tradeoff for bounded disk use; a dual-recorder handoff was rejected
                // because two simultaneous captures double GPU cost and are not guaranteed.
                if (_current is not null)
                {
                    _current.End = DateTime.Now;
                }

                StopSegmentLocked();
                StartSegmentLocked(source);
            }

            PruneSegments();
        }
        catch (Exception error)
        {
            _logger?.Error("replay rotation failed", error);
            CaptureError?.Invoke($"falha ao rotacionar o buffer: {error.Message}");

            // The old segment was stopped and the new one could not start: the buffer is
            // dead. Say so instead of leaving the UI showing "buffer active" forever.
            bool stopped;
            lock (_gate)
            {
                stopped = _recorder is null;
                if (stopped)
                {
                    _segments.Clear();
                    _settings = null;
                }
            }

            if (stopped)
            {
                BufferStateChanged?.Invoke(false);
            }
        }
    }

    private void PruneSegments()
    {
        lock (_gate)
        {
            if (_activeSaves > 0 || _settings is null)
            {
                return;
            }

            // Anything ending before the window start can never be needed again.
            var cutoff = DateTime.Now - TimeSpan.FromSeconds(_settings.Replay.BufferSeconds);
            for (var i = _segments.Count - 1; i >= 0; i--)
            {
                var segment = _segments[i];
                if (segment != _current && segment.End != default && segment.End < cutoff)
                {
                    _segments.RemoveAt(i);
                    TryDelete(segment.Path);
                }
            }
        }
    }

    private void CleanRollingFiles()
    {
        // Callers hold _gate. An in-flight save is reading these files: deleting them
        // would lose the clip it is building.
        if (_activeSaves > 0)
        {
            return;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(_bufferDirectory, "rolling_*.mp4"))
            {
                TryDelete(file);
            }

            // Saved replays are scratch files: the library keeps its own copy. A recent one
            // may still be on its way there, so only stale leftovers are removed.
            var saved = Path.Combine(_bufferDirectory, "saved");
            if (Directory.Exists(saved))
            {
                foreach (var file in Directory.EnumerateFiles(saved, "*.mp4"))
                {
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > SavedFileGrace)
                    {
                        TryDelete(file);
                    }
                }
            }
        }
        catch
        {
            // best effort
        }
    }

    private static void WaitForIdle(Recorder recorder, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (recorder.Status != RecorderStatus.Idle && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(50);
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
            // a reader (ffmpeg) may still hold it; it is pruned on a later pass
        }
    }

    private sealed class Segment
    {
        public Segment(string path, DateTime start)
        {
            Path = path;
            Start = start;
        }

        public string Path { get; }
        public DateTime Start { get; }
        public DateTime End { get; set; }
    }
}
