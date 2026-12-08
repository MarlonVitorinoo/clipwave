using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Clipwave.Core.Capture;
using Clipwave.Core.Logging;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.Services;

/// <summary>
/// Owns the live capture session: wires buffer state, audio meter, highlight
/// detection, the event API and global hotkeys, and publishes saved replays
/// into the clip library. Runs independently of which view is open.
/// </summary>
public partial class CaptureCoordinator : ObservableObject, IDisposable
{
    private readonly ICaptureService _capture;
    private readonly CaptureSourceCatalog _catalog;
    private readonly IAudioMonitor _audio;
    private readonly IGameEventServer _events;
    private readonly IHotkeyManager _hotkeys;
    private readonly HighlightDetector _detector;
    private readonly IClipStore _clips;
    private readonly ISettingsStore _settings;
    private readonly AppState _state;
    private readonly NotificationService _notifications;
    private readonly AppLogger _logger;
    private readonly IFfmpegTool _ffmpeg;
    private readonly ThumbnailService _thumbnails;
    private readonly SemaphoreSlim _saveGate = new(1, 1);

    private bool _initialized;
    private bool _refreshingSources;
    private bool _refreshingAsync;
    private bool _disposed;

    private IForegroundWindowWatcher? _foregroundWatcher;
    private int _foregroundWatches;
    private bool _foregroundWatchFailed;

    public CaptureCoordinator(
        ICaptureService capture,
        CaptureSourceCatalog catalog,
        IAudioMonitor audio,
        IGameEventServer events,
        IHotkeyManager hotkeys,
        HighlightDetector detector,
        IClipStore clips,
        ISettingsStore settings,
        AppState state,
        NotificationService notifications,
        AppLogger logger,
        IFfmpegTool ffmpeg,
        ThumbnailService thumbnails)
    {
        _capture = capture;
        _catalog = catalog;
        _audio = audio;
        _events = events;
        _hotkeys = hotkeys;
        _detector = detector;
        _clips = clips;
        _settings = settings;
        _state = state;
        _notifications = notifications;
        _logger = logger;
        _ffmpeg = ffmpeg;
        _thumbnails = thumbnails;
    }

    [ObservableProperty]
    private bool _isBufferRunning;

    [ObservableProperty]
    private double _audioLevel;

    [ObservableProperty]
    private int _autoClipCount;

    [ObservableProperty]
    private bool _autoClipEnabled = true;

    [ObservableProperty]
    private CaptureSourceInfo? _selectedSource;

    [ObservableProperty]
    private string _captureStatus = "Buffer parado";

    [ObservableProperty]
    private ForegroundWindowInfo? _foreground;

    [ObservableProperty]
    private CaptureResolution? _resolution;

    [ObservableProperty]
    private CaptureSourcePresentation _presentation =
        CaptureSourcePresenter.Describe(null, null, CaptureMode.Auto, detectionAvailable: true);

    [ObservableProperty]
    private IReadOnlyList<DisplayInfo> _displays = Array.Empty<DisplayInfo>();

    [ObservableProperty]
    private bool _detectionAvailable = true;

    public ObservableCollection<CaptureSourceInfo> Sources { get; } = new();

    /// <summary>The foreground watcher runs only while a view needs live source info.</summary>
    public IDisposable WatchForeground()
    {
        _foregroundWatches++;
        EnsureForegroundWatcher();
        return new ForegroundLease(this);
    }

    public bool AutoDetectForeground
    {
        get => _settings.Current.Capture.AutoDetectForeground;
        set
        {
            if (value == AutoDetectForeground)
            {
                return;
            }

            _settings.Patch(new { capture = new { autoDetectForeground = value } });
        }
    }

    public CaptureMode Mode
    {
        get => CaptureModes.Parse(_settings.Current.Capture.CaptureMode);
        set
        {
            if (value == Mode)
            {
                return;
            }

            var text = value switch
            {
                CaptureMode.Window => "window",
                CaptureMode.Display => "display",
                _ => "auto"
            };
            _settings.Patch(new { capture = new { captureMode = text } });
        }
    }

    public string? PreferredSourceId
    {
        get
        {
            var id = _settings.Current.Capture.PreferredSourceId;
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }
        set
        {
            if (string.Equals(value, PreferredSourceId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _settings.Patch(new { capture = new { preferredSourceId = value ?? "" } });
            _ = RefreshSourcesAsync();
        }
    }

    public bool HasPreferredSource => PreferredSourceId is not null;

    public void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        var settings = _settings.Current;
        AutoClipEnabled = settings.AutoClip.Enabled;
        _settings.Changed += OnSettingsChanged;

        _capture.BufferStateChanged += OnBufferStateChanged;
        _capture.CaptureError += OnCaptureError;
        _audio.LevelSampled += OnAudioSample;
        _events.GameEventReceived += OnGameEvent;
        _hotkeys.Pressed += OnHotkeyPressed;
        _hotkeys.Conflict += conflict => OnUi(() =>
            _notifications.Notify($"Atalho {conflict.Accelerator} já está em uso por outro app.", ToastKind.Warning));
        _detector.Detected += OnHighlight;

        RefreshSources();
        RegisterHotkeys(settings.Hotkeys);

        if (settings.AutoClip.EventApi)
        {
            TryStartEventServer();
        }

        try
        {
            _audio.Start();
        }
        catch (Exception error)
        {
            _logger.Warn($"audio meter unavailable: {error.Message}");
        }

        if (SelectedSource is not null)
        {
            StartBuffer();
        }
    }

    public void RefreshSources() => ApplySources(_catalog.ListSources(), _catalog.GetDisplays());

    /// <summary>Enumerates sources off the UI thread; the last good cache is kept when it fails.</summary>
    public async Task RefreshSourcesAsync()
    {
        if (_refreshingAsync)
        {
            return;
        }

        _refreshingAsync = true;
        try
        {
            var (sources, displays) = await Task.Run(() => (_catalog.ListSources(), _catalog.GetDisplays()));
            OnUi(() =>
            {
                if (sources.Count == 0 && Sources.Count > 0)
                {
                    return;
                }

                ApplySources(sources, displays);
            });
        }
        catch (Exception error)
        {
            _logger.Warn($"source refresh failed: {error.Message}");
        }
        finally
        {
            _refreshingAsync = false;
        }
    }

    private void ApplySources(IReadOnlyList<CaptureSourceInfo> fresh, IReadOnlyList<DisplayInfo> displays)
    {
        var selectedId = SelectedSource?.Id;

        _refreshingSources = true;
        try
        {
            Sources.Clear();
            foreach (var source in fresh)
            {
                Sources.Add(source);
            }

            SelectedSource = Sources.FirstOrDefault(s => s.Id == selectedId)
                             ?? Sources.FirstOrDefault(s => s.Kind == CaptureSourceKind.Screen)
                             ?? Sources.FirstOrDefault();
        }
        finally
        {
            _refreshingSources = false;
        }

        Displays = displays;
        RecomputeResolution();
    }

    public void ToggleBuffer()
    {
        if (IsBufferRunning)
        {
            _capture.Stop();
            return;
        }

        StartBuffer();
    }

    public void StartBuffer()
    {
        var settings = _settings.Current;
        var foreground = _foregroundWatcher is null ? ReadForegroundOnce() : Foreground;
        var source = ResolveResolution(settings, foreground)?.Source ?? SelectedSource;
        if (source is null)
        {
            _notifications.Notify("Nenhuma fonte de captura disponível.", ToastKind.Warning);
            return;
        }

        try
        {
            _capture.Start(source, settings);
        }
        catch (Exception error)
        {
            _logger.Error("could not start capture", error);
            _state.IsBufferActive = false;
            _state.IsRecording = false;
            _notifications.Notify($"Não foi possível iniciar a captura: {error.Message}", ToastKind.Error);
        }
    }

    public void ToggleAutoClip()
    {
        AutoClipEnabled = !AutoClipEnabled;
        _notifications.Notify(AutoClipEnabled ? "Auto-clip ativado." : "Auto-clip desativado.", ToastKind.Info);
    }

    /// <summary>Saves a replay and registers it in the library. Failures become toasts, never crashes.</summary>
    public async Task SaveClipAsync(ClipTrigger trigger = ClipTrigger.Manual, string? game = null, string? eventType = null)
    {
        if (!_capture.IsRunning)
        {
            OnUi(() => _notifications.Notify("O buffer não está ativo.", ToastKind.Warning));
            return;
        }

        await _saveGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var window = TimeSpan.FromSeconds(Math.Max(5, _settings.Current.Replay.BufferSeconds));
            var resolvedGame = ResolveGameName(game);
            var path = await _capture.SaveReplay(window, trigger, resolvedGame, eventType).ConfigureAwait(false);

            ClipMeta meta;
            await using (var content = File.OpenRead(path))
            {
                meta = await _clips.AddAsync(new ClipDraft
                {
                    Game = resolvedGame,
                    Trigger = trigger,
                    EventType = eventType,
                    SourceName = SelectedSource?.Name
                }, content).ConfigureAwait(false);
            }

            // Metadata is a bonus: a failed probe must never lose a saved clip.
            await EnrichFromProbeAsync(meta).ConfigureAwait(false);

            // The clip is already in the library at this point: a thumbnail failure is only a warning.
            await _thumbnails.GenerateAsync(meta).ConfigureAwait(false);

            try
            {
                File.Delete(path);
            }
            catch
            {
                // the library copy is already safe; the scratch file is cleaned next start
            }

            OnUi(() =>
            {
                if (trigger != ClipTrigger.Manual)
                {
                    AutoClipCount++;
                }

                _notifications.Notify($"Clipe salvo: {meta.Title}", ToastKind.Success);
            });
        }
        catch (Exception error)
        {
            _logger.Error("save replay failed", error);
            OnUi(() => _notifications.Notify($"Não foi possível salvar o clipe: {error.Message}", ToastKind.Error));
        }
        finally
        {
            _saveGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        try
        {
            _capture.Stop();
        }
        catch (Exception error)
        {
            _logger.Warn($"capture stop on exit failed: {error.Message}");
        }

        if (_foregroundWatcher is { } foregroundWatcher)
        {
            foregroundWatcher.ForegroundChanged -= OnWatcherForegroundChanged;
            foregroundWatcher.Dispose();
            _foregroundWatcher = null;
        }

        _audio.Dispose();
        _events.Dispose();
        _hotkeys.Dispose();
        _saveGate.Dispose();
    }

    partial void OnSelectedSourceChanged(CaptureSourceInfo? value)
    {
        if (_refreshingSources || !_initialized || !IsBufferRunning || value is null)
        {
            return;
        }

        // Switching the source restarts the rolling file on the new target.
        _capture.Stop();
        StartBuffer();
    }

    private void EnsureForegroundWatcher()
    {
        if (_foregroundWatcher is not null || _foregroundWatchFailed)
        {
            return;
        }

        try
        {
            var watcher = new ForegroundWindowWatcher();
            watcher.ForegroundChanged += OnWatcherForegroundChanged;
            _foregroundWatcher = watcher;
            DetectionAvailable = true;
            Foreground = watcher.Current;
            RecomputeResolution();
        }
        catch (Exception error)
        {
            _foregroundWatchFailed = true;
            DetectionAvailable = false;
            _logger.Warn($"foreground detection unavailable: {error.Message}");
            RecomputeResolution();
        }
    }

    private void ReleaseForegroundWatch()
    {
        if (_foregroundWatches > 0)
        {
            _foregroundWatches--;
        }

        if (_foregroundWatches > 0 || _foregroundWatcher is null)
        {
            return;
        }

        _foregroundWatcher.ForegroundChanged -= OnWatcherForegroundChanged;
        _foregroundWatcher.Dispose();
        _foregroundWatcher = null;
        _foregroundWatchFailed = false;
        Foreground = null;
        RecomputeResolution();
    }

    private void OnWatcherForegroundChanged(ForegroundWindowInfo? info) => OnUi(() =>
    {
        if (_foregroundWatcher is null && _foregroundWatches == 0)
        {
            return; // stale callback queued before the view released the watcher
        }

        Foreground = info;
        RecomputeResolution();
        if (info is not null && !HasWindowSourceFor(info.ProcessName))
        {
            _ = RefreshSourcesAsync();
        }
    });

    private void OnSettingsChanged(AppSettings next) => OnUi(() =>
    {
        OnPropertyChanged(nameof(AutoDetectForeground));
        OnPropertyChanged(nameof(Mode));
        OnPropertyChanged(nameof(PreferredSourceId));
        OnPropertyChanged(nameof(HasPreferredSource));
        RecomputeResolution();
    });

    private void RecomputeResolution()
    {
        try
        {
            var settings = _settings.Current;
            Resolution = ResolveResolution(settings, Foreground);
            Presentation = CaptureSourcePresenter.Describe(
                Foreground,
                Resolution,
                CaptureModes.Parse(settings.Capture.CaptureMode),
                DetectionAvailable,
                settings.Capture.AutoDetectForeground,
                settings.Capture.PreferredSourceId,
                SelectedSource,
                Displays);
        }
        catch (Exception error)
        {
            _logger.Warn($"capture source presentation failed: {error.Message}");
            Resolution = null;
            Presentation = CaptureSourcePresenter.Describe(
                Foreground,
                null,
                CaptureMode.Auto,
                DetectionAvailable,
                fallbackSource: SelectedSource,
                displays: Displays);
        }
    }

    private CaptureResolution? ResolveResolution(AppSettings settings, ForegroundWindowInfo? foreground)
    {
        var capture = settings.Capture;
        var preferred = FindSource(capture.PreferredSourceId);

        if (!capture.AutoDetectForeground)
        {
            var fixedSource = preferred ?? SelectedSource;
            return fixedSource is null ? null : new CaptureResolution(fixedSource, "fixed source", false);
        }

        if (foreground is null)
        {
            return preferred is null ? null : new CaptureResolution(preferred, "manual selection", false);
        }

        return CaptureSourceCatalog.ResolveBestSource(
            foreground,
            CaptureModes.Parse(capture.CaptureMode),
            Sources.ToList(),
            Displays,
            capture.PreferredSourceId);
    }

    private CaptureSourceInfo? FindSource(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : Sources.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    private bool HasWindowSourceFor(string processName)
    {
        var wanted = NormalizeProcessName(processName);
        return Sources.Any(s =>
            s.Kind == CaptureSourceKind.Window &&
            string.Equals(NormalizeProcessName(s.ProcessName), wanted, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeProcessName(string? name)
    {
        var value = name?.Trim() ?? string.Empty;
        return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
    }

    private static ForegroundWindowInfo? ReadForegroundOnce()
    {
        try
        {
            using var probe = new ForegroundWindowWatcher();
            return probe.Current;
        }
        catch
        {
            return null;
        }
    }

    private sealed class ForegroundLease(CaptureCoordinator owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner.ReleaseForegroundWatch();
        }
    }

    private void OnBufferStateChanged(bool running) => OnUi(() =>
    {
        IsBufferRunning = running;
        CaptureStatus = running ? "Buffer ativo" : "Buffer parado";
        _state.IsBufferActive = running;
        _state.IsRecording = running;
    });

    /// <summary>Event game wins, then the captured process/window, then "Sem jogo".</summary>
    private string ResolveGameName(string? fromEvent)
    {
        if (!string.IsNullOrWhiteSpace(fromEvent))
        {
            return fromEvent.Trim();
        }

        var source = SelectedSource;
        if (!string.IsNullOrWhiteSpace(source?.ProcessName))
        {
            var process = source.ProcessName.Trim();
            if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                process = process[..^4];
            }

            if (process.Length > 0)
            {
                return process;
            }
        }

        return string.IsNullOrWhiteSpace(source?.Name) ? ClipMeta.UnnamedGame : source.Name.Trim();
    }

    /// <summary>Probes the saved file off the UI thread and fills capture metadata; failures are logged only.</summary>
    private async Task EnrichFromProbeAsync(ClipMeta meta)
    {
        if (!_ffmpeg.IsAvailable)
        {
            return;
        }

        try
        {
            var path = _clips.GetFilePath(meta.Id);
            if (path is null || !File.Exists(path))
            {
                return;
            }

            var info = await _ffmpeg.ProbeAsync(path).ConfigureAwait(false);
            _clips.Update(meta.Id, new ClipUpdate
            {
                DurationSec = info.Duration > TimeSpan.Zero ? info.Duration.TotalSeconds : null,
                Fps = info.Fps,
                Width = info.Width > 0 ? info.Width : null,
                Height = info.Height > 0 ? info.Height : null,
                VideoCodec = info.VideoCodec,
                AudioCodec = info.AudioCodec,
                BitrateKbps = info.BitrateKbps
            });
        }
        catch (Exception error)
        {
            _logger.Warn($"probe after save failed: {error.Message}");
        }
    }

    private void OnCaptureError(string message) => OnUi(() =>
        _notifications.Notify($"Captura: {message}", ToastKind.Error));

    private void OnAudioSample(AudioLevelSample sample)
    {
        OnUi(() => AudioLevel = Math.Clamp(sample.Rms * 3, 0, 1));
        if (AutoClipEnabled && _settings.Current.AutoClip.AudioSpike && _capture.IsRunning)
        {
            _detector.AddSample(sample.Rms, sample.Timestamp);
        }
    }

    private void OnHighlight(HighlightDetected highlight)
    {
        _logger.Info($"highlight: {highlight.Reason}");
        _ = SaveClipAsync(ClipTrigger.AutoAudio);
    }

    private void OnGameEvent(GameEvent gameEvent)
    {
        if (!AutoClipEnabled || !_settings.Current.AutoClip.EventApi)
        {
            return;
        }

        _ = SaveClipAsync(ClipTrigger.AutoEvent, gameEvent.Game, gameEvent.Type);
    }

    private void OnHotkeyPressed(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.SaveClip:
                _ = SaveClipAsync();
                break;
            case HotkeyAction.ToggleBuffer:
                OnUi(ToggleBuffer);
                break;
            case HotkeyAction.ToggleAutoClip:
                OnUi(ToggleAutoClip);
                break;
        }
    }

    private void RegisterHotkeys(HotkeySettings hotkeys)
    {
        RegisterHotkey(HotkeyAction.SaveClip, hotkeys.SaveClip);
        RegisterHotkey(HotkeyAction.ToggleBuffer, hotkeys.ToggleBuffer);
        RegisterHotkey(HotkeyAction.ToggleAutoClip, hotkeys.ToggleAutoClip);
    }

    private void RegisterHotkey(HotkeyAction action, string accelerator)
    {
        try
        {
            _hotkeys.Register(action, accelerator);
        }
        catch (Exception error)
        {
            _logger.Warn($"hotkey {accelerator} could not be registered: {error.Message}");
        }
    }

    private void TryStartEventServer()
    {
        try
        {
            _events.Start();
        }
        catch (Exception error)
        {
            _logger.Error("event API could not start", error);
            _notifications.Notify($"API de eventos indisponível na porta {_events.Port}: {error.Message}", ToastKind.Warning);
        }
    }

    /// <summary>WPF bindings and view model state must change on the UI thread.</summary>
    private static void OnUi(Action action) => UiThread.Run(action);
}
