using System.Text.Json.Serialization;

namespace Clipwave.Core.Editing.Project;

/// <summary>
/// A whole edit: canvas, tracks and export defaults. This is the document the editor
/// saves as <c>.cwproj</c> and the input of <c>FfmpegGraphBuilder</c>.
/// </summary>
public sealed class ClipProject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Novo projeto";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.Now;

    /// <summary>Canvas width in pixels; every segment is scaled/padded to it.</summary>
    public int Width { get; set; } = 1920;

    /// <summary>Canvas height in pixels.</summary>
    public int Height { get; set; } = 1080;

    /// <summary>Constant output frame rate.</summary>
    public int Fps { get; set; } = 60;

    /// <summary>Tracks are evaluated in list order; for video/overlay, later tracks draw on top.</summary>
    public List<TimelineTrack> Tracks { get; set; } = new();

    public ProjectExportSettings Export { get; set; } = new();

    /// <summary>End of the last item in seconds; 0 for an empty timeline.</summary>
    [JsonIgnore]
    public double Duration => Tracks.SelectMany(track => track.Items).Select(item => item.TimelineEnd).DefaultIfEmpty(0).Max();
}

/// <summary>Encoder defaults stored with the project; a render preset can override CRF and bitrate.</summary>
public sealed class ProjectExportSettings
{
    public string Codec { get; set; } = "libx264";

    /// <summary>x264 speed preset, e.g. veryfast or medium.</summary>
    public string Preset { get; set; } = "medium";

    public int Crf { get; set; } = 20;
    public int AudioBitrateKbps { get; set; } = 192;
}
