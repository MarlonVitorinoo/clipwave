using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Render;

/// <summary>
/// Builds the short draft render behind "Prévia renderizada": the project is sliced around the
/// playhead (±3 s), every item window is trimmed to the slice and the canvas drops to 480p,
/// at most 30 fps, with an ultrafast/high-CRF encoder so the preview comes back fast.
/// </summary>
public static class PreviewRenderPlan
{
    public const double RadiusSeconds = 3;
    public const int TargetHeight = 480;
    public const int DraftCrf = 30;

    /// <summary>Null when the timeline is empty or the slice would have no visible length.</summary>
    public static (ClipProject Project, double From, double To)? Build(ClipProject project, double playhead)
    {
        ArgumentNullException.ThrowIfNull(project);
        var duration = project.Duration;
        if (duration <= 0.05)
        {
            return null;
        }

        var from = Math.Clamp(playhead - RadiusSeconds, 0, duration);
        var to = Math.Clamp(playhead + RadiusSeconds, 0, duration);
        if (to - from < 0.25)
        {
            return null;
        }

        var draft = Slice(project, from, to);
        if (!draft.Tracks.SelectMany(track => track.Items).Any())
        {
            return null;
        }

        var height = Even(Math.Min(TargetHeight, Math.Max(ProjectLimits.MinDimension, project.Height)));
        var width = Even(Math.Clamp(
            (int)Math.Round(project.Width * (height / (double)Math.Max(1, project.Height))),
            ProjectLimits.MinDimension,
            ProjectLimits.MaxDimension));
        draft.Width = width;
        draft.Height = height;
        draft.Fps = Math.Min(project.Fps, 30);
        draft.Export.Crf = DraftCrf;
        draft.Export.Preset = "ultrafast";
        draft.Export.AudioBitrateKbps = 128;
        return (draft, from, to);
    }

    /// <summary>
    /// Copy of the project restricted to <paramref name="from"/>..<paramref name="to"/>: items are
    /// cut, media source windows trimmed (respecting speed), captions clipped and everything
    /// shifted so the slice starts at zero. Ids are regenerated so the copy stays a valid project.
    /// </summary>
    public static ClipProject Slice(ClipProject project, double from, double to)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (!(to > from))
        {
            throw new ArgumentException("fim do trecho deve ser maior que o início", nameof(to));
        }

        var slice = new ClipProject
        {
            Name = project.Name,
            Width = project.Width,
            Height = project.Height,
            Fps = project.Fps,
            Export = new ProjectExportSettings
            {
                Codec = project.Export.Codec,
                Preset = project.Export.Preset,
                Crf = project.Export.Crf,
                AudioBitrateKbps = project.Export.AudioBitrateKbps
            }
        };

        foreach (var track in project.Tracks)
        {
            var copy = new TimelineTrack
            {
                Kind = track.Kind,
                Name = track.Name,
                Muted = track.Muted,
                Volume = track.Volume,
                AudioRole = track.AudioRole,
                DuckToVoice = track.DuckToVoice
            };

            foreach (var item in track.Items)
            {
                var start = Math.Max(from, item.TimelineStart);
                var end = Math.Min(to, item.TimelineEnd);
                if (end - start <= 1e-6)
                {
                    continue;
                }

                var sliced = SliceItem(item, start, end, start - from);
                if (sliced is not null)
                {
                    copy.Items.Add(sliced);
                }
            }

            if (copy.Items.Count > 0)
            {
                slice.Tracks.Add(copy);
            }
        }

        return slice;
    }

    private static TimelineItem? SliceItem(TimelineItem item, double start, double end, double timelineStart)
    {
        var copy = TimelineLayout.CloneItem(item);
        copy.Id = Guid.NewGuid().ToString("N");
        copy.TimelineStart = timelineStart;

        if (item.SourcePath is null)
        {
            var offset = start - item.TimelineStart;
            var length = end - start;
            copy.SourceIn = 0;
            copy.SourceOut = length;
            if (item.Caption is { } caption)
            {
                var captionStart = Math.Max(caption.Start, offset);
                var captionEnd = Math.Min(caption.End, offset + length);
                if (captionEnd - captionStart <= 1e-6)
                {
                    return null;
                }

                copy.Caption = new CaptionSegment
                {
                    Start = captionStart - offset,
                    End = captionEnd - offset,
                    Text = caption.Text
                };
                copy.SourceOut = Math.Max(copy.SourceOut, copy.Caption.End);
            }

            return copy;
        }

        var speed = Math.Max(0.01, item.Speed);
        copy.SourceIn = item.SourceIn + (start - item.TimelineStart) * speed;
        copy.SourceOut = item.SourceOut - (item.TimelineEnd - end) * speed;
        return copy.SourceOut - copy.SourceIn <= 1e-6 ? null : copy;
    }

    private static int Even(int value) =>
        Math.Clamp((int)Math.Round(value / 2.0, MidpointRounding.AwayFromZero) * 2, ProjectLimits.MinDimension, ProjectLimits.MaxDimension);
}
