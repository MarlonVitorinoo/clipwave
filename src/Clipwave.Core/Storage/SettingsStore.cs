using System.Text.Json;
using System.Text.Json.Nodes;
using Clipwave.Core.Models;

namespace Clipwave.Core.Storage;

/// <summary>
/// JSON-backed settings at a given file path. Writes are atomic (tmp file + rename)
/// so a crash never leaves a half-written file; unreadable files fall back to defaults.
/// </summary>
public sealed class SettingsStore : ISettingsStore
{
    private readonly object _gate = new();
    private AppSettings _settings;

    public SettingsStore(string filePath)
    {
        FilePath = filePath;
        _settings = Load();
    }

    public string FilePath { get; }

    public AppSettings Current
    {
        get
        {
            lock (_gate)
            {
                return Clone(_settings);
            }
        }
    }

    public event Action<AppSettings>? Changed;

    public AppSettings Patch(object patch)
    {
        var node = JsonSerializer.SerializeToNode(patch, patch.GetType(), JsonDefaults.Options)
                   ?? throw new ArgumentException("patch serialized to nothing", nameof(patch));
        return Patch(node);
    }

    public AppSettings Patch(JsonNode patch)
    {
        lock (_gate)
        {
            var current = JsonSerializer.SerializeToNode(_settings, JsonDefaults.Options)
                          ?? throw new InvalidOperationException("settings did not serialize");
            var merged = Merge(current, patch);
            var next = merged.Deserialize<AppSettings>(JsonDefaults.Options)
                       ?? throw new ArgumentException("patch did not produce valid settings", nameof(patch));
            SettingsValidation.Validate(next);
            return Commit(next);
        }
    }

    public AppSettings Reset()
    {
        lock (_gate)
        {
            return Commit(AppSettings.CreateDefault());
        }
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return AppSettings.CreateDefault();
            }

            var stored = JsonNode.Parse(File.ReadAllText(FilePath))
                         ?? throw new JsonException("empty settings file");
            var defaults = JsonSerializer.SerializeToNode(AppSettings.CreateDefault(), JsonDefaults.Options)!;
            var merged = Merge(defaults, stored);
            var settings = merged.Deserialize<AppSettings>(JsonDefaults.Options)
                           ?? throw new JsonException("settings did not deserialize");
            SettingsValidation.Validate(settings);
            return settings;
        }
        catch
        {
            // A corrupt or out-of-range file must never block startup.
            return AppSettings.CreateDefault();
        }
    }

    private AppSettings Commit(AppSettings next)
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(next, JsonDefaults.Options));
        File.Move(tmp, FilePath, overwrite: true);

        _settings = next;
        var snapshot = Clone(next);
        Changed?.Invoke(snapshot);
        return snapshot;
    }

    /// <summary>Recursively merges <paramref name="patch"/> over <paramref name="baseNode"/>; arrays and primitives replace.</summary>
    private static JsonNode Merge(JsonNode baseNode, JsonNode patchNode)
    {
        if (baseNode is JsonObject baseObject && patchNode is JsonObject patchObject)
        {
            foreach (var (key, value) in patchObject)
            {
                if (value is null)
                {
                    continue;
                }

                if (baseObject.TryGetPropertyValue(key, out var existing) && existing is JsonObject && value is JsonObject)
                {
                    Merge(existing, value);
                }
                else
                {
                    baseObject[key] = value.DeepClone();
                }
            }

            return baseObject;
        }

        return patchNode.DeepClone();
    }

    private static AppSettings Clone(AppSettings settings) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, JsonDefaults.Options), JsonDefaults.Options)!;
}
