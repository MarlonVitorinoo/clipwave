using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clipwave.Core.Editing;
using Clipwave.Core.Models;
using Clipwave.Core.Storage;

namespace Clipwave.App.ViewModels;

/// <summary>One clip row in the library grid: display strings, thumbnail image and a back-reference for card commands.</summary>
public sealed class ClipItemViewModel
{
    private static readonly string[] Months =
        { "jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez" };

    public ClipItemViewModel(ClipMeta meta, LibraryViewModel library, AppPaths paths)
    {
        Meta = meta;
        Library = library;
        FilePath = Path.Combine(paths.Clips, meta.FileName);
        ThumbnailPath = string.IsNullOrEmpty(meta.ThumbnailFile) ? null : Path.Combine(paths.Thumbnails, meta.ThumbnailFile);
        Thumbnail = ThumbnailPath is null ? null : LoadImage(ThumbnailPath);
    }

    public ClipMeta Meta { get; }

    public LibraryViewModel Library { get; }

    public string FilePath { get; }

    public string? ThumbnailPath { get; }

    public ImageSource? Thumbnail { get; }

    public string Title => Meta.Title;

    public string GameLabel => string.IsNullOrWhiteSpace(Meta.Game) ? "Sem jogo" : Meta.Game;

    public string DurationLabel => Meta.DurationSec is { } duration ? ClipEditMath.FormatTime(duration) : "--:--";

    public string SizeLabel => ClipEditMath.FormatSize(Meta.SizeBytes);

    public string DateLabel => Relative(Meta.CreatedAt, DateTimeOffset.Now);

    public string AbsoluteDateLabel => Meta.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string TriggerLabel => Meta.Trigger switch
    {
        ClipTrigger.AutoEvent => "Evento",
        ClipTrigger.AutoAudio or ClipTrigger.AutoScene => "Auto",
        _ => "Manual"
    };

    public bool IsFavorite => Meta.Favorite;

    public string FavoriteTooltip => Meta.Favorite ? "Remover dos favoritos" : "Favoritar";

    public static string Relative(DateTimeOffset value, DateTimeOffset now)
    {
        var delta = now - value;
        if (delta < TimeSpan.Zero || delta.TotalSeconds < 60)
        {
            return "agora";
        }

        if (delta.TotalMinutes < 60)
        {
            return $"há {(int)delta.TotalMinutes} min";
        }

        if (delta.TotalHours < 24)
        {
            return $"há {(int)delta.TotalHours} h";
        }

        if (delta.TotalDays < 7)
        {
            return $"há {(int)delta.TotalDays} d";
        }

        var local = value.ToLocalTime();
        return $"{local.Day:00} {Months[local.Month - 1]} {local.Year}";
    }

    public static ImageSource? LoadImage(string path, int decodeWidth = 480)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.DecodePixelWidth = decodeWidth;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            // unreadable cover: the card falls back to the gradient placeholder
            return null;
        }
    }
}
