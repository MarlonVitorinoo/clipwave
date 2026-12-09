using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Editing;
using Clipwave.Core.Library;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public sealed record GameSortOption(string Label, GameSort Sort);

/// <summary>
/// Jogos tab: the clip library grouped by game, with a per-game detail that
/// reuses the library player and the shared clip card.
/// </summary>
public partial class GamesViewModel : ObservableObject
{
    private readonly IClipStore _clips;
    private readonly LibraryViewModel _library;
    private readonly HomeViewModel _home;
    private readonly NavigationService _navigation;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly AppPaths _paths;
    private CancellationTokenSource? _debounce;
    private bool _isActive;
    private int _detailVersion;

    public GamesViewModel(
        IClipStore clips,
        LibraryViewModel library,
        HomeViewModel home,
        NavigationService navigation,
        DialogService dialogs,
        NotificationService notifications,
        AppPaths paths)
    {
        _clips = clips;
        _library = library;
        _home = home;
        _navigation = navigation;
        _dialogs = dialogs;
        _notifications = notifications;
        _paths = paths;

        SortOptions = new ObservableCollection<GameSortOption>
        {
            new("Recentes", GameSort.Recent),
            new("Mais clipes", GameSort.MostClips),
            new("Nome", GameSort.Name),
            new("Tamanho", GameSort.Size)
        };
        _selectedSort = SortOptions[0];
        _clips.Changed += OnStoreChanged;
    }

    public ObservableCollection<GameCardViewModel> Games { get; } = new();

    public ObservableCollection<GameSortOption> SortOptions { get; }

    public ObservableCollection<ClipItemViewModel> DetailClips { get; } = new();

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private GameSortOption _selectedSort;

    [ObservableProperty]
    private string _summaryLabel = "Nenhum jogo ainda";

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasGames;

    [ObservableProperty]
    private GameCardViewModel? _selectedGame;

    [ObservableProperty]
    private bool _isDetailOpen;

    public string EmptyTitle => HasGames ? "Nenhum jogo encontrado" : "Nada por aqui ainda";

    public string EmptyBody => HasGames
        ? "Tente outro nome ou limpe a busca."
        : "Salve um clipe e o jogo aparece aqui.";

    public string EmptyActionLabel => HasGames ? "Limpar busca" : "Ir para a captura";

    /// <summary>Called by the view on Loaded: revisits must show clips saved elsewhere since the last visit.</summary>
    public void Activate()
    {
        _isActive = true;
        ScheduleReload();
    }

    public void Deactivate() => _isActive = false;

    public string GameFolderPath(string game) => _clips.GetGameFolderPath(game);

    partial void OnSearchTextChanged(string value)
    {
        NotifyEmptyCopy();
        ScheduleReload();
    }

    partial void OnSelectedSortChanged(GameSortOption value) => ScheduleReload();

    partial void OnSelectedGameChanged(GameCardViewModel? value)
    {
        IsDetailOpen = value is not null;
        _ = LoadDetailAsync(value);
    }

    partial void OnHasGamesChanged(bool value) => NotifyEmptyCopy();

    [RelayCommand]
    private void OpenGame(GameCardViewModel? card)
    {
        if (card is not null)
        {
            SelectedGame = card;
        }
    }

    [RelayCommand]
    private void BackToGames() => SelectedGame = null;

    [RelayCommand]
    private void OpenInLibrary(GameCardViewModel? card)
    {
        var name = card?.Name ?? SelectedGame?.Name;
        if (name is null)
        {
            return;
        }

        _library.SelectedGame = name;
        _navigation.Navigate(_library);
    }

    [RelayCommand]
    private void OpenFolder(GameCardViewModel? card)
    {
        var name = card?.Name ?? SelectedGame?.Name;
        if (name is null)
        {
            return;
        }

        try
        {
            _dialogs.RevealFolder(_clips.GetGameFolderPath(name));
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível abrir a pasta: {error.Message}", ToastKind.Error);
        }
    }

    [RelayCommand]
    private void CopyName(GameCardViewModel? card)
    {
        var name = card?.Name ?? SelectedGame?.Name;
        if (name is null)
        {
            return;
        }

        var copied = _dialogs.CopyText(name);
        _notifications.Notify(
            copied ? "Nome do jogo copiado." : "Não foi possível copiar o nome.",
            copied ? ToastKind.Success : ToastKind.Error);
    }

    [RelayCommand]
    private void PlayClip(ClipMeta? meta)
    {
        if (meta is null)
        {
            return;
        }

        _library.OpenCommand.Execute(new ClipItemViewModel(meta, _library, _paths));
        _navigation.Navigate(_library);
    }

    [RelayCommand]
    private void ToggleFavorite(ClipMeta? meta)
    {
        if (meta is not null)
        {
            _clips.Update(meta.Id, new ClipUpdate { Favorite = !meta.Favorite });
        }
    }

    [RelayCommand]
    private async Task DeleteClipAsync(ClipMeta? meta)
    {
        if (meta is null ||
            !_dialogs.Confirm($"Excluir \"{meta.Title}\" e o arquivo de mídia? Essa ação não pode ser desfeita.", "Excluir clipe", danger: true))
        {
            return;
        }

        try
        {
            await _clips.DeleteAsync(meta.Id);
            var row = DetailClips.FirstOrDefault(clip => clip.Meta.Id == meta.Id);
            if (row is not null)
            {
                DetailClips.Remove(row);
            }

            _notifications.Notify("Clipe excluído.", ToastKind.Success);
        }
        catch (Exception error)
        {
            _notifications.Notify($"Não foi possível excluir: {error.Message}", ToastKind.Error);
        }
    }

    [RelayCommand]
    private void EmptyAction()
    {
        if (HasGames)
        {
            SearchText = "";
        }
        else
        {
            _navigation.Navigate(_home);
        }
    }

    private void OnStoreChanged() => UiThread.Run(() =>
    {
        if (_isActive)
        {
            ScheduleReload();
        }
    });

    private void ScheduleReload()
    {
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
            var search = SearchText;
            var sort = SelectedSort.Sort;
            var data = await Task.Run(() =>
            {
                var clips = ListAll(new ClipFilter { PageSize = ClipStore.MaxClipPageSize, Sort = ClipSort.Newest }, token);
                return (Entries: GameLibrary.Summarize(clips, search, sort), Totals: GameLibrary.Totals(clips));
            }, token);

            if (token.IsCancellationRequested)
            {
                return;
            }

            var keep = SelectedGame?.Name;
            Games.Clear();
            foreach (var entry in data.Entries)
            {
                Games.Add(new GameCardViewModel(entry, this, _paths.Thumbnails));
            }

            HasGames = data.Totals.Games > 0;
            IsEmpty = Games.Count == 0;
            SummaryLabel = Summary(data.Totals);
            SelectedGame = keep is null
                ? null
                : Games.FirstOrDefault(card => string.Equals(card.Name, keep, StringComparison.OrdinalIgnoreCase));
        }
        catch (OperationCanceledException)
        {
            // a newer search/sort superseded this load
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadDetailAsync(GameCardViewModel? card)
    {
        var version = ++_detailVersion;
        DetailClips.Clear();
        if (card is null)
        {
            return;
        }

        var metas = await Task.Run(() => ListAll(
            new ClipFilter { Game = card.Name, PageSize = ClipStore.MaxClipPageSize, Sort = ClipSort.Newest },
            CancellationToken.None));
        if (version != _detailVersion)
        {
            return;
        }

        foreach (var meta in metas)
        {
            DetailClips.Add(new ClipItemViewModel(meta, _library, _paths));
        }
    }

    private List<ClipMeta> ListAll(ClipFilter filter, CancellationToken token)
    {
        var items = new List<ClipMeta>();
        var page = 1;
        ClipListPage result;
        do
        {
            token.ThrowIfCancellationRequested();
            result = _clips.List(new ClipFilter
            {
                Search = filter.Search,
                Game = filter.Game,
                Favorite = filter.Favorite,
                Automatic = filter.Automatic,
                Trigger = filter.Trigger,
                Tag = filter.Tag,
                Sort = filter.Sort,
                Page = page++,
                PageSize = filter.PageSize
            });
            items.AddRange(result.Items);
        } while (items.Count < result.Total && result.Items.Count > 0);

        return items;
    }

    private static string Summary(GameLibraryTotals totals)
    {
        if (totals.Games == 0)
        {
            return "Nenhum jogo ainda";
        }

        var games = totals.Games == 1 ? "1 jogo" : $"{totals.Games} jogos";
        var clips = totals.Clips == 1 ? "1 clipe" : $"{totals.Clips} clipes";
        return $"{games} · {clips} · {ClipEditMath.FormatSize(totals.SizeBytes)}";
    }

    private void NotifyEmptyCopy()
    {
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyBody));
        OnPropertyChanged(nameof(EmptyActionLabel));
    }
}
