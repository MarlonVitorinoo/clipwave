namespace Clipwave.Core.Editing.Render;

/// <summary>
/// Export target: resolution, frame rate, bitrate ceiling (8-50 Mbps) and CRF quality
/// (16 = high, 20 = balanced, 23 = small). The project canvas is composed first and the
/// result is scaled to the preset only when the sizes differ.
/// </summary>
public sealed record RenderPreset(string Name, int Width, int Height, int Fps, int VideoBitrateKbps, int Crf)
{
    public static RenderPreset FullHd60 { get; } = new("1080p60", 1920, 1080, 60, 12_000, 20);
    public static RenderPreset QuadHd60 { get; } = new("1440p60", 2560, 1440, 60, 24_000, 20);
    public static RenderPreset UltraHd60 { get; } = new("4K60", 3840, 2160, 60, 50_000, 20);
    public static RenderPreset Hd30 { get; } = new("720p30", 1280, 720, 30, 8_000, 23);

    public static IReadOnlyList<RenderPreset> All { get; } = new[] { FullHd60, QuadHd60, UltraHd60, Hd30 };

    public RenderPreset WithCrf(int crf) => this with { Crf = crf };
}
