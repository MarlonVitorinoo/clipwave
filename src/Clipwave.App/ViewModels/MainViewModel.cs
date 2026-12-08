using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Models;

namespace Clipwave.App.ViewModels;

public sealed record NavItem(string Title, Geometry Icon, object? ViewModel, bool Enabled = true);

public partial class MainViewModel : ObservableObject
{
    private readonly NavigationService _navigation;
    private readonly CaptureCoordinator _capture;
    private readonly DialogService _dialogs;
    private bool _syncingNav;

    public MainViewModel(
        NavigationService navigation,
        AppState state,
        NotificationService notifications,
        CaptureCoordinator capture,
        DialogService dialogs,
        HomeViewModel home,
        LibraryViewModel library,
        SettingsViewModel settings)
    {
        _navigation = navigation;
        _capture = capture;
        _dialogs = dialogs;
        State = state;
        Notifications = notifications;
        ClipsPath = Path.Combine(state.DataDirectory, "clips");

        NavItems = new ObservableCollection<NavItem>
        {
            new("Início", LoadIcon("IconHome"), home),
            new("Biblioteca", LoadIcon("IconLibrary"), library),
            new("Jogos", LoadIcon("IconGames"), null, Enabled: false),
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
    }

    public ObservableCollection<NavItem> NavItems { get; }

    public AppState State { get; }

    public NotificationService Notifications { get; }

    public string ClipsPath { get; }

    [ObservableProperty]
    private NavItem? _selectedNav;

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private string _currentPageTitle = "Início";

    partial void OnCurrentViewChanged(object? value) =>
        CurrentPageTitle = value switch
        {
            HomeViewModel => "Início",
            LibraryViewModel => "Biblioteca",
            SettingsViewModel => "Ajustes",
            OnboardingViewModel => "Boas-vindas",
            _ => "Clipwave"
        };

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
    private void OpenDataFolder() => _dialogs.RevealFolder(State.DataDirectory);

    [RelayCommand]
    private async Task SaveClip() => await _capture.SaveClipAsync(ClipTrigger.Manual);

    private static Geometry LoadIcon(string key) => (Geometry)Application.Current.FindResource(key);
}
