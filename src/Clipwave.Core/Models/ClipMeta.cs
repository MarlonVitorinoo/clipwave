namespace Clipwave.Core.Models;

public sealed class ClipMeta
{
    /// <summary>URL-safe identifier; also the stem of the generated thumbnail.</summary>
    public string Id { get; set; } = "";

    /// <summary>File name inside the clips directory (never a full path).</summary>
    public string FileName { get; set; } = "";

    public string Title { get; set; } = "";
    public string? Game { get; set; }
    public ClipTrigger Trigger { get; set; } = ClipTrigger.Manual;

    /// <summary>Game event subtype, e.g. "kill", "ace", "goal".</summary>
    public string? EventType { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public double? DurationSec { get; set; }
    public long SizeBytes { get; set; }
    public bool Favorite { get; set; }
    public List<string> Tags { get; set; } = new();

    /// <summary>File name inside the thumbnails directory.</summary>
    public string? ThumbnailFile { get; set; }

    public string? SourceName { get; set; }
    public int? AudioTracks { get; set; }
}

public sealed class ClipFilter
{
    /// <summary>Matches title, game, tags, file name and source name.</summary>
    public string? Search { get; init; }

    public string? Game { get; init; }
    public bool? Favorite { get; init; }

    /// <summary>True keeps only auto-triggered clips, false only manual ones.</summary>
    public bool? Automatic { get; init; }

    public ClipTrigger? Trigger { get; init; }
    public string? Tag { get; init; }
    public ClipSort Sort { get; init; } = ClipSort.Newest;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed record ClipListPage(IReadOnlyList<ClipMeta> Items, int Total, int Page, int PageSize);

public sealed record ClipStats(int Total, int Favorites, long TotalBytes);

/// <summary>Fields a capture pipeline or an auto-clip rule may set when saving a clip.</summary>
public sealed class ClipDraft
{
    public string? Title { get; init; }
    public string? Game { get; init; }
    public ClipTrigger? Trigger { get; init; }
    public string? EventType { get; init; }
    public double? DurationSec { get; init; }
    public string? SourceName { get; init; }
    public int? AudioTracks { get; init; }

    /// <summary>Container extension without the dot; defaults to mp4.</summary>
    public string? Ext { get; init; }
}

/// <summary>Fields editable after a clip exists. Null means "leave unchanged".</summary>
public sealed class ClipUpdate
{
    public string? Title { get; init; }
    public string? Game { get; init; }
    public bool? Favorite { get; init; }
    public IReadOnlyList<string>? Tags { get; init; }
    public ClipTrigger? Trigger { get; init; }
    public string? EventType { get; init; }
    public double? DurationSec { get; init; }
    public string? ThumbnailFile { get; init; }
}
