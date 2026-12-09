using Clipwave.Core.Models;

namespace Clipwave.Core.Storage;

public interface IClipStore
{
    /// <summary>Raised after a clip is added, updated or deleted.</summary>
    event Action? Changed;

    string ClipsDirectory { get; }

    Task<ClipMeta> AddAsync(ClipDraft draft, Stream content, CancellationToken cancellationToken = default);
    ClipListPage List(ClipFilter? filter = null);
    ClipStats Stats();
    ClipMeta? Get(string id);
    string? GetFilePath(string id);

    /// <summary>Distinct non-empty game names, case-insensitive, sorted.</summary>
    IReadOnlyList<string> ListGames();

    /// <summary>Absolute folder of a game's clips (not created); always inside <see cref="ClipsDirectory"/>.</summary>
    string GetGameFolderPath(string? game);

    ClipMeta Update(string id, ClipUpdate patch);

    /// <summary>Atomically rewrites a clip's media file (trim replace) and refreshes size/duration.</summary>
    Task<ClipMeta> ReplaceMediaAsync(string id, Stream content, double? durationSec = null, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string id);
}
