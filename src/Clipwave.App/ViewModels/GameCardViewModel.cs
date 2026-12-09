using System.IO;
using System.Windows;
using System.Windows.Media;
using Clipwave.Core.Library;
using Clipwave.Core.Models;

namespace Clipwave.App.ViewModels;

/// <summary>
/// One game tile: a deterministic cover derived from the name plus the rolled-up
/// numbers of the game. The backing <see cref="GameLibraryEntry"/> is pure data.
/// </summary>
public sealed class GameCardViewModel
{
    // Midnight Wave-family gradient pairs; the stable seed picks one, so a game always looks the same.
    private static readonly (Color Start, Color End)[] Palette =
    {
        (Color.FromRgb(0x4C, 0x2A, 0x85), Color.FromRgb(0xA8, 0x43, 0xA9)),
        (Color.FromRgb(0x1F, 0x3B, 0x57), Color.FromRgb(0x7C, 0x3A, 0xED)),
        (Color.FromRgb(0x5B, 0x23, 0x50), Color.FromRgb(0xC9, 0x3D, 0x7E)),
        (Color.FromRgb(0x15, 0x4C, 0x4A), Color.FromRgb(0x2E, 0x6E, 0x8E)),
        (Color.FromRgb(0x3B, 0x2A, 0x6B), Color.FromRgb(0x8B, 0x5C, 0xF6)),
        (Color.FromRgb(0x3E, 0x2A, 0x4F), Color.FromRgb(0x5E, 0xEA, 0xD4))
    };

    public GameCardViewModel(GameLibraryEntry entry, GamesViewModel games, string thumbnailsDir)
    {
        Entry = entry;
        Games = games;
        Monogram = GameMonogram.Initials(entry.Name);
        var (start, end) = Palette[GameMonogram.Seed(entry.Name) % Palette.Length];
        var cover = new LinearGradientBrush(start, end, new Point(0, 0), new Point(1, 1));
        cover.Freeze();
        CoverBrush = cover;
        LatestLabel = $"último clipe · {ClipItemViewModel.Relative(entry.LastClipAt, DateTimeOffset.Now)}";
        LatestThumbnail = entry.ThumbnailFile is null
            ? null
            : ClipItemViewModel.LoadImage(Path.Combine(thumbnailsDir, entry.ThumbnailFile), 240);
    }

    public GameLibraryEntry Entry { get; }

    public GamesViewModel Games { get; }

    public string Name => Entry.Name;

    public string Monogram { get; }

    public Brush CoverBrush { get; }

    public string ClipCountLabel => Entry.ClipCountLabel;

    public string DurationLabel => Entry.DurationLabel;

    public string SizeLabel => Entry.SizeLabel;

    /// <summary>Badge over the cover: when the newest clip landed.</summary>
    public string LatestLabel { get; }

    public string MetaLabel => $"{Entry.ClipCountLabel} · {Entry.DurationLabel}";

    public string DetailMetaLabel => $"{Entry.ClipCountLabel} · {Entry.DurationLabel} · {Entry.SizeLabel}";

    public string? LatestQualityLabel => Entry.LatestQualityLabel;

    /// <summary>Cover of the newest clip, decoded small for the detail header.</summary>
    public ImageSource? LatestThumbnail { get; }

    public DateTimeOffset LastClipAt => Entry.LastClipAt;

    public string FolderPath => Games.GameFolderPath(Name);

    public ClipMeta LatestClip => Entry.LatestClip;
}
