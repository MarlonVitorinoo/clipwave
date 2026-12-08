using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Clipwave.App.Services;

namespace Clipwave.App.ViewModels;

public sealed record NavItem(string Title, Geometry Icon, object ViewModel);

public partial class MainViewModel : ObservableObject
{
    private readonly NavigationService _navigation;

    public MainViewModel(
        NavigationService navigation,
        AppState state,
        NotificationService notifications,
        HomeViewModel home,
        LibraryViewModel library,
        SettingsViewModel settings)
    {
        _navigation = navigation;
        State = state;
        Notifications = notifications;

        NavItems = new ObservableCollection<NavItem>
        {
            new("Início", LoadIcon("IconHome"), home),
            new("Biblioteca", LoadIcon("IconLibrary"), library),
            new("Configurações", LoadIcon("IconSettings"), settings)
        };

        navigation.Navigated += viewModel => CurrentView = viewModel;
        SelectedNav = NavItems[0];
    }

    public ObservableCollection<NavItem> NavItems { get; }

    public AppState State { get; }

    public NotificationService Notifications { get; }

    [ObservableProperty]
    private NavItem? _selectedNav;

    [ObservableProperty]
    private object? _currentView;

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value is not null)
        {
            // Resolved through the service so cross-view navigation stays on one path.
            _navigation.Navigate(value.ViewModel);
        }
    }

    private static Geometry LoadIcon(string key) => (Geometry)Application.Current.FindResource(key);
}
