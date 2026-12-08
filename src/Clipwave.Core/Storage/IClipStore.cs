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
    ClipMeta Update(string id, ClipUpdate patch);
    Task<bool> DeleteAsync(string id);
}
