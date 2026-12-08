using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing;
using Clipwave.Core.Editing.Playback;
using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

/// <summary>
/// The editor workspace. Registered as a singleton, so the project, undo history,
/// playhead and selection survive navigating away and back (the view is rebuilt, the
/// state is not). Media paths inside a project are relative to the Clipwave data root;
/// files from outside it are imported into the workspace media folder on first use.
/// </summary>
public partial class EditorViewModel : ObservableObject
{
    public const string Untitled = "Projeto sem nome";

    private static readonly string[] VideoExtensions = { ".mp4", ".mkv", ".webm", ".mov" };

    private readonly IClipStore _clips;
    private readonly IFfmpegTool _ffmpeg;
    private readonly RenderService _render;
    private readonly MediaPlaybackService _playback;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly AppPaths _paths;
    private readonly DispatcherTimer _autosave;
    private readonly DispatcherTimer _historyDebounce;
    private readonly List<MediaBinItemViewModel> _allMedia = new();
    private readonly Dictionary<string, double> _sourceDurations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _imported = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource> _thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _selectedIds = new(StringComparer.Ordinal);
    private string? _primaryId;
    private string? _selectedTrackId;
    private string? _lastPreviewItemId;
    private CancellationTokenSource? _previewCts;
    private TimelineTrackViewModel? _trackSubscribed;
    private bool _syncingProperties;

    private ClipProject _project;
    private ProjectHistory _history;
    private string? _projectPath;
    private bool _loading;

    public EditorViewModel(
        IClipStore clips,
        IFfmpegTool ffmpeg,
        RenderService render,
        MediaPlaybackService playback,
        DialogService dialogs,
        NotificationService notifications,
        AppPaths paths)
    {
        _clips = clips;
        _ffmpeg = ffmpeg;
        _render = render;
        _playback = playback;
        _dialogs = dialogs;
        _notifications = notifications;
        _paths = paths;

        _project = NewProjectDocument();
        _history = new ProjectHistory(_project);

        _autosave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _autosave.Tick += (_, _) =>
        {
            _autosave.Stop();
            Autosave();
        };

        // Slider/text edits apply live; the undo snapshot is taken once the value settles.
        _historyDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _historyDebounce.Tick += (_, _) => FlushPendingHistory();

        _render.RenderProgress += OnRenderProgress;

        _clips.Changed += OnClipsChanged;
        ReloadLibraryMedia();
        LoadProject(_project, null);
    }

    /// <summary>Asks the preview to jump to a source position (seconds).</summary>
    public event Action<double>? PreviewSeekRequested;

    public ObservableCollection<TimelineTrackViewModel> Tracks { get; } = new();

    public ObservableCollection<MediaBinItemViewModel> MediaItems { get; } = new();

    public ObservableCollection<TimelineTickViewModel> Ticks { get; } = new();

    public IReadOnlyList<string> TrackKindOptions { get; } = new[] { "Áudio", "Vídeo", "Texto" };

    // ---- project identity ----
    [ObservableProperty] private string _projectName = Untitled;
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private string _autosaveLabel = "";
    [ObservableProperty] private int _projectWidth = 1920;
    [ObservableProperty] private int _projectHeight = 1080;
    [ObservableProperty] private int _projectFps = 60;
    [ObservableProperty] private string _projectDurationLabel = "00:00.000";

    // ---- layout ----
    [ObservableProperty] private double _pixelsPerSecond = 40;
    [ObservableProperty] private double _timelineWidth = 900;
    [ObservableProperty] private double _timelineViewportWidth = 900;
    [ObservableProperty] private double _playheadSeconds;
    [ObservableProperty] private double _playheadLeft;

    // ---- selection ----
    [ObservableProperty] private TimelineItemViewModel? _selectedItem;
    [ObservableProperty] private TimelineTrackViewModel? _selectedTrack;
    [ObservableProperty] private string _trimStartText = "";
    [ObservableProperty] private string _trimEndText = "";
    [ObservableProperty] private string _trimDurationText = "";

    // ---- media bin ----
    [ObservableProperty] private string _searchText = "";

    // ---- preview ----
    [ObservableProperty] private Uri? _previewUri;
    [ObservableProperty] private string _previewTitle = "Nenhum item selecionado";
    [ObservableProperty] private double _previewInSeconds;
    [ObservableProperty] private double _previewOutSeconds;
    [ObservableProperty] private bool _isPreparingPreview;
    [ObservableProperty] private string _previewStatus = "";

    // ---- tracks ----
    [ObservableProperty] private string _newTrackKind = "Áudio";

    public string ProjectTitle => IsDirty ? $"{ProjectName} • não salvo" : ProjectName;

    public string ResolutionLabel => $"{ProjectWidth} × {ProjectHeight} · {ProjectFps} fps";

    public string ZoomLabel => $"{PixelsPerSecond:0} px/s";

    public string PlayheadLabel => TimelineLayout.FormatTimecode(PlayheadSeconds);

    public bool HasSelection => SelectedItem is not null;

    public bool HasTimelineItems { get; private set; }

    public bool HasMedia { get; private set; }

    public bool HasPreview => PreviewUri is not null;

    public string SelectionTitle => SelectedItem is null
        ? "Nenhum item selecionado"
        : _selectedIds.Count > 1
            ? $"{_selectedIds.Count} itens · {SelectedItem.Title}"
            : SelectedItem.Title;

    partial void OnProjectNameChanged(string value)
    {
        OnPropertyChanged(nameof(ProjectTitle));
        if (!_loading)
        {
            _project.Name = string.IsNullOrWhiteSpace(value) ? Untitled : value.Trim();
            MarkDirty();
        }
    }

    partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(ProjectTitle));

    partial void OnProjectWidthChanged(int value)
    {
        OnPropertyChanged(nameof(ResolutionLabel));
        if (!_loading)
        {
            _project.Width = Math.Max(16, value);
            MarkDirty();
        }
    }

    partial void OnProjectHeightChanged(int value)
    {
        OnPropertyChanged(nameof(ResolutionLabel));
        if (!_loading)
        {
            _project.Height = Math.Max(16, value);
            MarkDirty();
        }
    }

    partial void OnProjectFpsChanged(int value)
    {
        OnPropertyChanged(nameof(ResolutionLabel));
        if (!_loading)
        {
            _project.Fps = Math.Clamp(value, 1, 240);
            MarkDirty();
        }
    }

    partial void OnPixelsPerSecondChanged(double value)
    {
        OnPropertyChanged(nameof(ZoomLabel));
        RebuildLayout();
    }

    partial void OnPlayheadSecondsChanged(double value)
    {
        PlayheadLeft = TimelineLayout.TimeToPixels(value, PixelsPerSecond);
        OnPropertyChanged(nameof(PlayheadLabel));
    }

    partial void OnSearchTextChanged(string value) => RefreshMediaBin();

    partial void OnPreviewUriChanged(Uri? value) => OnPropertyChanged(nameof(HasPreview));

    partial void OnSelectedItemChanged(TimelineItemViewModel? value)
    {
        if (value is not null && SelectedTrack is not null)
        {
            SelectedTrack = null;
        }

        foreach (var item in Tracks.SelectMany(track => track.Items))
        {
            item.IsSelected = _selectedIds.Contains(item.Model.Id);
        }

        if (value is null)
        {
            CancelPreviewPreparation();
            PreviewUri = null;
            PreviewStatus = "";
            PreviewTitle = "Nenhum item selecionado";
            PreviewInSeconds = 0;
            PreviewOutSeconds = 0;
            TrimStartText = "";
            TrimEndText = "";
            TrimDurationText = "";
        }
        else
        {
            var item = value.Model;
            PreviewTitle = value.Title;
            PreviewInSeconds = item.SourceIn;
            PreviewOutSeconds = item.SourceOut;
            TrimStartText = TimelineLayout.FormatTimecode(item.SourceIn);
            TrimEndText = TimelineLayout.FormatTimecode(item.SourceOut);
            UpdateTrimDuration();
            _ = PreparePreviewAsync(item);
            if (_lastPreviewItemId != item.Id)
            {
                _lastPreviewItemId = item.Id;
                PreviewSeekRequested?.Invoke(item.SourceIn);
            }
        }

        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionTitle));
        OnPropertyChanged(nameof(HasPanelSelection));
        SyncProperties();
        NotifySelectionCommands();
    }

    /// <summary>Selects a track (header click); the item selection is cleared.</summary>
    public void SelectTrack(TimelineTrackViewModel? track)
    {
        if (track is null)
        {
            return;
        }

        _selectedIds.Clear();
        _primaryId = null;
        SelectedItem = null;
        SelectedTrack = track;
    }

    partial void OnSelectedTrackChanged(TimelineTrackViewModel? value)
    {
        if (_trackSubscribed is not null)
        {
            _trackSubscribed.PropertyChanged -= OnSelectedTrackPropertyChanged;
        }

        _trackSubscribed = value;
        if (value is not null)
        {
            value.PropertyChanged += OnSelectedTrackPropertyChanged;
        }

        _selectedTrackId = value?.Model.Id;
        OnPropertyChanged(nameof(HasTrackSelection));
        OnPropertyChanged(nameof(HasPanelSelection));
        OnPropertyChanged(nameof(HasTrackAudioRole));
        SyncProperties();
    }

    private void OnSelectedTrackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncingProperties)
        {
            return;
        }

        MarkDirty();
        QueueHistory();
    }

    /// <summary>Selects one item; additive (Ctrl+click) toggles it in the current set.</summary>
    public void SelectItem(TimelineItemViewModel? item, bool additive = false)
    {
        if (item is null)
        {
            _selectedIds.Clear();
            _primaryId = null;
            SelectedItem = null;
            return;
        }

        if (additive)
        {
            if (!_selectedIds.Remove(item.Model.Id))
            {
                _selectedIds.Add(item.Model.Id);
            }
        }
        else
        {
            _selectedIds.Clear();
            _selectedIds.Add(item.Model.Id);
        }

        _primaryId = _selectedIds.Contains(item.Model.Id) ? item.Model.Id : _selectedIds.FirstOrDefault();
        SelectedItem = Tracks.SelectMany(track => track.Items)
            .FirstOrDefault(candidate => candidate.Model.Id == _primaryId);
    }

    // ===================== project lifecycle =====================

    [RelayCommand]
    private void NewProject()
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        _autosave.Stop();
        LoadProject(NewProjectDocument(), null);
    }

    [RelayCommand]
    private void OpenProject()
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        var path = _dialogs.PickOpenFile(
            "Abrir projeto",
            "Projeto Clipwave (*.cwproj)|*.cwproj|Todos os arquivos|*.*",
            _paths.Projects);
        if (path is null)
        {
            return;
        }

        try
        {
            var project = ClipProjectJson.Load(path);
            _autosave.Stop();
            LoadProject(project, path);
            _notifications.Notify($"Projeto aberto: {project.Name}", ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível abrir o projeto: {error.Message}", ToastKind.Error);
        }
    }

    [RelayCommand]
    private void SaveProject()
    {
        if (_projectPath is null)
        {
            SaveProjectAs();
            return;
        }

        SaveTo(_projectPath);
    }

    [RelayCommand]
    private void SaveProjectAs()
    {
        var path = _dialogs.PickSaveFile(
            "Salvar projeto",
            $"{SafeFileName(ProjectName)}{ClipProjectJson.Extension}",
            "Projeto Clipwave (*.cwproj)|*.cwproj",
            _paths.Projects);
        if (path is null)
        {
            return;
        }

        if (!path.EndsWith(ClipProjectJson.Extension, StringComparison.OrdinalIgnoreCase))
        {
            path += ClipProjectJson.Extension;
        }

        SaveTo(path);
    }

    private void SaveTo(string path)
    {
        try
        {
            SyncProjectFields();
            ClipProjectJson.Save(_project, path);
            _projectPath = path;
            _autosave.Stop();
            AutosaveLabel = "";
            IsDirty = false;
            _notifications.Notify("Projeto salvo.", ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível salvar: {error.Message}", ToastKind.Error);
        }
    }

    private bool ConfirmDiscard() =>
        !IsDirty || _dialogs.Confirm("Descartar as alterações não salvas do projeto atual?", "Novo projeto", danger: true);

    private void LoadProject(ClipProject project, string? path)
    {
        _project = project;
        _projectPath = path;
        _history = new ProjectHistory(project);
        _loading = true;
        ProjectName = project.Name;
        ProjectWidth = project.Width;
        ProjectHeight = project.Height;
        ProjectFps = project.Fps;
        _loading = false;
        PlayheadSeconds = 0;
        IsDirty = false;
        AutosaveLabel = "";
        _selectedIds.Clear();
        _primaryId = null;
        _selectedTrackId = null;
        RebuildTracks();
        SelectedItem = null;
        SelectedTrack = null;
        RebuildLayout();
    }

    private void SyncProjectFields()
    {
        _project.Name = string.IsNullOrWhiteSpace(ProjectName) ? Untitled : ProjectName.Trim();
        _project.Width = ProjectWidth;
        _project.Height = ProjectHeight;
        _project.Fps = ProjectFps;
    }

    private void MarkDirty()
    {
        IsDirty = true;
        _autosave.Stop();
        _autosave.Start();
    }

    private void Autosave()
    {
        if (!IsDirty)
        {
            return;
        }

        var path = Path.Combine(_paths.Projects, $"autosave-{_project.Id}{ClipProjectJson.Extension}");
        if (ClipProjectJson.TryAutosave(_project, path, out var error))
        {
            AutosaveLabel = $"Autosave {DateTime.Now:HH:mm:ss}";
        }
        else
        {
            AutosaveLabel = "Autosave falhou";
            _notifications.Notify($"Autosave falhou: {error}", ToastKind.Warning);
        }
    }

    // ===================== undo / redo =====================

    private bool HasUndo() => _history.CanUndo;

    private bool HasRedo() => _history.CanRedo;

    [RelayCommand(CanExecute = nameof(HasUndo))]
    private void Undo() => ApplyHistory(_history.Undo);

    [RelayCommand(CanExecute = nameof(HasRedo))]
    private void Redo() => ApplyHistory(_history.Redo);

    private void ApplyHistory(Func<ClipProject> step)
    {
        FlushPendingHistory();
        try
        {
            _project = step();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        var selectedId = SelectedItem?.Model.Id;
        RefreshFromProject(selectedId);
        MarkDirty();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    // ===================== tracks =====================

    [RelayCommand]
    private void AddTrack()
    {
        var kind = NewTrackKind switch
        {
            "Vídeo" => TrackKind.Video,
            "Texto" => TrackKind.Text,
            _ => TrackKind.Audio
        };
        var count = _project.Tracks.Count(track => track.Kind == kind) + 1;
        var track = new TimelineTrack
        {
            Kind = kind,
            Name = kind switch
            {
                TrackKind.Video => $"Vídeo {count}",
                TrackKind.Text => $"Texto {count}",
                _ => $"Áudio {count}"
            },
            AudioRole = kind == TrackKind.Audio ? AudioTrackRole.Other : AudioTrackRole.None
        };

        Commit(() => _project.Tracks.Add(track));
    }

    [RelayCommand]
    private void RemoveTrack(TimelineTrackViewModel? track)
    {
        track ??= SelectedItem?.Track;
        if (track is null)
        {
            return;
        }

        if (!track.CanRemove)
        {
            _notifications.Notify("A trilha de vídeo principal não pode ser removida.", ToastKind.Warning);
            return;
        }

        if (track.Items.Count > 0 &&
            !_dialogs.Confirm($"Remover a trilha \"{track.Name}\" e seus {track.Items.Count} itens?", "Remover trilha", danger: true))
        {
            return;
        }

        Commit(() => _project.Tracks.Remove(track.Model));
    }

    [RelayCommand]
    private void ToggleTrackMute(TimelineTrackViewModel? track)
    {
        if (track is null)
        {
            return;
        }

        track.Muted = !track.Muted;
        MarkDirty();
        QueueHistory();
    }

    [RelayCommand]
    private void ToggleTrackLock(TimelineTrackViewModel? track)
    {
        if (track is null)
        {
            return;
        }

        track.Locked = !track.Locked;
        MarkDirty();
        QueueHistory();
    }

    /// <summary>Zoom that makes the whole project (plus a second of margin) fit the visible timeline.</summary>
    [RelayCommand]
    private void FitTimeline()
    {
        var duration = Math.Max(1, _project.Duration + 1);
        PixelsPerSecond = Math.Clamp(
            (TimelineViewportWidth - 24) / duration,
            TimelineLayout.MinPixelsPerSecond,
            TimelineLayout.MaxPixelsPerSecond);
    }

    // ===================== media bin =====================

    [RelayCommand]
    private async Task ImportMediaAsync()
    {
        var path = _dialogs.PickOpenFile(
            "Adicionar arquivo",
            "Vídeos|*.mp4;*.mkv;*.webm;*.mov|Todos os arquivos|*.*",
            _paths.Media);
        if (path is null)
        {
            return;
        }

        if (!VideoExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
        {
            _notifications.Notify("Formato não suportado. Use mp4, mkv, webm ou mov.", ToastKind.Warning);
            return;
        }

        try
        {
            var absolute = Path.GetFullPath(path);
            var relative = await EnsureProjectMediaAsync(absolute);
            if (relative is null)
            {
                return;
            }

            var duration = await ProbeAsync(absolute);
            var item = new MediaBinItemViewModel(
                absolute,
                relative,
                Path.GetFileNameWithoutExtension(absolute),
                "Importado",
                duration,
                fromLibrary: false);
            _allMedia.Insert(0, item);
            RefreshMediaBin();
            _notifications.Notify($"Arquivo adicionado: {item.Title}", ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível adicionar o arquivo: {error.Message}", ToastKind.Error);
        }
    }

    [RelayCommand]
    private async Task AddMediaToTimelineAsync(MediaBinItemViewModel? media)
    {
        media ??= MediaItems.FirstOrDefault();
        if (media is null)
        {
            return;
        }

        var track = Tracks.FirstOrDefault(candidate => candidate.Model.Kind == TrackKind.Video);
        if (track is null)
        {
            _notifications.Notify("O projeto não tem trilha de vídeo.", ToastKind.Warning);
            return;
        }

        if (track.Model.Locked)
        {
            _notifications.Notify("A trilha de vídeo está travada.", ToastKind.Warning);
            return;
        }

        var relative = await EnsureProjectMediaAsync(media.AbsolutePath);
        var duration = await EnsureDurationAsync(media);
        if (relative is null || duration <= 0)
        {
            return;
        }

        var start = TimelineLayout.End(track.Model.Items);
        var item = new TimelineItem
        {
            SourcePath = relative,
            SourceIn = 0,
            SourceOut = duration,
            TimelineStart = start
        };

        PlayheadSeconds = start;
        if (Commit(() => track.Model.Items.Add(item), item.Id))
        {
            _notifications.Notify($"\"{media.Title}\" adicionado à linha do tempo.", ToastKind.Success);
        }
    }

    [RelayCommand]
    private async Task AddMediaAudioToTimelineAsync(MediaBinItemViewModel? media)
    {
        media ??= MediaItems.FirstOrDefault();
        if (media is null)
        {
            return;
        }

        var track = Tracks.FirstOrDefault(candidate =>
                        candidate.Model.Kind == TrackKind.Audio && candidate.Model.AudioRole == AudioTrackRole.Game)
                    ?? Tracks.FirstOrDefault(candidate => candidate.Model.Kind == TrackKind.Audio);
        if (track is null)
        {
            _notifications.Notify("Adicione uma trilha de áudio antes.", ToastKind.Warning);
            return;
        }

        if (track.Model.Locked)
        {
            _notifications.Notify("A trilha de áudio está travada.", ToastKind.Warning);
            return;
        }

        var relative = await EnsureProjectMediaAsync(media.AbsolutePath);
        var duration = await EnsureDurationAsync(media);
        if (relative is null || duration <= 0)
        {
            return;
        }

        var start = TimelineLayout.End(track.Model.Items);
        var item = new TimelineItem
        {
            SourcePath = relative,
            SourceIn = 0,
            SourceOut = duration,
            TimelineStart = start
        };

        if (Commit(() => track.Model.Items.Add(item), item.Id))
        {
            _notifications.Notify($"Áudio de \"{media.Title}\" adicionado.", ToastKind.Success);
        }
    }

    private void OnClipsChanged() => UiThread.Run(ReloadLibraryMedia);

    private void ReloadLibraryMedia()
    {
        var imported = _allMedia.Where(media => !media.FromLibrary).ToList();
        _allMedia.Clear();

        foreach (var clip in _clips.List(new ClipFilter { PageSize = ClipStore.MaxClipPageSize }).Items)
        {
            var absolute = _clips.GetFilePath(clip.Id);
            if (absolute is null || !File.Exists(absolute))
            {
                continue;
            }

            if (clip.DurationSec is { } duration)
            {
                _sourceDurations[absolute] = duration;
            }

            var relative = Path.GetRelativePath(_paths.Data, absolute).Replace('\\', '/');
            var thumbnail = string.IsNullOrEmpty(clip.ThumbnailFile)
                ? null
                : ClipItemViewModel.LoadImage(Path.Combine(_paths.Thumbnails, clip.ThumbnailFile), 160);
            if (thumbnail is not null)
            {
                _thumbnails[relative] = thumbnail;
            }

            _allMedia.Add(new MediaBinItemViewModel(
                absolute,
                relative,
                clip.Title,
                clip.Game,
                clip.DurationSec ?? 0,
                fromLibrary: true)
            {
                Thumbnail = thumbnail
            });
        }

        _allMedia.AddRange(imported);
        RefreshMediaBin();
    }

    private void RefreshMediaBin()
    {
        var needle = SearchText.Trim();
        MediaItems.Clear();
        foreach (var media in _allMedia)
        {
            if (needle.Length == 0 || media.Matches(needle))
            {
                MediaItems.Add(media);
            }
        }

        HasMedia = MediaItems.Count > 0;
        OnPropertyChanged(nameof(HasMedia));
    }

    private async Task<double> EnsureDurationAsync(MediaBinItemViewModel media)
    {
        if (media.DurationSeconds > 0)
        {
            return media.DurationSeconds;
        }

        var duration = await ProbeAsync(media.AbsolutePath);
        media.DurationSeconds = duration;
        return duration;
    }

    private async Task<double> ProbeAsync(string path)
    {
        if (_sourceDurations.TryGetValue(path, out var known))
        {
            return known;
        }

        if (!_ffmpeg.IsAvailable || !File.Exists(path))
        {
            return 0;
        }

        try
        {
            var info = await _ffmpeg.ProbeAsync(path);
            var duration = info.Duration.TotalSeconds;
            if (duration > 0)
            {
                _sourceDurations[path] = duration;
            }

            return duration;
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível ler a duração: {error.Message}", ToastKind.Warning);
            return 0;
        }
    }

    /// <summary>Returns a project-safe path relative to the data root, importing the file when it lives outside it.</summary>
    private async Task<string?> EnsureProjectMediaAsync(string absolutePath)
    {
        var absolute = Path.GetFullPath(absolutePath);
        var relative = Path.GetRelativePath(_paths.Data, absolute).Replace('\\', '/');
        if (ProjectPaths.IsSafeRelative(relative))
        {
            return relative;
        }

        if (_imported.TryGetValue(absolute, out var known) &&
            File.Exists(Path.Combine(_paths.Data, known)))
        {
            return known;
        }

        try
        {
            Directory.CreateDirectory(_paths.Media);
            var target = UniqueFile(_paths.Media, Path.GetFileName(absolute));
            await Task.Run(() => File.Copy(absolute, target));
            var imported = Path.GetRelativePath(_paths.Data, target).Replace('\\', '/');
            _imported[absolute] = imported;
            return imported;
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível importar a mídia: {error.Message}", ToastKind.Error);
            return null;
        }
    }

    private string? ResolveMedia(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        var candidate = Path.Combine(_paths.Data, relative.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(candidate))
        {
            return candidate;
        }

        if (_projectPath is not null)
        {
            var near = Path.Combine(Path.GetDirectoryName(_projectPath)!, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(near))
            {
                return near;
            }
        }

        return candidate;
    }

    // ===================== selection / item actions =====================

    private bool CanEditSelection() => SelectedItem is not null;

    private bool IsLocked(TimelineItemViewModel selected)
    {
        if (!selected.Track.Model.Locked)
        {
            return false;
        }

        _notifications.Notify("A trilha está travada. Destrave para editar.", ToastKind.Warning);
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void RemoveSelected()
    {
        var targets = Tracks.SelectMany(track => track.Items)
            .Where(item => _selectedIds.Contains(item.Model.Id))
            .ToList();
        if (targets.Count == 0)
        {
            return;
        }

        if (targets.Any(item => item.Track.Model.Locked))
        {
            _notifications.Notify("Há uma trilha travada na seleção.", ToastKind.Warning);
            return;
        }

        _selectedIds.Clear();
        _primaryId = null;
        Commit(() =>
        {
            foreach (var target in targets)
            {
                target.Track.Model.Items.Remove(target.Model);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void DuplicateSelected()
    {
        var selected = SelectedItem;
        if (selected is null || IsLocked(selected))
        {
            return;
        }

        var copy = CloneItem(selected.Model);
        copy.TimelineStart = selected.Model.TimelineEnd;
        var track = selected.Track.Model;
        Commit(() => track.Items.Add(copy), copy.Id);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void MoveSelectedUp() => MoveSelected(-1);

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void MoveSelectedDown() => MoveSelected(1);

    private void MoveSelected(int delta)
    {
        var selected = SelectedItem;
        if (selected is null || IsLocked(selected))
        {
            return;
        }

        var index = Tracks.IndexOf(selected.Track);
        var targetIndex = index + delta;
        if (targetIndex < 0 || targetIndex >= Tracks.Count)
        {
            return;
        }

        var target = Tracks[targetIndex];
        if (!Accepts(selected.Model, target.Model.Kind))
        {
            _notifications.Notify($"\"{target.Name}\" não aceita este tipo de item.", ToastKind.Warning);
            return;
        }

        var from = selected.Track.Model;
        Commit(() =>
        {
            from.Items.Remove(selected.Model);
            target.Model.Items.Add(selected.Model);
        }, selected.Model.Id);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void NudgeLeft() => Nudge(-0.1);

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void NudgeRight() => Nudge(0.1);

    private void Nudge(double delta)
    {
        var selected = SelectedItem;
        if (selected is null || IsLocked(selected))
        {
            return;
        }

        var edges = TimelineLayout.Edges(selected.Track.Model, selected.Model).ToList();
        var target = Math.Max(0, selected.Model.TimelineStart + delta);
        var snapped = TimelineLayout.SnapMove(
            target,
            selected.Model.Duration,
            edges,
            TimelineLayout.PixelsToTime(6, PixelsPerSecond));
        // Never snap against the nudge direction: that would trap an item beside its neighbour.
        if ((delta > 0 && snapped < target) || (delta < 0 && snapped > target))
        {
            snapped = target;
        }

        target = ClipEditMath.Round(snapped);
        if (Math.Abs(target - selected.Model.TimelineStart) < 1e-9)
        {
            return;
        }

        Commit(() => selected.Model.TimelineStart = target, selected.Model.Id);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void SplitAtPlayhead()
    {
        var selected = SelectedItem;
        if (selected is null || IsLocked(selected))
        {
            return;
        }

        var split = TimelineLayout.Split(selected.Model, PlayheadSeconds);
        if (split is null)
        {
            _notifications.Notify("Posicione o playhead dentro do item selecionado.", ToastKind.Warning);
            return;
        }

        var track = selected.Track.Model;
        var index = track.Items.IndexOf(selected.Model);
        Commit(() =>
        {
            track.Items[index] = split.Value.Left;
            track.Items.Insert(index + 1, split.Value.Right);
        }, split.Value.Right.Id);
    }

    [RelayCommand(CanExecute = nameof(CanEditSelection))]
    private void ApplyTrim()
    {
        var selected = SelectedItem;
        if (selected is null || IsLocked(selected))
        {
            return;
        }

        if (!TimelineLayout.TryParseTimecode(TrimStartText, out var start) ||
            !TimelineLayout.TryParseTimecode(TrimEndText, out var end))
        {
            _notifications.Notify("Use o formato mm:ss.mmm para início e fim.", ToastKind.Warning);
            return;
        }

        if (end - start < ClipEditMath.MinTrimSeconds)
        {
            _notifications.Notify($"O trecho precisa ter pelo menos {ClipEditMath.MinTrimSeconds:0.0}s.", ToastKind.Warning);
            return;
        }

        var sourceDuration = SourceDurationOf(selected.Model);
        if (sourceDuration > 0)
        {
            (start, end) = ClipEditMath.ClampTrim(start, end, sourceDuration);
        }

        Commit(() =>
        {
            selected.Model.SourceIn = start;
            selected.Model.SourceOut = end;
        }, selected.Model.Id);
    }

    partial void OnTrimStartTextChanged(string value) => UpdateTrimDuration();

    partial void OnTrimEndTextChanged(string value) => UpdateTrimDuration();

    private void UpdateTrimDuration()
    {
        if (TimelineLayout.TryParseTimecode(TrimStartText, out var start) &&
            TimelineLayout.TryParseTimecode(TrimEndText, out var end) &&
            end > start)
        {
            var speed = Math.Max(0.01, SelectedItem?.Model.Speed ?? 1);
            TrimDurationText = TimelineLayout.FormatTimecode((end - start) / speed);
        }
        else
        {
            TrimDurationText = "—";
        }
    }

    private double SourceDurationOf(TimelineItem item)
    {
        var absolute = ResolveMedia(item.SourcePath);
        if (absolute is not null && _sourceDurations.TryGetValue(absolute, out var known))
        {
            return known;
        }

        return _allMedia.FirstOrDefault(media =>
            string.Equals(media.AbsolutePath, absolute, StringComparison.OrdinalIgnoreCase))?.DurationSeconds ?? 0;
    }

    private static bool Accepts(TimelineItem item, TrackKind kind) =>
        item.Text is not null ? kind == TrackKind.Text
        : item.Caption is not null ? kind == TrackKind.Captions
        : kind is TrackKind.Video or TrackKind.Audio or TrackKind.Overlay;

    // ===================== playhead / preview =====================

    /// <summary>Moves the playhead and asks the preview to follow the selected item.</summary>
    public void Seek(double seconds)
    {
        var max = Math.Max(1, _project.Duration);
        PlayheadSeconds = Math.Clamp(seconds, 0, max);

        if (SelectedItem is not { } selected)
        {
            return;
        }

        var item = selected.Model;
        var local = Math.Clamp(PlayheadSeconds - item.TimelineStart, 0, Math.Max(0, item.Duration));
        PreviewSeekRequested?.Invoke(item.SourceIn + local * Math.Max(0.01, item.Speed));
    }

    /// <summary>
    /// Resolves the selected item's source and, when MediaElement cannot open it, converts it
    /// to MP4 in the background. The URI is only published once the file is playable.
    /// </summary>
    private async Task PreparePreviewAsync(TimelineItem item)
    {
        CancelPreviewPreparation();
        PreviewUri = null;
        PreviewStatus = "";

        var absolute = ResolveMedia(item.SourcePath);
        if (absolute is null)
        {
            return;
        }

        if (!File.Exists(absolute))
        {
            PreviewStatus = "Mídia não encontrada.";
            return;
        }

        var cts = new CancellationTokenSource();
        _previewCts = cts;
        IsPreparingPreview = true;
        PreviewStatus = "Preparando vídeo…";
        try
        {
            var source = await _playback.PrepareAsync(absolute, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            PreviewUri = new Uri(source.Path);
            PreviewStatus = source.Converted ? "Convertido para MP4 para reprodução." : "";
        }
        catch (OperationCanceledException)
        {
            // selection changed while converting
        }
        catch (Exception error)
        {
            if (!cts.IsCancellationRequested)
            {
                PreviewStatus = $"Não foi possível preparar o vídeo: {error.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(_previewCts, cts))
            {
                _previewCts = null;
                IsPreparingPreview = false;
            }

            cts.Dispose();
        }
    }

    private void CancelPreviewPreparation()
    {
        var cts = _previewCts;
        _previewCts = null;
        IsPreparingPreview = false;
        // Only cancel here: the preparing task owns the dispose once it finishes.
        cts?.Cancel();
    }

    // ===================== project refresh plumbing =====================

    /// <summary>Runs a structural change through the undo history and rebuilds the timeline.</summary>
    private bool Commit(Action change, string? selectId = null)
    {
        FlushPendingHistory();
        var keepId = selectId ?? SelectedItem?.Model.Id;
        change();
        _project.ModifiedAt = DateTimeOffset.Now;
        try
        {
            _project = _history.Commit(_project);
        }
        catch (Exception error)
        {
            _project = _history.Current;
            _notifications.Notify($"Alteração inválida: {error.Message}", ToastKind.Warning);
            RefreshFromProject(keepId);
            return false;
        }

        RefreshFromProject(keepId);
        MarkDirty();
        return true;
    }

    /// <summary>
    /// Applies a change that must not rebuild the timeline (a slider drag, a typed text):
    /// the UI refreshes in place and the undo snapshot is coalesced after a short pause.
    /// </summary>
    private void CommitLive(Action change)
    {
        change();
        _project.ModifiedAt = DateTimeOffset.Now;
        RefreshLive();
        MarkDirty();
        QueueHistory();
    }

    private void QueueHistory()
    {
        _historyDebounce.Stop();
        _historyDebounce.Start();
    }

    /// <summary>Pushes the pending live edits as one history step (no-op when nothing is pending).</summary>
    private void FlushPendingHistory()
    {
        if (!_historyDebounce.IsEnabled)
        {
            return;
        }

        _historyDebounce.Stop();
        try
        {
            _history.Commit(_project);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Alteração inválida: {error.Message}", ToastKind.Warning);
        }

        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Re-lays the existing item views (no rebuild, so focus and selection survive).</summary>
    private void RefreshLive()
    {
        RebuildLayout();
        OnPropertyChanged(nameof(SelectedStartLabel));
        OnPropertyChanged(nameof(SelectedDurationLabel));
        OnPropertyChanged(nameof(SelectionTitle));
        UpdateTrimDuration();
    }

    private void RefreshFromProject(string? selectId = null)
    {
        RebuildTracks();
        RebuildLayout();

        if (SelectedItem is null && _selectedTrackId is not null)
        {
            SelectedTrack = Tracks.FirstOrDefault(track => track.Model.Id == _selectedTrackId);
        }

        var byId = Tracks.SelectMany(track => track.Items)
            .ToDictionary(item => item.Model.Id, StringComparer.Ordinal);

        if (selectId is not null)
        {
            _selectedIds.Clear();
            if (byId.ContainsKey(selectId))
            {
                _selectedIds.Add(selectId);
            }

            _primaryId = byId.ContainsKey(selectId) ? selectId : null;
        }
        else
        {
            _selectedIds.RemoveWhere(id => !byId.ContainsKey(id));
            if (_primaryId is null || !_selectedIds.Contains(_primaryId))
            {
                _primaryId = _selectedIds.FirstOrDefault();
            }
        }

        SelectedItem = _primaryId is null ? null : byId[_primaryId];
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private void RebuildTracks()
    {
        Tracks.Clear();
        for (var index = 0; index < _project.Tracks.Count; index++)
        {
            var model = _project.Tracks[index];
            var track = new TimelineTrackViewModel(model, index)
            {
                CanRemove = model.Kind != TrackKind.Video || index != 0
            };
            foreach (var item in model.Items.OrderBy(item => item.TimelineStart))
            {
                var thumbnail = item.SourcePath is not null && _thumbnails.TryGetValue(item.SourcePath, out var image)
                    ? image
                    : null;
                var itemVm = new TimelineItemViewModel(item, track, thumbnail);
                itemVm.Refresh(PixelsPerSecond);
                track.Items.Add(itemVm);
            }

            Tracks.Add(track);
        }

        HasTimelineItems = _project.Tracks.Any(track => track.Items.Count > 0);
        OnPropertyChanged(nameof(HasTimelineItems));
    }

    private void RebuildLayout()
    {
        if (PlayheadSeconds > _project.Duration)
        {
            PlayheadSeconds = _project.Duration;
        }

        TimelineWidth = Math.Max(900, TimelineLayout.TimeToPixels(_project.Duration + 10, PixelsPerSecond));
        foreach (var item in Tracks.SelectMany(track => track.Items))
        {
            item.Refresh(PixelsPerSecond);
        }

        PlayheadLeft = TimelineLayout.TimeToPixels(PlayheadSeconds, PixelsPerSecond);
        ProjectDurationLabel = TimelineLayout.FormatTimecode(_project.Duration);
        RebuildTicks();
    }

    private void RebuildTicks()
    {
        Ticks.Clear();
        var span = TimelineLayout.PixelsToTime(TimelineWidth, PixelsPerSecond);
        foreach (var tick in TimelineLayout.RulerTicks(PixelsPerSecond, span))
        {
            Ticks.Add(new TimelineTickViewModel(
                TimelineLayout.TimeToPixels(tick.Seconds, PixelsPerSecond),
                tick.Label,
                tick.Level switch
                {
                    TimelineTickLevel.Major => 11,
                    TimelineTickLevel.Medium => 8,
                    _ => 4
                },
                tick.Level switch
                {
                    TimelineTickLevel.Major => 1,
                    TimelineTickLevel.Medium => 0.8,
                    _ => 0.5
                }));
        }
    }

    private void NotifySelectionCommands()
    {
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        DuplicateSelectedCommand.NotifyCanExecuteChanged();
        MoveSelectedUpCommand.NotifyCanExecuteChanged();
        MoveSelectedDownCommand.NotifyCanExecuteChanged();
        NudgeLeftCommand.NotifyCanExecuteChanged();
        NudgeRightCommand.NotifyCanExecuteChanged();
        SplitAtPlayheadCommand.NotifyCanExecuteChanged();
        ApplyTrimCommand.NotifyCanExecuteChanged();
    }

    // ===================== pure-ish helpers =====================

    private static ClipProject NewProjectDocument()
    {
        var project = new ClipProject { Name = Untitled };
        project.Tracks.Add(new TimelineTrack { Kind = TrackKind.Video, Name = "Vídeo" });
        project.Tracks.Add(new TimelineTrack { Kind = TrackKind.Audio, Name = "Áudio do jogo", AudioRole = AudioTrackRole.Game });
        project.Tracks.Add(new TimelineTrack { Kind = TrackKind.Audio, Name = "Microfone", AudioRole = AudioTrackRole.Microphone });
        project.Tracks.Add(new TimelineTrack { Kind = TrackKind.Audio, Name = "Música", AudioRole = AudioTrackRole.Music, DuckToVoice = true });
        project.Tracks.Add(new TimelineTrack { Kind = TrackKind.Text, Name = "Texto" });
        return project;
    }

    private static TimelineItem CloneItem(TimelineItem item)
    {
        var json = JsonSerializer.Serialize(item, ClipProjectJson.Options);
        var copy = JsonSerializer.Deserialize<TimelineItem>(json, ClipProjectJson.Options)!;
        copy.Id = Guid.NewGuid().ToString("N");
        return copy;
    }

    private static string SafeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(title.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray()).Trim();
        return clean.Length == 0 ? "projeto" : clean;
    }

    private static string UniqueFile(string directory, string fileName)
    {
        var candidate = Path.Combine(directory, fileName);
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var suffix = 2; suffix < 1000; suffix++)
        {
            candidate = Path.Combine(directory, $"{stem}-{suffix}{extension}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(directory, $"{stem}-{Guid.NewGuid():N}{extension}");
    }
}
