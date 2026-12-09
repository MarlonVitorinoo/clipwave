using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Capture;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _settings;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly NavigationService _navigation;
    private readonly OnboardingViewModel _onboarding;
    private readonly IStorageRelocationService _storage;
    private readonly StorageWorkflow _storageWorkflow;
    private readonly CaptureCoordinator _capture;
    private readonly UpdateCoordinator _updates;
    private bool _isSaving;

    public SettingsViewModel(
        ISettingsStore settings,
        DialogService dialogs,
        NotificationService notifications,
        NavigationService navigation,
        OnboardingViewModel onboarding,
        IStorageRelocationService storage,
        StorageWorkflow storageWorkflow,
        CaptureCoordinator capture,
        UpdateCoordinator updates)
    {
        _settings = settings;
        _dialogs = dialogs;
        _notifications = notifications;
        _navigation = navigation;
        _onboarding = onboarding;
        _storage = storage;
        _storageWorkflow = storageWorkflow;
        _capture = capture;
        _updates = updates;

        FpsOptions = new[] { 30, 60, 120, 144 };
        CaptureModeOptions = CaptureSourcePresenter.ModeOptions;
        PreferredSourceOptions = new ObservableCollection<CaptureSourceChoice>();
        SourceOptions = capture.Sources;
        SourceOptions.CollectionChanged += (_, _) =>
        {
            if (SelectedSource is null)
            {
                SelectedSource = _capture.SelectedSource ?? SourceOptions.FirstOrDefault();
            }

            RebuildPreferredSourceOptions(SelectedPreferredSource?.Id);
        };
        capture.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CaptureCoordinator.Displays))
            {
                RebuildPreferredSourceOptions(SelectedPreferredSource?.Id);
            }
        };
        MicOptions = new ObservableCollection<AudioDeviceInfo> { new("", "Padrão do sistema") };
        foreach (var mic in AudioDeviceCatalog.ListMicrophones())
        {
            MicOptions.Add(mic);
        }

        Apply(settings.Current);
        settings.Changed += next =>
        {
            if (!_isSaving)
            {
                UiThread.Run(() => Apply(next));
            }
        };
    }

    public IReadOnlyList<int> FpsOptions { get; }

    public UpdateCoordinator Updates => _updates;

    public IReadOnlyList<CaptureModeOption> CaptureModeOptions { get; }

    public ObservableCollection<CaptureSourceInfo> SourceOptions { get; }

    public ObservableCollection<CaptureSourceChoice> PreferredSourceOptions { get; }

    public ObservableCollection<AudioDeviceInfo> MicOptions { get; }

    public string ResolutionNote =>
        "O motor captura na resolução nativa da fonte. 1080p, 1440p e 4K entram quando o encoder suportar.";

    public string EncoderInfo => "H.264 · GPU quando disponível";

    public string EncoderNote => "Fallback automático para software.";

    public string VersionLabel =>
        $"Clipwave {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.2.0"} · nativo Windows";

    public string BitrateLabel => $"{BitrateMbps} Mbps";

    public string BufferLabel => BufferSeconds >= 60
        ? $"{BufferSeconds / 60} min{(BufferSeconds % 60 > 0 ? $" {BufferSeconds % 60} s" : "")}"
        : $"{BufferSeconds} s";

    public string GameVolumeLabel => $"{GameVolume}%";

    public string MicVolumeLabel => $"{MicVolume}%";

    [ObservableProperty]
    private CaptureSourceInfo? _selectedSource;

    [ObservableProperty]
    private bool _autoDetectForeground;

    [ObservableProperty]
    private CaptureModeOption? _selectedCaptureMode;

    [ObservableProperty]
    private CaptureSourceChoice? _selectedPreferredSource;

    [ObservableProperty]
    private int _selectedFps;

    [ObservableProperty]
    private int _bitrateMbps;

    [ObservableProperty]
    private int _bufferSeconds;

    [ObservableProperty]
    private AudioDeviceInfo? _selectedMic;

    [ObservableProperty]
    private bool _micEnabled;

    [ObservableProperty]
    private bool _gameEnabled;

    [ObservableProperty]
    private int _gameVolume;

    [ObservableProperty]
    private int _micVolume;

    [ObservableProperty]
    private bool _autoClipEnabled;

    [ObservableProperty]
    private bool _audioSpikeEnabled;

    [ObservableProperty]
    private int _sensitivity;

    [ObservableProperty]
    private string _cooldownText = "20";

    [ObservableProperty]
    private bool _eventApiEnabled;

    [ObservableProperty]
    private string _eventApiPortText = "47100";

    [ObservableProperty]
    private string _eventApiToken = "";

    [ObservableProperty]
    private string _clipsDirectory = "";

    [ObservableProperty]
    private bool _moveExistingClips;

    [ObservableProperty]
    private string _storageUsage = "";

    [ObservableProperty]
    private string _saveHotkey = "F8";

    [ObservableProperty]
    private string _bufferHotkey = "F9";

    [ObservableProperty]
    private string _autoClipHotkey = "F10";

    [ObservableProperty]
    private string _hotkeyHint = "";

    [ObservableProperty]
    private bool _pendingRestart;

    [ObservableProperty]
    private bool _autoCheckUpdates = true;

    [ObservableProperty]
    private string _updateFeedUrl = "";

    partial void OnBitrateMbpsChanged(int value) => OnPropertyChanged(nameof(BitrateLabel));

    partial void OnBufferSecondsChanged(int value) => OnPropertyChanged(nameof(BufferLabel));

    partial void OnGameVolumeChanged(int value) => OnPropertyChanged(nameof(GameVolumeLabel));

    partial void OnMicVolumeChanged(int value) => OnPropertyChanged(nameof(MicVolumeLabel));

    partial void OnSaveHotkeyChanged(string value) => UpdateHotkeyHint();

    partial void OnBufferHotkeyChanged(string value) => UpdateHotkeyHint();

    partial void OnAutoClipHotkeyChanged(string value) => UpdateHotkeyHint();

    [RelayCommand]
    private async Task RefreshSources()
    {
        await _capture.RefreshSourcesAsync();
        SelectedSource = _capture.SelectedSource ?? SourceOptions.FirstOrDefault();
    }

    [RelayCommand]
    private void ChooseFolder()
    {
        var picked = _dialogs.PickFolder("Escolher pasta dos clipes");
        if (picked is null)
        {
            return;
        }

        var validation = _storage.ValidateTarget(picked);
        if (!validation.IsValid)
        {
            _dialogs.Alert(validation.Error ?? "Pasta inválida.", "Pasta dos clipes");
            return;
        }

        ClipsDirectory = validation.FullPath;
        RefreshStorageUsage(validation.FullPath);
    }

    [RelayCommand]
    private void OpenFolder() => _dialogs.RevealFolder(ClipsDirectory);

    [RelayCommand]
    private void GenerateToken() =>
        EventApiToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    [RelayCommand]
    private void ClearToken() => EventApiToken = "";

    [RelayCommand]
    private async Task CheckForUpdates()
    {
        var feed = UpdateFeedUrl?.Trim() ?? "";
        if (feed.Length == 0)
        {
            _notifications.Notify("Cole o endereço do feed de atualizações.", ToastKind.Warning);
            return;
        }

        if (!Uri.TryCreate(feed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            _notifications.Notify("Feed inválido: use uma URL http(s) completa.", ToastKind.Error);
            return;
        }

        try
        {
            // Checking right away saves what is on screen, so the URL typed here is the one used.
            _settings.Patch(new { updates = new { autoCheck = AutoCheckUpdates, feedUrl = feed } });
        }
        catch (ArgumentException error)
        {
            _notifications.Notify($"Não foi possível salvar: {error.Message}", ToastKind.Error);
            return;
        }

        await _updates.CheckAsync(manual: true);
    }

    [RelayCommand]
    private void Discard()
    {
        Apply(_settings.Current);
        _notifications.Notify("Alterações descartadas.", ToastKind.Info);
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        if (!_dialogs.Confirm(
                "Restaurar todos os ajustes para o padrão? A pasta atual dos clipes é mantida para não perder a biblioteca.",
                "Restaurar padrões"))
        {
            return;
        }

        var clipsDir = _settings.Current.Storage.ClipsDir;
        _settings.Reset();
        if (!string.IsNullOrWhiteSpace(clipsDir))
        {
            _settings.Patch(new { storage = new { clipsDir } });
        }

        Apply(_settings.Current);
        _notifications.Notify("Ajustes restaurados.", ToastKind.Info);
    }

    [RelayCommand]
    private void RestartNow() => StorageWorkflow.Restart();

    [RelayCommand]
    private void ShowOnboarding()
    {
        _onboarding.Start();
        _navigation.Navigate(_onboarding);
    }

    [RelayCommand]
    private async Task Save()
    {
        if (!TryBuildPatch(out var patch, out var error))
        {
            _notifications.Notify(error!, ToastKind.Error);
            return;
        }

        var before = _settings.Current;
        var targetFolder = ClipsDirectory;
        var moveExisting = MoveExistingClips;
        var storageChanged = !StorageRelocationService.IsSamePath(targetFolder, _storage.ClipsDirectory);
        var hotkeysChanged =
            !string.Equals(before.Hotkeys.SaveClip, SaveHotkey.Trim(), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(before.Hotkeys.ToggleBuffer, BufferHotkey.Trim(), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(before.Hotkeys.ToggleAutoClip, AutoClipHotkey.Trim(), StringComparison.OrdinalIgnoreCase);

        _isSaving = true;
        try
        {
            _settings.Patch(patch);
            if (SelectedSource is not null)
            {
                _capture.SelectedSource = SelectedSource;
            }

            _capture.AutoClipEnabled = AutoClipEnabled;
            _notifications.Notify("Configurações salvas.", ToastKind.Success);
        }
        catch (Exception exception)
        {
            _notifications.Notify($"Não foi possível salvar: {exception.Message}", ToastKind.Error);
            return;
        }
        finally
        {
            _isSaving = false;
        }

        if (storageChanged)
        {
            if (await _storageWorkflow.ApplyAsync(targetFolder, moveExisting, promptRestart: false))
            {
                PendingRestart = true;
                _storageWorkflow.PromptRestart();
            }
        }
        else if (hotkeysChanged)
        {
            PendingRestart = true;
            _storageWorkflow.PromptRestart();
        }

        Apply(_settings.Current);
    }

    private bool TryBuildPatch(out object patch, out string? error)
    {
        patch = new object();
        error = null;

        var hotkeys = new[]
        {
            ("Salvar clipe", SaveHotkey),
            ("Ligar/desligar buffer", BufferHotkey),
            ("Ligar/desligar auto-clip", AutoClipHotkey)
        };
        foreach (var (label, value) in hotkeys)
        {
            if (!HotkeyManager.TryParse(value?.Trim() ?? "", out _, out _))
            {
                error = $"Atalho inválido em “{label}”: use F8, Ctrl+Shift+S, Alt+F4…";
                return false;
            }
        }

        if (hotkeys.Select(h => h.Item2.Trim().ToUpperInvariant()).Distinct().Count() < hotkeys.Length)
        {
            error = "Dois atalhos usam a mesma tecla. Escolha teclas diferentes.";
            return false;
        }

        if (!int.TryParse(EventApiPortText.Trim(), out var port) || port is < 1024 or > 65535)
        {
            error = "A porta da API de eventos precisa estar entre 1024 e 65535.";
            return false;
        }

        if (!int.TryParse(CooldownText.Trim(), out var cooldown) || cooldown is < 0 or > 3600)
        {
            error = "O cooldown do auto-clip precisa estar entre 0 e 3600 segundos.";
            return false;
        }

        patch = new
        {
            capture = new
            {
                sourceId = SelectedSource?.Id ?? _settings.Current.Capture.SourceId ?? "",
                sourceName = SelectedSource?.Name ?? _settings.Current.Capture.SourceName ?? "",
                autoDetectForeground = AutoDetectForeground,
                captureMode = SelectedCaptureMode?.Mode switch
                {
                    CaptureMode.Window => "window",
                    CaptureMode.Display => "display",
                    _ => "auto"
                },
                preferredSourceId = SelectedPreferredSource?.Id ?? "",
                fps = SelectedFps,
                bitrateMbps = BitrateMbps,
                resolution = "native"
            },
            audio = new
            {
                micDeviceId = SelectedMic?.Id ?? "",
                micEnabled = MicEnabled,
                gameEnabled = GameEnabled,
                micVolume = MicVolume,
                gameVolume = GameVolume
            },
            replay = new { bufferSeconds = BufferSeconds },
            autoClip = new
            {
                enabled = AutoClipEnabled,
                audioSpike = AudioSpikeEnabled,
                sensitivity = Sensitivity,
                cooldownSec = cooldown
            },
            privacy = new { eventApiPort = port, eventApiToken = EventApiToken.Trim() },
            hotkeys = new
            {
                saveClip = SaveHotkey.Trim().ToUpperInvariant(),
                toggleBuffer = BufferHotkey.Trim().ToUpperInvariant(),
                toggleAutoClip = AutoClipHotkey.Trim().ToUpperInvariant()
            },
            updates = new
            {
                autoCheck = AutoCheckUpdates,
                feedUrl = UpdateFeedUrl.Trim(),
                channel = _settings.Current.Updates.Channel
            }
        };
        return true;
    }

    private void Apply(AppSettings settings)
    {
        SelectedSource = SourceOptions.FirstOrDefault(s => s.Id == settings.Capture.SourceId)
                          ?? _capture.SelectedSource
                          ?? SourceOptions.FirstOrDefault();
        AutoDetectForeground = settings.Capture.AutoDetectForeground;
        SelectedCaptureMode = CaptureModeOptions.FirstOrDefault(
            option => option.Mode == CaptureModes.Parse(settings.Capture.CaptureMode));
        RebuildPreferredSourceOptions(settings.Capture.PreferredSourceId);
        SelectedFps = settings.Capture.Fps;
        BitrateMbps = settings.Capture.BitrateMbps;
        BufferSeconds = settings.Replay.BufferSeconds;

        SelectedMic = MicOptions.FirstOrDefault(m => m.Id == (settings.Audio.MicDeviceId ?? "")) ?? MicOptions[0];
        MicEnabled = settings.Audio.MicEnabled;
        GameEnabled = settings.Audio.GameEnabled;
        GameVolume = settings.Audio.GameVolume;
        MicVolume = settings.Audio.MicVolume;

        AutoClipEnabled = settings.AutoClip.Enabled;
        AudioSpikeEnabled = settings.AutoClip.AudioSpike;
        Sensitivity = settings.AutoClip.Sensitivity;
        CooldownText = settings.AutoClip.CooldownSec.ToString();
        EventApiEnabled = settings.AutoClip.EventApi;
        EventApiPortText = settings.Privacy.EventApiPort.ToString();
        EventApiToken = settings.Privacy.EventApiToken ?? "";

        ClipsDirectory = _storage.ClipsDirectory;
        MoveExistingClips = false;

        SaveHotkey = settings.Hotkeys.SaveClip;
        BufferHotkey = settings.Hotkeys.ToggleBuffer;
        AutoClipHotkey = settings.Hotkeys.ToggleAutoClip;
        UpdateHotkeyHint();

        AutoCheckUpdates = settings.Updates.AutoCheck;
        UpdateFeedUrl = settings.Updates.FeedUrl;

        RefreshStorageUsage();
    }

    private void RebuildPreferredSourceOptions(string? preferredId)
    {
        PreferredSourceOptions.Clear();
        foreach (var choice in CaptureSourcePresenter.SourceChoices(SourceOptions, _capture.Displays))
        {
            PreferredSourceOptions.Add(choice);
        }

        SelectedPreferredSource = PreferredSourceOptions.FirstOrDefault(
            choice => string.Equals(choice.Id, preferredId, StringComparison.OrdinalIgnoreCase))
            ?? PreferredSourceOptions[0];
    }

    private void UpdateHotkeyHint()
    {
        HotkeyHint = "";
        foreach (var value in new[] { SaveHotkey, BufferHotkey, AutoClipHotkey })
        {
            if (!HotkeyManager.TryParse(value?.Trim() ?? "", out _, out _))
            {
                HotkeyHint = "Formato inválido. Use F8, Ctrl+Shift+S, Alt+F4…";
                return;
            }
        }

        if (new[] { SaveHotkey, BufferHotkey, AutoClipHotkey }
                .Select(v => v.Trim().ToUpperInvariant())
                .Distinct()
                .Count() < 3)
        {
            HotkeyHint = "Dois atalhos usam a mesma tecla.";
        }
    }

    private void RefreshStorageUsage(string? path = null)
    {
        var directory = path ?? _storage.ClipsDirectory;
        var size = HomeViewModel.FormatSize(_storage.GetDirectorySize(directory));
        var free = FreeSpace(directory);
        StorageUsage = free is null ? $"{size} em clipes" : $"{size} em clipes · {free} livres";
    }

    private static string? FreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            return root is null ? null : HomeViewModel.FormatSize(new DriveInfo(root).AvailableFreeSpace);
        }
        catch
        {
            return null;
        }
    }
}
