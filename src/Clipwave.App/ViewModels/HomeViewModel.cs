using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Capture;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly IClipStore _clips;
    private readonly DialogService _dialogs;
    private readonly NavigationService _navigation;
    private readonly AppState _state;
    private bool _syncingSourceChoice;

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
            switch (args.PropertyName)
            {
                case nameof(CaptureCoordinator.IsBufferRunning):
                    OnPropertyChanged(nameof(RecordLabel));
                    break;
                case nameof(CaptureCoordinator.Mode):
                    OnPropertyChanged(nameof(SelectedCaptureMode));
                    break;
                case nameof(CaptureCoordinator.PreferredSourceId):
                    OnPropertyChanged(nameof(HasPreferredSource));
                    RebuildSourceChoices();
                    break;
                case nameof(CaptureCoordinator.Displays):
                    RebuildSourceChoices();
                    break;
            }
        };
        capture.Sources.CollectionChanged += (_, _) => RebuildSourceChoices();

        RebuildSourceChoices();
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

    public IReadOnlyList<CaptureModeOption> CaptureModeOptions => CaptureSourcePresenter.ModeOptions;

    public CaptureModeOption? SelectedCaptureMode
    {
        get => CaptureModeOptions.FirstOrDefault(option => option.Mode == Capture.Mode);
        set
        {
            if (value is null || value.Mode == Capture.Mode)
            {
                return;
            }

            Capture.Mode = value.Mode;
        }
    }

    public ObservableCollection<CaptureSourceChoice> SourceChoices { get; } = new();

    [ObservableProperty]
    private CaptureSourceChoice? _selectedSourceChoice;

    [ObservableProperty]
    private bool _isSourcePickerOpen;

    public bool HasPreferredSource => Capture.HasPreferredSource;

    public IDisposable WatchForeground() => Capture.WatchForeground();

    partial void OnSelectedSourceChoiceChanged(CaptureSourceChoice? value)
    {
        if (_syncingSourceChoice || value is null)
        {
            return;
        }

        Capture.PreferredSourceId = value.IsAutomatic ? null : value.Id;
    }

    private void RebuildSourceChoices()
    {
        var preferredId = Capture.PreferredSourceId;
        _syncingSourceChoice = true;
        try
        {
            SourceChoices.Clear();
            foreach (var choice in CaptureSourcePresenter.SourceChoices(Capture.Sources, Capture.Displays))
            {
                SourceChoices.Add(choice);
            }

            SelectedSourceChoice = SourceChoices.FirstOrDefault(
                choice => string.Equals(choice.Id, preferredId, StringComparison.OrdinalIgnoreCase)) ?? SourceChoices[0];
        }
        finally
        {
            _syncingSourceChoice = false;
        }
    }

    [RelayCommand]
    private void ToggleSourcePicker() => IsSourcePickerOpen = !IsSourcePickerOpen;

    [RelayCommand]
    private void ClearPreferredSource()
    {
        Capture.PreferredSourceId = null;
        IsSourcePickerOpen = false;
    }

    [RelayCommand]
    private void ToggleBuffer() => Capture.ToggleBuffer();

    [RelayCommand]
    private void ToggleAutoClip() => Capture.ToggleAutoClip();

    [RelayCommand]
    private async Task SaveClip() => await Capture.SaveClipAsync(ClipTrigger.Manual);

    [RelayCommand]
    private async Task RefreshSources() => await Capture.RefreshSourcesAsync();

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
