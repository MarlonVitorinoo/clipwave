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
    private readonly NavigationService _navigation;
    private readonly AppState _state;

    public HomeViewModel(
        IClipStore clips,
        DialogService dialogs,
        NavigationService navigation,
        AppState state,
        LibraryViewModel library,
        CaptureCoordinator capture)
    {
        _clips = clips;
        _dialogs = dialogs;
        _navigation = navigation;
        _state = state;
        Capture = capture;
        Library = library;

        _clips.Changed += () => UiThread.Run(Reload);
        _state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(AppState.IsRecording) or nameof(AppState.BufferSeconds))
            {
                OnPropertyChanged(nameof(IsRecording));
                OnPropertyChanged(nameof(BufferSeconds));
            }
        };
        capture.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(CaptureCoordinator.IsBufferRunning))
            {
                OnPropertyChanged(nameof(RecordLabel));
            }
        };

        Reload();
    }

    public LibraryViewModel Library { get; }

    public CaptureCoordinator Capture { get; }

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

    public string RecordLabel => Capture.IsBufferRunning ? "Parar buffer" : "Iniciar buffer";

    [RelayCommand]
    private void ToggleBuffer() => Capture.ToggleBuffer();

    [RelayCommand]
    private void ToggleAutoClip() => Capture.ToggleAutoClip();

    [RelayCommand]
    private async Task SaveClip() => await Capture.SaveClipAsync(ClipTrigger.Manual);

    [RelayCommand]
    private void RefreshSources() => Capture.RefreshSources();

    [RelayCommand]
    private void OpenLibrary() => _navigation.Navigate(Library);

    [RelayCommand]
    private void OpenDataFolder() => _dialogs.RevealFolder(_state.ClipsDirectory);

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
