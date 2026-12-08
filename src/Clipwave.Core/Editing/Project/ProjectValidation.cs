using System.Globalization;

namespace Clipwave.Core.Editing.Project;

/// <summary>Thrown when a project is structurally broken (it cannot be clamped into something renderable).</summary>
public sealed class ProjectValidationException : Exception
{
    public ProjectValidationException(IReadOnlyList<string> errors)
        : base("projeto inválido: " + string.Join("; ", errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>
/// Two-pass guard for .cwproj files: <see cref="Normalize"/> clamps every free numeric field
/// into its supported range, then <see cref="Validate"/> rejects what clamping cannot fix -
/// duplicate ids, unsafe paths, inverted time windows, items on the wrong kind of track.
/// </summary>
public static class ProjectValidator
{
    private static readonly HashSet<string> X264Presets = new(StringComparer.OrdinalIgnoreCase)
    {
        "ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"
    };

    /// <summary>Clamps in place, fills null collections and sorts items by start time.</summary>
    public static ClipProject Normalize(ClipProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        project.Name = string.IsNullOrWhiteSpace(project.Name) ? "Novo projeto" : project.Name.Trim();
        if (project.Name.Length > 200) project.Name = project.Name[..200];
        project.Width = Even(Math.Clamp(project.Width, ProjectLimits.MinDimension, ProjectLimits.MaxDimension));
        project.Height = Even(Math.Clamp(project.Height, ProjectLimits.MinDimension, ProjectLimits.MaxDimension));
        project.Fps = Math.Clamp(project.Fps, ProjectLimits.MinFps, ProjectLimits.MaxFps);

        if (project.Tracks is null) project.Tracks = new();
        if (project.Export is null) project.Export = new();
        project.Export.Crf = Math.Clamp(project.Export.Crf, 0, 51);
        project.Export.AudioBitrateKbps = Math.Clamp(project.Export.AudioBitrateKbps, 64, 512);
        if (!X264Presets.Contains(project.Export.Preset ?? "")) project.Export.Preset = "medium";
        if (!string.Equals(project.Export.Codec, "libx264", StringComparison.OrdinalIgnoreCase)) project.Export.Codec = "libx264";

        foreach (var track in project.Tracks)
        {
            if (track is null) continue;
            track.Volume = Math.Clamp(track.Volume, ProjectLimits.MinVolume, ProjectLimits.MaxVolume);
            if (track.Items is null) track.Items = new();
            foreach (var item in track.Items)
            {
                if (item is null) continue;
                item.SourceIn = Math.Max(0, item.SourceIn);
                item.SourceOut = Math.Max(0, item.SourceOut);
                item.TimelineStart = Math.Max(0, item.TimelineStart);
                item.Speed = Math.Clamp(item.Speed, ProjectLimits.MinSpeed, ProjectLimits.MaxSpeed);
                item.Volume = Math.Clamp(item.Volume, ProjectLimits.MinVolume, ProjectLimits.MaxVolume);
                if (item.Effects is null) item.Effects = new();
                foreach (var effect in item.Effects)
                {
                    if (effect is null) continue;
                    if (effect.Parameters is null) effect.Parameters = new();
                }

                if (item.Text is not null)
                {
                    var text = item.Text;
                    text.FontFamily = string.IsNullOrWhiteSpace(text.FontFamily) ? "Arial" : text.FontFamily;
                    text.FontSize = Math.Clamp(text.FontSize, 1, 400);
                    text.Color = string.IsNullOrWhiteSpace(text.Color) ? "#FFFFFF" : text.Color;
                    text.OutlineColor = string.IsNullOrWhiteSpace(text.OutlineColor) ? "#000000" : text.OutlineColor;
                    text.OutlineWidth = Math.Clamp(text.OutlineWidth, 0, 50);
                    text.FadeIn = Math.Max(0, text.FadeIn);
                    text.FadeOut = Math.Max(0, text.FadeOut);
                    if (text.Position is null) text.Position = new();
                    if (text.Position.X is { } x) text.Position.X = Math.Clamp(x, 0, 1);
                    if (text.Position.Y is { } y) text.Position.Y = Math.Clamp(y, 0, 1);
                    if (text.Content is null) text.Content = "";
                }

                if (item.Caption is not null)
                {
                    item.Caption.Start = Math.Max(0, item.Caption.Start);
                    item.Caption.End = Math.Max(0, item.Caption.End);
                    if (item.Caption.Text is null) item.Caption.Text = "";
                }
            }

            track.Items = track.Items.Where(item => item is not null).OrderBy(item => item.TimelineStart).ToList();
        }

        project.Tracks = project.Tracks.Where(track => track is not null).ToList();
        return project;
    }

    /// <summary>Returns every structural problem; empty means the project can be rendered.</summary>
    public static IReadOnlyList<string> Validate(ClipProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(project.Id)) errors.Add("id do projeto vazio");
        if (project.Tracks.Count > ProjectLimits.MaxTracks) errors.Add($"trilhas demais ({project.Tracks.Count} > {ProjectLimits.MaxTracks})");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(project.Id) && !ids.Add(project.Id)) errors.Add($"id duplicado: {project.Id}");

        var totalItems = 0;
        foreach (var track in project.Tracks)
        {
            if (!ids.Add(track.Id)) errors.Add($"id duplicado: {track.Id}");
            if (track.Volume is < ProjectLimits.MinVolume or > ProjectLimits.MaxVolume) errors.Add($"volume da trilha fora do intervalo: {track.Volume}");
            if (track.Items.Count > ProjectLimits.MaxItemsPerTrack) errors.Add($"itens demais na trilha {track.Name} ({track.Items.Count} > {ProjectLimits.MaxItemsPerTrack})");
            totalItems += track.Items.Count;

            foreach (var item in track.Items)
            {
                var where = $"item {item.Id} ({track.Name})";
                if (!ids.Add(item.Id)) errors.Add($"id duplicado: {item.Id}");
                if (item.SourceIn < 0 || item.TimelineStart < 0) errors.Add($"{where}: tempo negativo");
                if (item.SourceOut <= item.SourceIn) errors.Add($"{where}: SourceOut deve ser maior que SourceIn");
                if (item.Speed is < ProjectLimits.MinSpeed or > ProjectLimits.MaxSpeed) errors.Add($"{where}: velocidade fora do intervalo");
                if (item.Volume is < ProjectLimits.MinVolume or > ProjectLimits.MaxVolume) errors.Add($"{where}: volume fora do intervalo");

                foreach (var effect in item.Effects)
                {
                    if (string.IsNullOrWhiteSpace(effect.TypeId)) errors.Add($"{where}: efeito sem tipo");
                }

                switch (track.Kind)
                {
                    case TrackKind.Video:
                    case TrackKind.Audio:
                    case TrackKind.Overlay:
                        if (!ProjectPaths.IsSafeRelative(item.SourcePath)) errors.Add($"{where}: caminho de mídia inválido: {item.SourcePath ?? "(vazio)"}");
                        if (item.Text is not null || item.Caption is not null) errors.Add($"{where}: texto/legenda em trilha de mídia");
                        break;
                    case TrackKind.Text:
                        if (item.SourcePath is not null) errors.Add($"{where}: trilha de texto não aceita mídia");
                        if (item.Caption is not null) errors.Add($"{where}: legenda em trilha de texto");
                        if (item.Text is null) errors.Add($"{where}: trilha de texto exige Text");
                        else if (item.Text.Content.Length > ProjectLimits.MaxTextLength) errors.Add($"{where}: texto longo demais");
                        break;
                    case TrackKind.Captions:
                        if (item.SourcePath is not null) errors.Add($"{where}: trilha de legendas não aceita mídia");
                        if (item.Text is not null) errors.Add($"{where}: texto em trilha de legendas");
                        if (item.Caption is null) errors.Add($"{where}: trilha de legendas exige Caption");
                        else
                        {
                            if (item.Caption.End <= item.Caption.Start) errors.Add($"{where}: legenda com fim <= início");
                            if (item.Caption.Text.Length > ProjectLimits.MaxTextLength) errors.Add($"{where}: legenda longa demais");
                        }
                        break;
                }
            }
        }

        if (totalItems > ProjectLimits.MaxTotalItems) errors.Add($"itens demais no projeto ({totalItems} > {ProjectLimits.MaxTotalItems})");
        return errors;
    }

    public static void ThrowIfInvalid(ClipProject project)
    {
        var errors = Validate(project);
        if (errors.Count > 0) throw new ProjectValidationException(errors);
    }

    /// <summary>Normalize then validate; the form used by save and load.</summary>
    public static ClipProject Sanitize(ClipProject project)
    {
        Normalize(project);
        ThrowIfInvalid(project);
        return project;
    }

    private static int Even(int value) => value % 2 == 0 ? value : Math.Max(ProjectLimits.MinDimension, value - 1);

    /// <summary>Parses an invariant number or throws with the parameter name (used by the effect catalog).</summary>
    internal static double ParseNumber(string owner, string name, string? value, double fallback)
    {
        if (value is null || value.Length == 0) return fallback;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) || double.IsNaN(parsed) || double.IsInfinity(parsed))
        {
            throw new ArgumentException($"{owner}: parâmetro '{name}' não é um número válido: {value}");
        }

        return parsed;
    }
}
