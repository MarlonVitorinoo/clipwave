using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public sealed record NavItem(string Title, Geometry Icon, object? ViewModel, bool Enabled = true);

public partial class MainViewModel : ObservableObject
{
    private readonly NavigationService _navigation;
    private readonly CaptureCoordinator _capture;
    private readonly DialogService _dialogs;
    private readonly IStorageRelocationService _storage;
    private readonly StorageWorkflow _storageWorkflow;
    private bool _syncingNav;
    private EditorViewModel? _editorTitleSource;

    public MainViewModel(
        NavigationService navigation,
        AppState state,
        NotificationService notifications,
        CaptureCoordinator capture,
        DialogService dialogs,
        HomeViewModel home,
        LibraryViewModel library,
        GamesViewModel games,
        EditorViewModel editor,
        SettingsViewModel settings,
        UpdateCoordinator updates,
        IStorageRelocationService storage,
        StorageWorkflow storageWorkflow)
    {
        _navigation = navigation;
        _capture = capture;
        _dialogs = dialogs;
        _storage = storage;
        _storageWorkflow = storageWorkflow;
        State = state;
        Notifications = notifications;
        Updates = updates;
        _clipsPath = storage.ClipsDirectory;
        _storageUsageLabel = UsageLabel();

        NavItems = new ObservableCollection<NavItem>
        {
            new("Início", LoadIcon("IconHome"), home),
            new("Biblioteca", LoadIcon("IconLibrary"), library),
            new("Editor", LoadIcon("IconEditor"), editor),
            new("Jogos", LoadIcon("IconGames"), games),
            new("Ajustes", LoadIcon("IconSettings"), settings)
        };

        navigation.Navigated += viewModel =>
        {
            CurrentView = viewModel;
            var match = NavItems.FirstOrDefault(item => ReferenceEquals(item.ViewModel, viewModel));
            if (match is not null && !ReferenceEquals(match, SelectedNav))
            {
                _syncingNav = true;
                SelectedNav = match;
                _syncingNav = false;
            }
        };
        SelectedNav = NavItems[0];

        state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AppState.ClipsDirectory))
            {
                RefreshStorage();
            }
        };
    }

    public ObservableCollection<NavItem> NavItems { get; }

    public AppState State { get; }

    public NotificationService Notifications { get; }

    public UpdateCoordinator Updates { get; }

    [ObservableProperty]
    private NavItem? _selectedNav;

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private string _currentPageTitle = "Início";

    [ObservableProperty]
    private string _clipsPath;

    [ObservableProperty]
    private string _storageUsageLabel;

    public bool IsOnboarding => CurrentView is OnboardingViewModel;

    partial void OnCurrentViewChanged(object? value)
    {
        CurrentPageTitle = value switch
        {
            HomeViewModel => "Início",
            LibraryViewModel => "Biblioteca",
            GamesViewModel => "Jogos",
            EditorViewModel => "Editor",
            SettingsViewModel => "Ajustes",
            OnboardingViewModel => "Boas-vindas",
            _ => "Clipwave"
        };

        // The editor owns the project name; the shell mirrors it (with the unsaved marker).
        if (_editorTitleSource is not null)
        {
            _editorTitleSource.PropertyChanged -= OnEditorTitleChanged;
            _editorTitleSource = null;
        }

        if (value is EditorViewModel editor)
        {
            _editorTitleSource = editor;
            editor.PropertyChanged += OnEditorTitleChanged;
            CurrentPageTitle = editor.ProjectTitle;
        }

        OnPropertyChanged(nameof(IsOnboarding));
    }

    private void OnEditorTitleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorViewModel.ProjectTitle) && sender is EditorViewModel editor)
        {
            CurrentPageTitle = editor.ProjectTitle;
        }
    }

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (_syncingNav)
        {
            return;
        }

        if (value is { Enabled: true, ViewModel: not null })
        {
            // Resolved through the service so cross-view navigation stays on one path.
            _navigation.Navigate(value.ViewModel);
        }
    }

    [RelayCommand]
    private void OpenDataFolder() => _dialogs.RevealFolder(ClipsPath);

    [RelayCommand]
    private async Task ChooseStorageFolder()
    {
        if (await _storageWorkflow.PickAndApplyAsync())
        {
            RefreshStorage();
        }
    }

    [RelayCommand]
    private async Task SaveClip() => await _capture.SaveClipAsync(ClipTrigger.Manual);

    private void RefreshStorage()
    {
        ClipsPath = _storage.ClipsDirectory;
        StorageUsageLabel = UsageLabel();
    }

    private string UsageLabel() => $"{HomeViewModel.FormatSize(_storage.GetDirectorySize(ClipsPath))} em clipes";

    private static Geometry LoadIcon(string key) => (Geometry)Application.Current.FindResource(key);
}
