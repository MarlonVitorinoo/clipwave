using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;

namespace Clipwave.Tests;

/// <summary>
/// Small builders for project-model tests. Media paths are fake: the graph compiler is pure
/// and never touches the filesystem, so no file has to exist.
/// </summary>
internal static class TestProjects
{
    public const string MediaDirectory = @"D:\ClipwaveMedia";

    public static ClipProject Project(int width = 1920, int height = 1080, int fps = 60) =>
        new() { Name = "teste", Width = width, Height = height, Fps = fps };

    public static ClipProject With(this ClipProject project, TimelineTrack track)
    {
        project.Tracks.Add(track);
        return project;
    }

    public static TimelineTrack Track(TrackKind kind, string? name = null, params TimelineItem[] items) =>
        new() { Kind = kind, Name = name ?? kind.ToString(), Items = items.ToList() };

    public static TimelineItem Media(string path, double sourceIn, double sourceOut, double at = 0, double speed = 1) =>
        new() { SourcePath = path, SourceIn = sourceIn, SourceOut = sourceOut, TimelineStart = at, Speed = speed };

    public static TimelineItem Text(string content, double at, double duration, Action<TextOverlay>? configure = null)
    {
        var overlay = new TextOverlay { Content = content };
        configure?.Invoke(overlay);
        return new TimelineItem { TimelineStart = at, SourceIn = 0, SourceOut = duration, Text = overlay };
    }

    public static TimelineItem Caption(double at, double start, double end, string text) =>
        new()
        {
            TimelineStart = at,
            SourceIn = 0,
            SourceOut = end,
            Caption = new CaptionSegment { Start = start, End = end, Text = text }
        };

    public static FfmpegGraphOptions Options(string output = @"D:\out\render.mp4") => new()
    {
        OutputPath = output,
        MediaBaseDirectory = MediaDirectory
    };
}
