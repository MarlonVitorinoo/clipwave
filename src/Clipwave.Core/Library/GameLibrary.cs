using System.Globalization;
using System.Text;
using Clipwave.Core.Editing;
using Clipwave.Core.Models;

namespace Clipwave.Core.Library;

/// <summary>Order of the game cards in the Jogos tab.</summary>
public enum GameSort
{
    Recent,
    MostClips,
    Name,
    Size
}

public sealed record GameLibraryTotals(int Games, int Clips, long SizeBytes);

/// <summary>One game folder rolled up from its clips: counts, sums and the newest clip as cover.</summary>
public sealed record GameLibraryEntry
{
    public required string Name { get; init; }
    public required int ClipCount { get; init; }
    public required double TotalDurationSec { get; init; }
    public required long TotalSizeBytes { get; init; }
    public required DateTimeOffset LastClipAt { get; init; }

    /// <summary>Most recent clip: drives the thumbnail, fps/quality badge and the detail default.</summary>
    public required ClipMeta LatestClip { get; init; }

    /// <summary>Newest first, capped by the caller's limit.</summary>
    public required IReadOnlyList<ClipMeta> RecentClips { get; init; }

    public string? ThumbnailFile => LatestClip.ThumbnailFile;

    public double? LatestFps => LatestClip.Fps;

    public string? LatestQualityLabel => LatestClip.QualityLabel;

    public string ClipCountLabel => ClipCount == 1 ? "1 clipe" : $"{ClipCount} clipes";

    public string DurationLabel => GameLibrary.FormatDuration(TotalDurationSec);

    public string SizeLabel => ClipEditMath.FormatSize(TotalSizeBytes);
}

/// <summary>
/// Pure grouping of the clip library by game: case-insensitive, empty game becomes
/// "Sem jogo", with search (accent-insensitive) and the tab's sort orders.
/// </summary>
public static class GameLibrary
{
    public const int DefaultRecentLimit = 6;

    public static IReadOnlyList<GameLibraryEntry> Summarize(
        IEnumerable<ClipMeta> clips,
        string? search = null,
        GameSort sort = GameSort.Recent,
        int recentLimit = DefaultRecentLimit)
    {
        recentLimit = Math.Max(1, recentLimit);
        var groups = new Dictionary<string, List<ClipMeta>>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in clips)
        {
            var key = KeyOf(clip);
            if (!groups.TryGetValue(key, out var group))
            {
                groups[key] = group = new List<ClipMeta>();
            }

            group.Add(clip);
        }

        var entries = new List<GameLibraryEntry>(groups.Count);
        foreach (var group in groups.Values)
        {
            // Ties are broken by id so the newest clip (and the displayed casing) is deterministic.
            var ordered = group
                .OrderByDescending(clip => clip.CreatedAt)
                .ThenBy(clip => clip.Id, StringComparer.Ordinal)
                .ToList();
            var latest = ordered[0];
            entries.Add(new GameLibraryEntry
            {
                Name = string.IsNullOrWhiteSpace(latest.Game) ? ClipMeta.UnnamedGame : latest.Game.Trim(),
                ClipCount = ordered.Count,
                TotalDurationSec = ordered.Sum(clip => clip.DurationSec ?? 0),
                TotalSizeBytes = ordered.Sum(clip => clip.SizeBytes),
                LastClipAt = latest.CreatedAt,
                LatestClip = latest,
                RecentClips = ordered.Take(recentLimit).ToList()
            });
        }

        var query = search?.Trim();
        if (!string.IsNullOrEmpty(query))
        {
            var needle = Fold(query);
            entries = entries.Where(entry => Fold(entry.Name).Contains(needle, StringComparison.Ordinal)).ToList();
        }

        return Sort(entries, sort);
    }

    public static GameLibraryTotals Totals(IEnumerable<ClipMeta> clips)
    {
        var entries = Summarize(clips);
        return new GameLibraryTotals(
            entries.Count,
            entries.Sum(entry => entry.ClipCount),
            entries.Sum(entry => entry.TotalSizeBytes));
    }

    /// <summary><c>45 s</c>, <c>12 min 30 s</c> or <c>2 h 14 min</c> - a library total, not a timecode.</summary>
    public static string FormatDuration(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours} h {span.Minutes:00} min"
            : span.TotalMinutes >= 1
                ? $"{(int)span.TotalMinutes} min {span.Seconds:00} s"
                : $"{span.Seconds} s";
    }

    /// <summary>Trimmed game name, or the shared fallback for clips saved without one.</summary>
    public static string KeyOf(ClipMeta clip) =>
        string.IsNullOrWhiteSpace(clip.Game) ? ClipMeta.UnnamedGame : clip.Game.Trim();

    /// <summary>Lowercase, accent-stripped form used for search ("Ação" and "acao" match).</summary>
    internal static string Fold(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return builder.ToString();
    }

    private static List<GameLibraryEntry> Sort(List<GameLibraryEntry> entries, GameSort sort) => sort switch
    {
        GameSort.MostClips => entries
            .OrderByDescending(entry => entry.ClipCount)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList(),
        GameSort.Name => entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList(),
        GameSort.Size => entries
            .OrderByDescending(entry => entry.TotalSizeBytes)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList(),
        _ => entries
            .OrderByDescending(entry => entry.LastClipAt)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList()
    };
}

/// <summary>Deterministic per-game visual identity: monogram and a stable hash for the tile palette.</summary>
public static class GameMonogram
{
    /// <summary>FNV-1a over the trimmed, uppercased name: same game, same seed, across runs.</summary>
    public static int Seed(string? game)
    {
        var name = (string.IsNullOrWhiteSpace(game) ? ClipMeta.UnnamedGame : game.Trim()).ToUpperInvariant();
        var hash = 2166136261u;
        foreach (var ch in name)
        {
            hash ^= ch;
            hash *= 16777619u;
        }

        return (int)(hash & 0x7FFFFFFF);
    }

    /// <summary>Two letters from the first two words, or the first two letters of a single word.</summary>
    public static string Initials(string? game)
    {
        var words = (game ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "?";
        }

        if (words.Length == 1)
        {
            var word = words[0];
            return (word.Length == 1 ? word : word[..2]).ToUpperInvariant();
        }

        return string.Concat(words[0][..1], words[1][..1]).ToUpperInvariant();
    }
}
