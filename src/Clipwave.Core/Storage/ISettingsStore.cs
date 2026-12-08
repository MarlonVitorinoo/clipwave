using System.Text.Json.Nodes;
using Clipwave.Core.Models;

namespace Clipwave.Core.Storage;

public interface ISettingsStore
{
    string FilePath { get; }
    AppSettings Current { get; }
    event Action<AppSettings>? Changed;

    /// <summary>Partial update: merges only the provided sections/keys.</summary>
    AppSettings Patch(object patch);

    AppSettings Patch(JsonNode patch);
    AppSettings Reset();
}
