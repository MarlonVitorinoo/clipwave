using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

public partial class LibraryViewModel : ObservableObject
{
    private readonly IClipStore _clips;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;

    public LibraryViewModel(IClipStore clips, DialogService dialogs, NotificationService notifications)
    {
        _clips = clips;
        _dialogs = dialogs;
        _notifications = notifications;
        _clips.Changed += () => UiThread.Run(Reload);
        Reload();
    }

    public ObservableCollection<ClipMeta> Clips { get; } = new();

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private bool _favoritesOnly;

    [ObservableProperty]
    private string _resultLabel = "0 clipes";

    [ObservableProperty]
    private bool _isEmpty = true;

    partial void OnSearchTextChanged(string value) => Reload();

    partial void OnFavoritesOnlyChanged(bool value) => Reload();

    [RelayCommand]
    private void Reload()
    {
        // shortcut: first page only (200 clips); add paging UI when a library gets bigger than that.
        var page = _clips.List(new ClipFilter
        {
            Search = SearchText,
            Favorite = FavoritesOnly ? true : null,
            PageSize = ClipStore.MaxClipPageSize
        });

        Clips.Clear();
        foreach (var clip in page.Items)
        {
            Clips.Add(clip);
        }

        IsEmpty = page.Total == 0;
        ResultLabel = page.Total == 1 ? "1 clipe" : $"{page.Total} clipes";
    }

    [RelayCommand]
    private void Open(ClipMeta? clip)
    {
        if (clip is null)
        {
            return;
        }

        var path = _clips.GetFilePath(clip.Id);
        if (path is null || !File.Exists(path))
        {
            _notifications.Notify("Arquivo do clipe não encontrado.", ToastKind.Warning);
            return;
        }

        _dialogs.OpenFile(path);
    }

    [RelayCommand]
    private void ToggleFavorite(ClipMeta? clip)
    {
        if (clip is null)
        {
            return;
        }

        _clips.Update(clip.Id, new ClipUpdate { Favorite = !clip.Favorite });
    }

    [RelayCommand]
    private async Task Delete(ClipMeta? clip)
    {
        if (clip is null || !_dialogs.Confirm($"Excluir \"{clip.Title}\" e o arquivo de mídia?", "Excluir clipe"))
        {
            return;
        }

        await _clips.DeleteAsync(clip.Id);
        _notifications.Notify("Clipe excluído.", ToastKind.Success);
    }
}
