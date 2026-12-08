using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Capture;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public sealed class OnboardingStep
{
    public required int Number { get; init; }
    public required string Label { get; init; }
    public required bool IsDone { get; init; }
    public required bool IsActive { get; init; }
    public required bool HasConnector { get; init; }
}

public partial class OnboardingViewModel : ObservableObject
{
    private readonly HomeViewModel _home;
    private readonly NavigationService _navigation;
    private readonly ISettingsStore _settings;
    private readonly IStorageRelocationService _storage;
    private readonly StorageWorkflow _storageWorkflow;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly CaptureCoordinator _capture;

    public OnboardingViewModel(
        HomeViewModel home,
        NavigationService navigation,
        ISettingsStore settings,
        IStorageRelocationService storage,
        StorageWorkflow storageWorkflow,
        DialogService dialogs,
        NotificationService notifications,
        CaptureCoordinator capture)
    {
        _home = home;
        _navigation = navigation;
        _settings = settings;
        _storage = storage;
        _storageWorkflow = storageWorkflow;
        _dialogs = dialogs;
        _notifications = notifications;
        _capture = capture;

        FpsOptions = new[] { 30, 60, 120, 144 };
        SourceOptions = capture.Sources;
        SourceOptions.CollectionChanged += (_, _) =>
        {
            if (SelectedSource is null)
            {
                SelectedSource = _capture.SelectedSource ?? SourceOptions.FirstOrDefault();
            }
        };

        Start();
    }

    public int StepCount => 3;

    public IReadOnlyList<int> FpsOptions { get; }

    public ObservableCollection<CaptureSourceInfo> SourceOptions { get; }

    public ObservableCollection<OnboardingStep> Steps { get; } = new();

    public bool IsFirstStep => Step == 0;

    public bool IsLastStep => Step == StepCount - 1;

    public string StepLabel => $"Passo {Step + 1} de {StepCount}";

    public string NextLabel => IsLastStep ? "Começar agora" : "Continuar";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackCommand))]
    private int _step;

    [ObservableProperty]
    private CaptureSourceInfo? _selectedSource;

    [ObservableProperty]
    private int _selectedFps;

    [ObservableProperty]
    private int _bitrateMbps;

    [ObservableProperty]
    private bool _autoClipEnabled;

    [ObservableProperty]
    private string _clipsDirectory = "";

    [ObservableProperty]
    private string _storageUsage = "";

    [ObservableProperty]
    private bool _canChangeFolder;

    [ObservableProperty]
    private string _folderNote = "";

    public string BitrateLabel => $"{BitrateMbps} Mbps";

    partial void OnStepChanged(int value)
    {
        RebuildSteps();
        OnPropertyChanged(nameof(IsFirstStep));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(StepLabel));
        OnPropertyChanged(nameof(NextLabel));
    }

    partial void OnBitrateMbpsChanged(int value) => OnPropertyChanged(nameof(BitrateLabel));

    /// <summary>Resets the tour to step 1 and reloads the drafts from settings.</summary>
    public void Start()
    {
        var settings = _settings.Current;
        Step = 0;
        SelectedSource = _capture.SelectedSource ?? SourceOptions.FirstOrDefault();
        SelectedFps = settings.Capture.Fps;
        BitrateMbps = settings.Capture.BitrateMbps;
        AutoClipEnabled = settings.AutoClip.Enabled;
        ClipsDirectory = _storage.ClipsDirectory;
        CanChangeFolder = !_storageWorkflow.HasClips;
        FolderNote = CanChangeFolder
            ? "Escolha onde os clipes ficam. Dá para mudar depois em Ajustes."
            : "Sua biblioteca já tem clipes. Para mover a pasta com segurança, use Ajustes → Armazenamento.";
        RefreshStorageUsage();
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        if (Step > 0)
        {
            Step--;
        }
    }

    private bool CanGoBack() => Step > 0;

    [RelayCommand]
    private async Task Next()
    {
        if (IsLastStep)
        {
            await Finish();
        }
        else
        {
            Step++;
        }
    }

    [RelayCommand]
    private void Skip()
    {
        try
        {
            _settings.Patch(new { ui = new { onboardingDone = true } });
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível salvar: {error.Message}", ToastKind.Error);
            return;
        }

        Step = 0;
        _navigation.Navigate(_home);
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
        RefreshStorageUsage();
    }

    [RelayCommand]
    private void RefreshSources()
    {
        _capture.RefreshSources();
        SelectedSource = _capture.SelectedSource ?? SourceOptions.FirstOrDefault();
    }

    private async Task Finish()
    {
        try
        {
            if (!StorageRelocationService.IsSamePath(ClipsDirectory, _storage.ClipsDirectory))
            {
                await _storage.RelocateAsync(ClipsDirectory, moveExisting: true);
            }

            _settings.Patch(new
            {
                capture = new
                {
                    sourceId = SelectedSource?.Id ?? _settings.Current.Capture.SourceId ?? "",
                    sourceName = SelectedSource?.Name ?? _settings.Current.Capture.SourceName ?? "",
                    fps = SelectedFps,
                    bitrateMbps = BitrateMbps,
                    resolution = "native"
                },
                autoClip = new { enabled = AutoClipEnabled },
                ui = new { onboardingDone = true }
            });

            if (SelectedSource is not null)
            {
                _capture.SelectedSource = SelectedSource;
            }

            _capture.AutoClipEnabled = AutoClipEnabled;
            _notifications.Notify("Tudo pronto. Bom jogo!", ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível concluir: {error.Message}", ToastKind.Error);
            return;
        }

        Step = 0;
        _navigation.Navigate(_home);
    }

    private void RebuildSteps()
    {
        Steps.Clear();
        Steps.Add(new OnboardingStep
        {
            Number = 1, Label = "Boas-vindas", IsDone = Step > 0, IsActive = Step == 0, HasConnector = false
        });
        Steps.Add(new OnboardingStep
        {
            Number = 2, Label = "Pasta", IsDone = Step > 1, IsActive = Step == 1, HasConnector = true
        });
        Steps.Add(new OnboardingStep
        {
            Number = 3, Label = "Captura", IsDone = false, IsActive = Step == 2, HasConnector = true
        });
    }

    private void RefreshStorageUsage()
    {
        var size = HomeViewModel.FormatSize(_storage.GetDirectorySize(ClipsDirectory));
        var free = FreeSpace(ClipsDirectory);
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
