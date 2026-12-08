using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly IClipStore _clips;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly NavigationService _navigation;
    private readonly AppState _state;

    public HomeViewModel(
        IClipStore clips,
        DialogService dialogs,
        NotificationService notifications,
        NavigationService navigation,
        AppState state,
        LibraryViewModel library)
    {
        _clips = clips;
        _dialogs = dialogs;
        _notifications = notifications;
        _navigation = navigation;
        _state = state;
        Library = library;

        _clips.Changed += Reload;
        _state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(AppState.IsRecording) or nameof(AppState.BufferSeconds))
            {
                OnPropertyChanged(nameof(IsRecording));
                OnPropertyChanged(nameof(BufferSeconds));
                OnPropertyChanged(nameof(RecordLabel));
            }
        };

        Reload();
    }

    public LibraryViewModel Library { get; }

    public ObservableCollection<ClipMeta> RecentClips { get; } = new();

    [ObservableProperty]
    private int _clipsCount;

    [ObservableProperty]
    private int _favoriteCount;

    [ObservableProperty]
    private string _totalSizeLabel = "0 MB";

    [ObservableProperty]
    private bool _hasClips;

    public bool IsRecording => _state.IsRecording;

    public int BufferSeconds => _state.BufferSeconds;

    public string RecordLabel => IsRecording ? "Parar gravação" : "Iniciar gravação";

    [RelayCommand]
    private void ToggleRecord()
    {
        _state.IsRecording = !_state.IsRecording;
        _notifications.Notify(
            _state.IsRecording
                ? "Gravação em modo demonstração - a captura nativa entra na próxima etapa."
                : "Gravação encerrada.",
            _state.IsRecording ? ToastKind.Warning : ToastKind.Info);
    }

    [RelayCommand]
    private void OpenLibrary() => _navigation.Navigate(Library);

    [RelayCommand]
    private void OpenDataFolder() => _dialogs.RevealFolder(_state.DataDirectory);

    private void Reload()
    {
        var stats = _clips.Stats();
        ClipsCount = stats.Total;
        FavoriteCount = stats.Favorites;
        TotalSizeLabel = FormatSize(stats.TotalBytes);
        HasClips = stats.Total > 0;

        RecentClips.Clear();
        foreach (var clip in _clips.List(new ClipFilter { PageSize = 6 }).Items)
        {
            RecentClips.Add(clip);
        }
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} B"
    };
}
