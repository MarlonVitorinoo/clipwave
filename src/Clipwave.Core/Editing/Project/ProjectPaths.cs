namespace Clipwave.Core.Editing.Project;

/// <summary>
/// Media paths inside a project are relative to the project file and may never climb out
/// of it: a shared .cwproj must not be able to read arbitrary files from the machine.
/// </summary>
public static class ProjectPaths
{
    /// <summary>True when the path is relative, has no traversal and no invalid characters.</summary>
    public static bool IsSafeRelative(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0'))
        {
            return false;
        }

        // Windows also accepts forward slashes; normalize before inspecting segments.
        var normalized = path.Replace('\\', '/');
        if (Path.IsPathRooted(path) || normalized.StartsWith('/') || normalized.Contains(':'))
        {
            return false;
        }

        var segments = normalized.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment == "." || segment == ".."))
        {
            return false;
        }

        var invalid = Path.GetInvalidFileNameChars();
        return segments.All(segment => segment.IndexOfAny(invalid) < 0);
    }

    /// <summary>
    /// Resolves a project-relative path against the project directory and proves the result
    /// stays inside it (a symlink or ".." smuggled in a segment cannot escape).
    /// </summary>
    public static string Resolve(string projectDirectory, string relativePath)
    {
        if (!IsSafeRelative(relativePath))
        {
            throw new ArgumentException($"caminho de mídia inválido (deve ser relativo ao projeto): {relativePath}", nameof(relativePath));
        }

        var root = Path.GetFullPath(projectDirectory);
        var resolved = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"caminho de mídia escapa da pasta do projeto: {relativePath}", nameof(relativePath));
        }

        return resolved;
    }
}
