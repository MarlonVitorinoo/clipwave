using System.Text.Json;
using Clipwave.Core.Storage;

namespace Clipwave.Core.Editing.Project;

/// <summary>
/// The .cwproj document format: camelCase JSON (same dialect as settings), sanitized on both
/// ends and written atomically so a crash never truncates a project.
/// </summary>
public static class ClipProjectJson
{
    public const string Extension = ".cwproj";

    public static JsonSerializerOptions Options { get; } = JsonDefaults.Create();

    public static string Serialize(ClipProject project) => JsonSerializer.Serialize(project, Options);

    /// <summary>Parses, clamps and validates; throws <see cref="ProjectValidationException"/> when broken.</summary>
    public static ClipProject Deserialize(string json)
    {
        var project = JsonSerializer.Deserialize<ClipProject>(json, Options)
                      ?? throw new JsonException("arquivo de projeto vazio");
        return ProjectValidator.Sanitize(project);
    }

    /// <summary>Sanitizes (in place), then writes atomically. Throws when the project is invalid.</summary>
    public static void Save(ClipProject project, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var sanitized = ProjectValidator.Sanitize(project);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        AtomicFile.WriteAllText(path, Serialize(sanitized));
    }

    public static ClipProject Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Deserialize(File.ReadAllText(path));
    }

    /// <summary>Autosave: atomic like <see cref="Save"/> but reports failure instead of throwing.</summary>
    public static bool TryAutosave(ClipProject project, string path, out string? error)
    {
        try
        {
            Save(project, path);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
