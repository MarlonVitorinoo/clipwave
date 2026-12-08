using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Render;

/// <summary>
/// Pure decisions of the export panel: which preset a project maps to, how CRF is bounded,
/// the safe output file name and where the file lands.
/// </summary>
public static class ExportPlan
{
    public static int ClampCrf(int crf) => Math.Clamp(crf, 0, 51);

    /// <summary>Named preset (720p30, 1080p60, 1440p60, 4K60) or the 1080p60 default.</summary>
    public static RenderPreset Preset(string? name) =>
        RenderPreset.All.FirstOrDefault(preset => string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? RenderPreset.FullHd60;

    /// <summary>The preset that matches the project canvas; the closest one when nothing matches exactly.</summary>
    public static RenderPreset ForProject(ClipProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var exact = RenderPreset.All.FirstOrDefault(preset =>
            preset.Width == project.Width && preset.Height == project.Height && preset.Fps == project.Fps);
        if (exact is not null)
        {
            return exact;
        }

        var aspect = project.Width / (double)Math.Max(1, project.Height);
        return RenderPreset.All
            .OrderBy(preset => Math.Abs(preset.Width / (double)preset.Height - aspect))
            .ThenBy(preset => Math.Abs(preset.Fps - project.Fps))
            .First();
    }

    /// <summary>Display order of the export presets: smallest target first.</summary>
    public static IReadOnlyList<RenderPreset> Options { get; } =
        RenderPreset.All.OrderBy(preset => preset.Width).ToList();

    /// <summary>Trims, drops invalid characters and forces the .mp4 extension.</summary>
    public static string FileName(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4];
        }

        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(trimmed.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray()).Trim(' ', '.', '-');
        return (clean.Length == 0 ? "clipwave" : clean) + ".mp4";
    }

    /// <summary>Full output path; the folder is created by the caller/renderer.</summary>
    public static string OutputPath(string folder, string? fileName)
    {
        var directory = string.IsNullOrWhiteSpace(folder)
            ? throw new ArgumentException("pasta de destino vazia", nameof(folder))
            : Path.GetFullPath(folder);
        return Path.Combine(directory, FileName(fileName));
    }
}
