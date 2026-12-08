using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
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
    private readonly AppPaths _paths;

    public SettingsViewModel(
        ISettingsStore settings,
        DialogService dialogs,
        NotificationService notifications,
        NavigationService navigation,
        OnboardingViewModel onboarding,
        AppPaths paths)
    {
        _settings = settings;
        _dialogs = dialogs;
        _notifications = notifications;
        _navigation = navigation;
        _onboarding = onboarding;
        _paths = paths;

        FpsOptions = new[] { 30, 60, 120, 144 };
        Languages = new[] { "pt-BR", "en" };
        Apply(settings.Current);
    }

    public IReadOnlyList<int> FpsOptions { get; }

    public IReadOnlyList<string> Languages { get; }

    public string DataDirectory => _paths.Data;

    public string VersionLabel => $"Clipwave {typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0"} • nativo Windows";

    [ObservableProperty]
    private int _bufferSeconds;

    [ObservableProperty]
    private int _selectedFps;

    [ObservableProperty]
    private bool _eventApiEnabled;

    [ObservableProperty]
    private int _sensitivity;

    [ObservableProperty]
    private string _language = "pt-BR";

    [ObservableProperty]
    private bool _startMinimized;

    [RelayCommand]
    private void Save()
    {
        try
        {
            _settings.Patch(new
            {
                capture = new { fps = SelectedFps },
                replay = new { bufferSeconds = BufferSeconds },
                autoClip = new { eventApi = EventApiEnabled, sensitivity = Sensitivity },
                ui = new { language = Language, startMinimized = StartMinimized }
            });
            _notifications.Notify("Configurações salvas.", ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível salvar: {error.Message}", ToastKind.Error);
        }
    }

    [RelayCommand]
    private void Reset()
    {
        if (!_dialogs.Confirm("Restaurar todas as configurações padrão?"))
        {
            return;
        }

        Apply(_settings.Reset());
        _notifications.Notify("Configurações restauradas.", ToastKind.Info);
    }

    [RelayCommand]
    private void OpenDataFolder() => _dialogs.RevealFolder(DataDirectory);

    [RelayCommand]
    private void ShowOnboarding() => _navigation.Navigate(_onboarding);

    private void Apply(AppSettings settings)
    {
        BufferSeconds = settings.Replay.BufferSeconds;
        SelectedFps = settings.Capture.Fps;
        EventApiEnabled = settings.AutoClip.EventApi;
        Sensitivity = settings.AutoClip.Sensitivity;
        Language = settings.Ui.Language;
        StartMinimized = settings.Ui.StartMinimized;
    }
}
