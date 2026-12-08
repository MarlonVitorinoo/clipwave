using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Capture;
using Clipwave.Core.Editing;
using Clipwave.Core.Editing.Playback;
using Clipwave.Core.Logging;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public enum ClipQuickFilter
{
    All,
    Favorites,
    Automatic,
    Manual
}

public sealed record QuickFilterOption(string Label, ClipQuickFilter Kind);

public sealed record SortOption(string Label, ClipSort Sort);

public partial class LibraryViewModel : ObservableObject
{
    public const string AllGamesLabel = "Todos os jogos";
    private const int PageSize = 24;

    private readonly IClipStore _clips;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly IFfmpegTool _ffmpeg;
    private readonly MediaPlaybackService _playback;
    private readonly ThumbnailService _thumbnails;
    private readonly AppLogger _logger;
    private readonly AppPaths _paths;

    private CancellationTokenSource? _debounce;
    private CancellationTokenSource? _mediaCts;
    private readonly HashSet<string> _thumbnailQueue = new(StringComparer.Ordinal);
    private readonly HashSet<string> _probed = new(StringComparer.Ordinal);
    private int _pagesLoaded = 1;
    private string? _selectedId;
    private bool _suppressTrim;
    private bool _suppressFilters;

    public LibraryViewModel(
        IClipStore clips,
        DialogService dialogs,
        NotificationService notifications,
        IFfmpegTool ffmpeg,
        MediaPlaybackService playback,
        ThumbnailService thumbnails,
        AppLogger logger,
        AppPaths paths)
    {
        _clips = clips;
        _dialogs = dialogs;
        _notifications = notifications;
        _ffmpeg = ffmpeg;
        _playback = playback;
        _thumbnails = thumbnails;
        _logger = logger;
        _paths = paths;

        QuickFilters = new ObservableCollection<QuickFilterOption>
        {
            new("Todos", ClipQuickFilter.All),
            new("Favoritos", ClipQuickFilter.Favorites),
            new("Automáticos", ClipQuickFilter.Automatic),
            new("Manuais", ClipQuickFilter.Manual)
        };
        SortOptions = new ObservableCollection<SortOption>
        {
            new("Recentes", ClipSort.Newest),
            new("Antigos", ClipSort.Oldest),
            new("Maiores", ClipSort.Largest),
            new("Mais longos", ClipSort.Longest)
        };
        _selectedQuickFilter = QuickFilters[0];
        _selectedSort = SortOptions[0];

        _clips.Changed += OnStoreChanged;
        ScheduleReload(resetPage: true);
    }

    public ObservableCollection<ClipItemViewModel> Clips { get; } = new();

    public ObservableCollection<QuickFilterOption> QuickFilters { get; }

    public ObservableCollection<SortOption> SortOptions { get; }

    public ObservableCollection<string> Games { get; } = new();

    /// <summary>Asks the view to seek the player (trim preview).</summary>
    public event Action<double>? SeekRequested;

    /// <summary>Asks the view to release the media file before a replace/delete.</summary>
    public event Action? CloseMediaRequested;

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private QuickFilterOption _selectedQuickFilter;

    [ObservableProperty]
    private SortOption _selectedSort;

    [ObservableProperty]
    private string _selectedGame = AllGamesLabel;

    [ObservableProperty]
    private ClipItemViewModel? _selectedClip;

    [ObservableProperty]
    private string _resultLabel = "Nenhum clipe";

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasMore;

    [ObservableProperty]
    private string _titleDraft = "";

    [ObservableProperty]
    private double _durationSeconds;

    [ObservableProperty]
    private double _trimStart;

    [ObservableProperty]
    private double _trimEnd;

    [ObservableProperty]
    private string _resolutionLabel = "—";

    [ObservableProperty]
    private bool _isProcessing;

    [ObservableProperty]
    private string _processingLabel = "";

    [ObservableProperty]
    private Uri? _mediaUri;

    [ObservableProperty]
    private bool _isPreparingMedia;

    [ObservableProperty]
    private string _mediaStatus = "";

    [ObservableProperty]
    private bool _hasSelection;

    public string TrimRangeLabel => ClipEditMath.FormatTime(Math.Max(0, TrimEnd - TrimStart));

    public string TrimStartLabel => ClipEditMath.FormatTime(TrimStart);

    public string TrimEndLabel => ClipEditMath.FormatTime(TrimEnd);

    public bool CanTrim => HasSelection && !IsProcessing;

    partial void OnSearchTextChanged(string value) => ScheduleReload(resetPage: true);

    partial void OnSelectedQuickFilterChanged(QuickFilterOption value)
    {
        if (!_suppressFilters)
        {
            ScheduleReload(resetPage: true);
        }
    }

    partial void OnSelectedSortChanged(SortOption value)
    {
        if (!_suppressFilters)
        {
            ScheduleReload(resetPage: true);
        }
    }

    partial void OnSelectedGameChanged(string value)
    {
        if (!_suppressFilters)
        {
            ScheduleReload(resetPage: true);
        }
    }

    partial void OnSelectedClipChanged(ClipItemViewModel? value)
    {
        HasSelection = value is not null;
        if (value is null)
        {
            // A list reload transiently clears the selection; keep the player/media until an explicit replace/delete.
            return;
        }

        var sameClip = _selectedId == value.Meta.Id;
        _selectedId = value.Meta.Id;
        _ = PrepareMediaAsync(value);

        if (!sameClip)
        {
            _suppressTrim = true;
            TitleDraft = value.Meta.Title;
            DurationSeconds = value.Meta.DurationSec ?? 0;
            TrimStart = 0;
            TrimEnd = DurationSeconds;
            _suppressTrim = false;
            ResolutionLabel = "—";
            _ = ProbeAsync(value);
        }

        NotifyTrimLabels();
    }

    partial void OnIsProcessingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanTrim));
    }

    partial void OnHasSelectionChanged(bool value)
    {
        OnPropertyChanged(nameof(CanTrim));
    }

    partial void OnDurationSecondsChanged(double value)
    {
        if (_suppressTrim || value <= 0)
        {
            return;
        }

        _suppressTrim = true;
        TrimStart = Math.Clamp(TrimStart, 0, value);
        if (TrimEnd <= 0 || TrimEnd > value)
        {
            TrimEnd = value;
        }

        _suppressTrim = false;
        NotifyTrimLabels();
    }

    partial void OnTrimStartChanged(double value)
    {
        if (_suppressTrim)
        {
            return;
        }

        var (start, end) = ClipEditMath.ClampTrim(value, TrimEnd, DurationSeconds);
        _suppressTrim = true;
        TrimStart = start;
        TrimEnd = end;
        _suppressTrim = false;
        NotifyTrimLabels();
        SeekRequested?.Invoke(start);
    }

    partial void OnTrimEndChanged(double value)
    {
        if (_suppressTrim)
        {
            return;
        }

        var (start, end) = ClipEditMath.ClampTrim(TrimStart, value, DurationSeconds);
        _suppressTrim = true;
        TrimStart = start;
        TrimEnd = end;
        _suppressTrim = false;
        NotifyTrimLabels();
        SeekRequested?.Invoke(Math.Max(start, end - 0.05));
    }

    /// <summary>Feeds the panel from the MediaElement when ffprobe is unavailable.</summary>
    public void ReportMediaDuration(double seconds)
    {
        if (seconds > 0 && DurationSeconds <= 0)
        {
            DurationSeconds = seconds;
        }
    }

    /// <summary>
    /// Resolves a clip into something MediaElement can play (converting WebM/MKV/unsupported
    /// codecs to a cached MP4 in the background) before publishing <see cref="MediaUri"/>.
    /// </summary>
    private async Task PrepareMediaAsync(ClipItemViewModel clip)
    {
        CancelMediaPreparation();
        MediaUri = null;
        MediaStatus = "";

        if (!File.Exists(clip.FilePath))
        {
            MediaStatus = "Arquivo do clipe não encontrado.";
            return;
        }

        var cts = new CancellationTokenSource();
        _mediaCts = cts;
        IsPreparingMedia = true;
        MediaStatus = "Preparando vídeo…";
        try
        {
            var source = await _playback.PrepareAsync(clip.FilePath, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            MediaUri = new Uri(source.Path);
            MediaStatus = source.Converted ? "Convertido para MP4 para reprodução." : "";
        }
        catch (OperationCanceledException)
        {
            // another clip was selected while converting
        }
        catch (Exception error)
        {
            if (!cts.IsCancellationRequested)
            {
                MediaStatus = $"Não foi possível abrir o vídeo: {error.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(_mediaCts, cts))
            {
                _mediaCts = null;
                IsPreparingMedia = false;
            }

            cts.Dispose();
        }
    }

    private void CancelMediaPreparation()
    {
        var cts = _mediaCts;
        _mediaCts = null;
        IsPreparingMedia = false;
        // Only cancel here: the preparing task owns the dispose once it finishes.
        cts?.Cancel();
    }

    [RelayCommand]
    private void LoadMore()
    {
        _pagesLoaded++;
        ScheduleReload(resetPage: false);
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _suppressFilters = true;
        SearchText = "";
        SelectedQuickFilter = QuickFilters[0];
        SelectedSort = SortOptions[0];
        SelectedGame = AllGamesLabel;
        _suppressFilters = false;
        ScheduleReload(resetPage: true);
    }

    [RelayCommand]
    private void Open(ClipItemViewModel? item)
    {
        if (item is not null)
        {
            SelectedClip = item;
        }
    }

    [RelayCommand]
    private void CloseDetails()
    {
        // Explicit close releases the player; reopening the same clip must reload it.
        CloseMediaRequested?.Invoke();
        CancelMediaPreparation();
        MediaUri = null;
        _selectedId = null;
        SelectedClip = null;
    }

    [RelayCommand]
    private void ToggleFavorite(ClipItemViewModel? item)
    {
        item ??= SelectedClip;
        if (item is null)
        {
            return;
        }

        _clips.Update(item.Meta.Id, new ClipUpdate { Favorite = !item.Meta.Favorite });
    }

    [RelayCommand]
    private void Rename(ClipItemViewModel? item)
    {
        item ??= SelectedClip;
        if (item is null)
        {
            return;
        }

        var title = _dialogs.Prompt("Novo título do clipe", "Renomear clipe", item.Meta.Title);
        if (string.IsNullOrWhiteSpace(title) || title.Trim() == item.Meta.Title)
        {
            return;
        }

        _clips.Update(item.Meta.Id, new ClipUpdate { Title = title.Trim() });
        if (SelectedClip?.Meta.Id == item.Meta.Id)
        {
            TitleDraft = title.Trim();
        }
    }

    [RelayCommand]
    private void Reveal(ClipItemViewModel? item)
    {
        item ??= SelectedClip;
        if (item is null)
        {
            return;
        }

        if (File.Exists(item.FilePath))
        {
            _dialogs.RevealFile(item.FilePath);
        }
        else
        {
            _notifications.Notify("Arquivo do clipe não encontrado.", ToastKind.Warning);
        }
    }

    [RelayCommand]
    private void CopyPath(ClipItemViewModel? item)
    {
        item ??= SelectedClip;
        if (item is null)
        {
            return;
        }

        var copied = _dialogs.CopyText(item.FilePath);
        _notifications.Notify(
            copied ? "Caminho copiado." : "Não foi possível copiar o caminho.",
            copied ? ToastKind.Success : ToastKind.Error);
    }

    [RelayCommand]
    private async Task DeleteAsync(ClipItemViewModel? item)
    {
        item ??= SelectedClip;
        if (item is null ||
            !_dialogs.Confirm($"Excluir \"{item.Meta.Title}\" e o arquivo de mídia? Essa ação não pode ser desfeita.", "Excluir clipe", danger: true))
        {
            return;
        }

        // Release the player's file handle no matter which clip was deleted.
        CloseMediaRequested?.Invoke();
        CancelMediaPreparation();
        MediaUri = null;
        _selectedId = null;

        try
        {
            await _clips.DeleteAsync(item.Meta.Id);
            // Drop the stale row now: the debounced reload is still ~200 ms away and
            // commands on the deleted clip would throw in between.
            if (SelectedClip?.Meta.Id == item.Meta.Id)
            {
                SelectedClip = null;
            }

            _notifications.Notify("Clipe excluído.", ToastKind.Success);
        }
        catch (Exception error)
        {
            _logger.Error("delete clip failed", error);
            _notifications.Notify($"Não foi possível excluir: {error.Message}", ToastKind.Error);
        }
    }

    [RelayCommand]
    private void SaveTitle()
    {
        if (SelectedClip is null)
        {
            return;
        }

        var title = TitleDraft.Trim();
        if (title.Length == 0 || title == SelectedClip.Meta.Title)
        {
            return;
        }

        _clips.Update(SelectedClip.Meta.Id, new ClipUpdate { Title = title });
        _notifications.Notify("Título atualizado.", ToastKind.Success);
    }

    [RelayCommand]
    private void RevertTitle() => TitleDraft = SelectedClip?.Meta.Title ?? "";

    [RelayCommand]
    private async Task ExportAsync()
    {
        var item = SelectedClip;
        if (item is null)
        {
            return;
        }

        var source = _clips.GetFilePath(item.Meta.Id);
        if (source is null || !File.Exists(source))
        {
            _notifications.Notify("Arquivo do clipe não encontrado.", ToastKind.Warning);
            return;
        }

        var target = _dialogs.PickSaveFile("Exportar clipe", $"{SafeFileName(item.Meta.Title)}.mp4", "Vídeo MP4|*.mp4");
        if (target is null)
        {
            return;
        }

        await RunProcessingAsync("Exportando clipe...", async () =>
        {
            try
            {
                if (Path.GetExtension(source).Equals(".mp4", StringComparison.OrdinalIgnoreCase))
                {
                    await Task.Run(() => File.Copy(source, target, overwrite: true));
                }
                else
                {
                    await _ffmpeg.RemuxToMp4Async(source, target);
                }

                _notifications.Notify("Clipe exportado.", ToastKind.Success);
            }
            catch (Exception error)
            {
                _logger.Error("export failed", error);
                _notifications.Notify($"Não foi possível exportar: {error.Message}", ToastKind.Error);
            }
        });
    }

    [RelayCommand]
    private async Task SaveTrimAsNewAsync()
    {
        if (!TryGetTrim(out var item, out var start, out var end))
        {
            return;
        }

        var source = _clips.GetFilePath(item.Meta.Id);
        if (source is null || !File.Exists(source))
        {
            _notifications.Notify("Arquivo do clipe não encontrado.", ToastKind.Warning);
            return;
        }

        await RunProcessingAsync("Cortando clipe...", async () =>
        {
            var temp = TempClipPath();
            try
            {
                await _ffmpeg.TrimAsync(source, temp, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end - start));
                ClipMeta created;
                await using (var stream = File.OpenRead(temp))
                {
                    created = await _clips.AddAsync(new ClipDraft
                    {
                        Title = $"{item.Meta.Title} (corte)",
                        Game = item.Meta.Game,
                        Trigger = item.Meta.Trigger,
                        EventType = item.Meta.EventType,
                        DurationSec = end - start,
                        SourceName = item.Meta.SourceName,
                        AudioTracks = item.Meta.AudioTracks
                    }, stream);
                }

                await _thumbnails.GenerateAsync(created);
                _notifications.Notify($"Corte salvo: {created.Title}", ToastKind.Success);
            }
            catch (Exception error)
            {
                _logger.Error("trim-as-new failed", error);
                _notifications.Notify($"Não foi possível cortar o clipe: {error.Message}", ToastKind.Error);
            }
            finally
            {
                TryDelete(temp);
            }
        });
    }

    [RelayCommand]
    private async Task ReplaceOriginalAsync()
    {
        if (!TryGetTrim(out var item, out var start, out var end) ||
            !_dialogs.Confirm(
                $"Substituir o arquivo original por um corte de {ClipEditMath.FormatTime(end - start)}? O restante do vídeo será perdido permanentemente.",
                "Substituir original",
                danger: true))
        {
            return;
        }

        var source = _clips.GetFilePath(item.Meta.Id);
        if (source is null || !File.Exists(source))
        {
            _notifications.Notify("Arquivo do clipe não encontrado.", ToastKind.Warning);
            return;
        }

        await RunProcessingAsync("Substituindo o clipe...", async () =>
        {
            var temp = TempClipPath();
            try
            {
                await _ffmpeg.TrimAsync(source, temp, TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end - start));

                // The new file is ready: only now release the player's handle on the original.
                CloseMediaRequested?.Invoke();
                CancelMediaPreparation();
                MediaUri = null;
                _selectedId = null;

                ClipMeta updated;
                await using (var stream = File.OpenRead(temp))
                {
                    updated = await _clips.ReplaceMediaAsync(item.Meta.Id, stream, end - start);
                }

                await _thumbnails.GenerateAsync(updated, force: true);
                _notifications.Notify("Clipe original substituído.", ToastKind.Success);
            }
            catch (Exception error)
            {
                _logger.Error("replace-original failed", error);
                _notifications.Notify($"Não foi possível substituir: {error.Message}", ToastKind.Error);
                if (File.Exists(source))
                {
                    // The media was released above: bring the player back on the surviving file.
                    SelectedClip = null;
                    SelectedClip = item;
                }
            }
            finally
            {
                TryDelete(temp);
            }
        });
    }

    private void OnStoreChanged() => UiThread.Run(() => ScheduleReload(resetPage: false));

    private void ScheduleReload(bool resetPage)
    {
        if (resetPage)
        {
            _pagesLoaded = 1;
        }

        _debounce?.Cancel();
        var cts = _debounce = new CancellationTokenSource();
        _ = ReloadAfterDelayAsync(cts.Token);
    }

    private async Task ReloadAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(200, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ReloadAsync(token);
    }

    private async Task ReloadAsync(CancellationToken token)
    {
        IsLoading = true;
        try
        {
            var pages = _pagesLoaded;
            var search = SearchText;
            var game = SelectedGame == AllGamesLabel || string.IsNullOrEmpty(SelectedGame) ? null : SelectedGame;
            var favorite = SelectedQuickFilter.Kind == ClipQuickFilter.Favorites ? true : (bool?)null;
            var automatic = SelectedQuickFilter.Kind switch
            {
                ClipQuickFilter.Automatic => true,
                ClipQuickFilter.Manual => false,
                _ => (bool?)null
            };
            var sort = SelectedSort.Sort;

            var data = await Task.Run(() =>
            {
                var items = new List<ClipMeta>();
                var total = 0;
                for (var page = 1; page <= pages; page++)
                {
                    token.ThrowIfCancellationRequested();
                    var result = _clips.List(new ClipFilter
                    {
                        Search = search,
                        Game = game,
                        Favorite = favorite,
                        Automatic = automatic,
                        Sort = sort,
                        Page = page,
                        PageSize = PageSize
                    });
                    items.AddRange(result.Items);
                    total = result.Total;
                    if (result.Items.Count < result.PageSize)
                    {
                        break;
                    }
                }

                return (Items: items, Total: total);
            }, token);

            if (token.IsCancellationRequested)
            {
                return;
            }

            var keepId = SelectedClip?.Meta.Id;
            Clips.Clear();
            foreach (var meta in data.Items)
            {
                Clips.Add(new ClipItemViewModel(meta, this, _paths));
            }

            ResultLabel = data.Total == 1 ? "1 clipe" : $"{data.Total} clipes";
            IsEmpty = data.Total == 0;
            HasMore = Clips.Count < data.Total;

            RefreshGames();
            SelectedClip = keepId is null ? null : Clips.FirstOrDefault(clip => clip.Meta.Id == keepId);
            QueueThumbnailBackfill();
        }
        catch (OperationCanceledException)
        {
            // a newer filter/search superseded this load
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RefreshGames()
    {
        var wanted = new List<string> { AllGamesLabel };
        wanted.AddRange(_clips.ListGames());
        if (Games.SequenceEqual(wanted))
        {
            return;
        }

        _suppressFilters = true;
        Games.Clear();
        foreach (var game in wanted)
        {
            Games.Add(game);
        }

        SelectedGame = Games.Contains(SelectedGame) ? SelectedGame : AllGamesLabel;
        _suppressFilters = false;
    }

    private void QueueThumbnailBackfill()
    {
        if (!_ffmpeg.IsAvailable)
        {
            return;
        }

        foreach (var item in Clips)
        {
            if (item.Thumbnail is not null || !File.Exists(item.FilePath) || !_thumbnailQueue.Add(item.Meta.Id))
            {
                continue;
            }

            _ = GenerateThumbnailAsync(item.Meta);
        }
    }

    private async Task GenerateThumbnailAsync(ClipMeta meta)
    {
        try
        {
            await _thumbnails.GenerateAsync(meta);
        }
        finally
        {
            _thumbnailQueue.Remove(meta.Id);
        }
    }

    private async Task ProbeAsync(ClipItemViewModel item)
    {
        if (_probed.Contains(item.Meta.Id) || !_ffmpeg.IsAvailable || !File.Exists(item.FilePath))
        {
            return;
        }

        _probed.Add(item.Meta.Id);
        try
        {
            var info = await _ffmpeg.ProbeAsync(item.FilePath);
            if (SelectedClip?.Meta.Id != item.Meta.Id)
            {
                return;
            }

            _suppressTrim = true;
            DurationSeconds = info.Duration.TotalSeconds;
            TrimStart = 0;
            TrimEnd = DurationSeconds;
            _suppressTrim = false;
            ResolutionLabel = info.Width > 0 ? $"{info.Width} × {info.Height}" : "—";
            NotifyTrimLabels();

            if (item.Meta.DurationSec is null)
            {
                _clips.Update(item.Meta.Id, new ClipUpdate { DurationSec = info.Duration.TotalSeconds });
            }
        }
        catch (Exception error)
        {
            _logger.Warn($"probe failed for {item.Meta.Id}: {error.Message}");
        }
    }

    private bool TryGetTrim(out ClipItemViewModel item, out double start, out double end)
    {
        start = 0;
        end = 0;
        item = SelectedClip!;
        if (SelectedClip is not { } selected || DurationSeconds <= 0)
        {
            _notifications.Notify("Selecione um clipe para editar.", ToastKind.Warning);
            return false;
        }

        item = selected;
        (start, end) = ClipEditMath.ClampTrim(TrimStart, TrimEnd, DurationSeconds);
        if (!ClipEditMath.IsValidTrim(start, end, DurationSeconds))
        {
            _notifications.Notify($"O corte precisa ter pelo menos {ClipEditMath.MinTrimSeconds:0.0}s.", ToastKind.Warning);
            return false;
        }

        return true;
    }

    private async Task RunProcessingAsync(string label, Func<Task> work)
    {
        if (IsProcessing)
        {
            return;
        }

        IsProcessing = true;
        ProcessingLabel = label;
        try
        {
            await work();
        }
        finally
        {
            IsProcessing = false;
            ProcessingLabel = "";
        }
    }

    private void NotifyTrimLabels()
    {
        OnPropertyChanged(nameof(TrimRangeLabel));
        OnPropertyChanged(nameof(TrimStartLabel));
        OnPropertyChanged(nameof(TrimEndLabel));
    }

    private string TempClipPath() => Path.Combine(_clips.ClipsDirectory, $".trim-{Guid.NewGuid():N}.mp4");

    private static string SafeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(title.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray()).Trim();
        return clean.Length == 0 ? "clip" : clean;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // best effort scratch cleanup
        }
    }
}
