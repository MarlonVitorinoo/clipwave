using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using Clipwave.Core.Logging;
using Clipwave.Core.Storage;
using Clipwave.Core.Updates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Clipwave.App.Services;

public enum UpdatePhase
{
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Ready,
    Restarting,
    Failed
}

/// <summary>
/// UI state for the updater: check, download with progress, stage, countdown and restart.
/// The headless work lives in <see cref="UpdateService"/>; this class only owns the flow.
/// </summary>
public sealed partial class UpdateCoordinator : ObservableObject, IDisposable
{
    private readonly UpdateService _service;
    private readonly ISettingsStore _settings;
    private readonly DialogService _dialogs;
    private readonly CaptureCoordinator _capture;
    private readonly NotificationService _notifications;
    private readonly AppLogger _logger;
    private readonly UpdateVersion _currentVersion;

    private CancellationTokenSource? _downloadCts;
    private DispatcherTimer? _countdown;
    private string? _stagingDir;
    private bool _dismissed;

    public UpdateCoordinator(
        UpdateService service,
        ISettingsStore settings,
        DialogService dialogs,
        CaptureCoordinator capture,
        NotificationService notifications,
        AppLogger logger)
    {
        _service = service;
        _settings = settings;
        _dialogs = dialogs;
        _capture = capture;
        _notifications = notifications;
        _logger = logger;
        var assemblyVersion = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 2, 0);
        _currentVersion = UpdateVersion.FromAssemblyVersion(assemblyVersion);
    }

    public string CurrentVersionText => $"v{_currentVersion}";

    public UpdateService Service => _service;

    [ObservableProperty]
    private UpdatePhase _phase;

    [ObservableProperty]
    private UpdateCheck? _check;

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private string _progressLine = "";

    [ObservableProperty]
    private string _statusText = "Pronto para verificar atualizações.";

    [ObservableProperty]
    private string _errorMessage = "";

    [ObservableProperty]
    private string _errorDetail = "";

    [ObservableProperty]
    private int _restartCountdown;

    public bool IsBannerVisible =>
        !_dismissed && Check is not null &&
        Phase is UpdatePhase.Available or UpdatePhase.Downloading or UpdatePhase.Ready or UpdatePhase.Restarting or UpdatePhase.Failed;

    public bool IsAvailable => Phase == UpdatePhase.Available;
    public bool IsDownloading => Phase == UpdatePhase.Downloading;
    public bool IsReady => Phase == UpdatePhase.Ready;
    public bool IsRestarting => Phase == UpdatePhase.Restarting;
    public bool IsFailed => Phase == UpdatePhase.Failed;

    /// <summary>The package has no published hash: downloading needs an explicit yes.</summary>
    public bool NeedsUnverifiedConfirmation => Check is { IsNewer: true, HasVerifiedHash: false };

    public bool HasRelease => Check is not null;

    public bool HasErrorDetail => !string.IsNullOrEmpty(ErrorDetail);

    public string LatestVersionText => Check is null ? "" : $"v{Check.Release.Version}";

    public string VersionRangeText => Check is null ? CurrentVersionText : $"{CurrentVersionText} → v{Check.Release.Version}";

    public string BannerTitle => Phase switch
    {
        UpdatePhase.Downloading => "Baixando atualização…",
        UpdatePhase.Ready or UpdatePhase.Restarting => "Atualização pronta",
        UpdatePhase.Failed => "Falha na atualização",
        _ => "Atualização disponível"
    };

    public string CountdownText => RestartCountdown > 0
        ? $"Reiniciando em {RestartCountdown} s…"
        : "Reinício automático cancelado.";

    public bool IsCountingDown => RestartCountdown > 0;

    public string ReleaseName => Check?.Release.Name ?? "";

    public string ReleaseNotes => PlainNotes(Check?.Release.Notes);

    public string PackageSizeText => Check is { Asset.Size: > 0 } ? FormatBytes(Check.Asset.Size) : "";

    partial void OnPhaseChanged(UpdatePhase value)
    {
        foreach (var name in new[]
                 {
                     nameof(IsBannerVisible), nameof(IsAvailable), nameof(IsDownloading), nameof(IsReady),
                     nameof(IsRestarting), nameof(IsFailed), nameof(BannerTitle)
                 })
        {
            OnPropertyChanged(name);
        }
    }

    partial void OnCheckChanged(UpdateCheck? value)
    {
        foreach (var name in new[]
                 {
                     nameof(IsBannerVisible), nameof(NeedsUnverifiedConfirmation), nameof(HasRelease),
                     nameof(LatestVersionText), nameof(VersionRangeText), nameof(ReleaseName),
                     nameof(ReleaseNotes), nameof(PackageSizeText)
                 })
        {
            OnPropertyChanged(name);
        }
    }

    partial void OnRestartCountdownChanged(int value)
    {
        OnPropertyChanged(nameof(CountdownText));
        OnPropertyChanged(nameof(IsCountingDown));
    }

    /// <summary>Startup and manual check. Never throws: failures become status/error text.</summary>
    public async Task CheckAsync(bool manual)
    {
        if (Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Ready or UpdatePhase.Restarting)
        {
            return;
        }

        var updates = _settings.Current.Updates;
        if (!manual && !updates.AutoCheck)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(updates.FeedUrl))
        {
            if (manual)
            {
                StatusText = "Configure o endereço do feed para verificar atualizações.";
            }

            return;
        }

        Phase = UpdatePhase.Checking;
        StatusText = "Verificando atualizações…";
        ErrorMessage = "";
        ErrorDetail = "";
        _logger.Info($"checking for updates at {updates.FeedUrl} (current {_currentVersion})");
        try
        {
            var check = await _service.CheckAsync(updates.FeedUrl, _currentVersion);
            if (!check.IsNewer)
            {
                Check = null;
                Phase = UpdatePhase.UpToDate;
                StatusText = $"Você está na versão mais recente ({CurrentVersionText}).";
                return;
            }

            if (!manual && string.Equals(updates.SkippedVersion?.Trim(), check.Release.Version.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                Check = null;
                Phase = UpdatePhase.UpToDate;
                StatusText = $"v{check.Release.Version} ignorada por você.";
                return;
            }

            Check = check;
            _dismissed = false;
            Phase = UpdatePhase.Available;
            StatusText = $"Atualização disponível: v{check.Release.Version}.";
            _logger.Info($"update available: {check.Release.Version} (banner {IsBannerVisible})");
        }
        catch (UpdateException error)
        {
            _logger.Warn($"update check failed: {error.Message}");
            Fail(error.Message, error.ToString());
        }
        catch (Exception error)
        {
            _logger.Error("update check failed", error);
            Fail("Não foi possível verificar atualizações.", error.ToString());
        }
    }

    [RelayCommand]
    private Task CheckNow() => CheckAsync(manual: true);

    [RelayCommand]
    private async Task Download()
    {
        if (Check is null)
        {
            return;
        }

        if (!Check.HasVerifiedHash &&
            !_dialogs.Confirm(
                "O desenvolvedor não publicou um SHA-256 para este pacote, então a integridade não pode ser verificada. Baixar mesmo assim?",
                "Download sem verificação",
                danger: true))
        {
            return;
        }

        _downloadCts = new CancellationTokenSource();
        Phase = UpdatePhase.Downloading;
        ProgressPercent = 0;
        ProgressLine = "Preparando o download…";
        try
        {
            var zipPath = await _service.DownloadAsync(
                Check,
                new Progress<UpdateProgress>(OnProgress),
                _downloadCts.Token);
            _stagingDir = await Task.Run(() => _service.Stage(zipPath, Check.Release.Version));
            Phase = UpdatePhase.Ready;
            StatusText = "Download concluído. Reiniciando para aplicar…";
            StartCountdown();
        }
        catch (OperationCanceledException)
        {
            Phase = UpdatePhase.Available;
            StatusText = "Download cancelado.";
            ProgressPercent = 0;
            ProgressLine = "";
        }
        catch (UpdateException error)
        {
            Fail(error.Message, error.ToString());
        }
        catch (Exception error)
        {
            _logger.Error("update download failed", error);
            Fail("Não foi possível baixar a atualização.", error.ToString());
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    [RelayCommand]
    private void CancelDownload() => _downloadCts?.Cancel();

    /// <summary>"Depois": keeps the release in Settings but hides the banner.</summary>
    [RelayCommand]
    private void Dismiss()
    {
        _dismissed = true;
        OnPropertyChanged(nameof(IsBannerVisible));
    }

    [RelayCommand]
    private void SkipVersion()
    {
        if (Check is null)
        {
            return;
        }

        var version = Check.Release.Version.ToString();
        _settings.Patch(new { updates = new { skippedVersion = version } });
        _dismissed = true;
        OnPropertyChanged(nameof(IsBannerVisible));
        StatusText = $"v{version} não será mais sugerida nas verificações automáticas.";
    }

    [RelayCommand]
    private void CancelRestart()
    {
        StopCountdown();
        StatusText = "Atualização pronta. Reinicie quando quiser.";
    }

    [RelayCommand]
    private void RestartNow()
    {
        StopCountdown();
        if (_stagingDir is null)
        {
            return;
        }

        if (_capture.IsBufferRunning &&
            !_dialogs.Confirm(
                "O buffer está ativo. Reiniciar agora pode perder o clipe em andamento. Continuar?",
                "Reiniciar para atualizar",
                danger: true))
        {
            return;
        }

        var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        if (!UpdateApplier.IsDirectoryWritable(installDir))
        {
            Fail(
                "A pasta de instalação não permite escrita. Mova o Clipwave para uma pasta gravável e tente de novo.",
                installDir);
            return;
        }

        try
        {
            var script = Path.Combine(_service.UpdatesDirectory, UpdateApplier.ScriptFileName);
            var exeName = Path.GetFileName(Environment.ProcessPath) ?? "Clipwave.exe";
            UpdateApplier.WriteScript(
                script,
                UpdateApplier.GenerateApplyScript(installDir, _stagingDir, exeName, Environment.ProcessId));
            Phase = UpdatePhase.Restarting;
            StatusText = "Reiniciando…";
            UpdateApplier.StartApplyScript(script);
            Application.Current.Shutdown();
        }
        catch (Exception error)
        {
            _logger.Error("update apply failed", error);
            Fail("Não foi possível iniciar a atualização.", error.ToString());
        }
    }

    [RelayCommand]
    private void OpenReleaseNotes()
    {
        var url = Check?.Release.HtmlUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            _dialogs.OpenFile(url);
        }
        catch (Exception error)
        {
            _logger.Warn($"could not open release notes: {error.Message}");
            _notifications.Notify("Não foi possível abrir as notas da release.", ToastKind.Warning);
        }
    }

    [RelayCommand]
    private void CopyErrorDetail()
    {
        if (!_dialogs.CopyText(ErrorDetail))
        {
            _notifications.Notify("Não foi possível copiar para a área de transferência.", ToastKind.Warning);
        }
    }

    private void OnProgress(UpdateProgress progress)
    {
        ProgressPercent = progress.Percent;
        var parts = new List<string>
        {
            progress.TotalBytes is > 0
                ? $"{FormatBytes(progress.BytesReceived)} de {FormatBytes(progress.TotalBytes.Value)}"
                : FormatBytes(progress.BytesReceived)
        };
        if (progress.BytesPerSecond > 0)
        {
            parts.Add($"{FormatBytes((long)progress.BytesPerSecond)}/s");
        }

        if (progress.Eta is { } eta)
        {
            parts.Add($"restam {FormatEta(eta)}");
        }

        ProgressLine = string.Join(" · ", parts);
    }

    private void StartCountdown()
    {
        RestartCountdown = 3;
        _countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdown.Tick += (_, _) =>
        {
            RestartCountdown--;
            if (RestartCountdown <= 0)
            {
                StopCountdown();
                RestartNow();
            }
        };
        _countdown.Start();
    }

    private void StopCountdown()
    {
        _countdown?.Stop();
        _countdown = null;
        RestartCountdown = 0;
    }

    private void Fail(string message, string detail)
    {
        Phase = UpdatePhase.Failed;
        ErrorMessage = message;
        ErrorDetail = detail;
        StatusText = message;
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):0.0} GB",
        >= 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.0} MB",
        >= 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} B"
    };

    private static string FormatEta(TimeSpan eta) =>
        eta.TotalMinutes >= 1
            ? $"{(int)eta.TotalMinutes} min {eta.Seconds} s"
            : $"{Math.Max(1, (int)Math.Ceiling(eta.TotalSeconds))} s";

    /// <summary>Release notes are simple markdown; the banner shows one-line plain text.</summary>
    private static string PlainNotes(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return "Sem notas desta versão.";
        }

        var text = markdown.Replace("\r\n", "\n");
        text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)", "");
        text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
        text = Regex.Replace(text, @"[*_`#>~]+", "");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        text = text.Trim();
        return text.Length > 420 ? text[..420] + "…" : text;
    }

    public void Dispose()
    {
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = null;
        StopCountdown();
    }
}
