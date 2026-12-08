using System.Globalization;

namespace Clipwave.Core.Editing.Project;

public enum TimelineTickLevel
{
    Minor,
    Medium,
    Major
}

/// <summary>One ruler mark: position in seconds, its weight and an optional label.</summary>
public readonly record struct TimelineTick(double Seconds, TimelineTickLevel Level, string? Label);

/// <summary>
/// Pure timeline math shared by the editor UI and its tests: seconds to pixels,
/// neighbour snapping, splitting an item at the playhead and mm:ss.mmm timecodes.
/// No WPF types here, so every rule is unit-testable.
/// </summary>
public static class TimelineLayout
{
    public const double MinPixelsPerSecond = 8;
    public const double MaxPixelsPerSecond = 160;

    public static double TimeToPixels(double seconds, double pixelsPerSecond) =>
        Math.Max(0, seconds) * Math.Max(0.0001, pixelsPerSecond);

    public static double PixelsToTime(double pixels, double pixelsPerSecond) =>
        Math.Max(0, pixels) / Math.Max(0.0001, pixelsPerSecond);

    /// <summary>End of the last item; 0 when the sequence is empty.</summary>
    public static double End(IEnumerable<TimelineItem> items) =>
        items.Select(item => item.TimelineEnd).DefaultIfEmpty(0).Max();

    /// <summary>Nearest edge inside the tolerance wins; otherwise the time is returned unchanged.</summary>
    public static double Snap(double seconds, IEnumerable<double> edges, double tolerance)
    {
        if (tolerance <= 0)
        {
            return Math.Max(0, seconds);
        }

        var best = seconds;
        var bestDistance = tolerance + 1;
        foreach (var edge in edges)
        {
            var distance = Math.Abs(edge - seconds);
            if (distance <= tolerance && distance < bestDistance)
            {
                best = edge;
                bestDistance = distance;
            }
        }

        return Math.Max(0, best);
    }

    /// <summary>
    /// Snaps a moving block to neighbour edges: either its start or its end may land on an
    /// edge. Returns the snapped start (never negative).
    /// </summary>
    public static double SnapMove(double start, double duration, IEnumerable<double> edges, double tolerance)
    {
        if (tolerance <= 0)
        {
            return Math.Max(0, start);
        }

        var best = start;
        var bestDistance = tolerance + 1;
        foreach (var edge in edges)
        {
            var toStart = Math.Abs(edge - start);
            if (toStart <= tolerance && toStart < bestDistance)
            {
                best = edge;
                bestDistance = toStart;
            }

            var toEnd = Math.Abs(edge - (start + duration));
            if (toEnd <= tolerance && toEnd < bestDistance)
            {
                best = edge - duration;
                bestDistance = toEnd;
            }
        }

        return Math.Max(0, best);
    }

    /// <summary>Start and end of every item on the track except <paramref name="except"/>.</summary>
    public static IEnumerable<double> Edges(TimelineTrack track, TimelineItem? except = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        foreach (var item in track.Items)
        {
            if (ReferenceEquals(item, except))
            {
                continue;
            }

            yield return item.TimelineStart;
            yield return item.TimelineEnd;
        }
    }

    /// <summary>
    /// Ruler marks for one zoom: the base unit grows so marks never crowd, then
    /// 1x is minor, 5x is medium (labelled) and 15x/60x are major.
    /// </summary>
    public static IReadOnlyList<TimelineTick> RulerTicks(double pixelsPerSecond, double totalSeconds)
    {
        var ticks = new List<TimelineTick>();
        if (pixelsPerSecond <= 0 || totalSeconds <= 0)
        {
            return ticks;
        }

        var unit = 1d;
        while (unit * pixelsPerSecond < 22)
        {
            unit = unit switch { 1 => 5, 5 => 10, 10 => 30, 30 => 60, _ => unit * 5 };
        }

        var span = Math.Min(totalSeconds, 24 * 60 * 60);
        for (var index = 0; index * unit <= span + 1e-9; index++)
        {
            var seconds = index * unit;
            var level = index % 15 == 0
                ? TimelineTickLevel.Major
                : index % 5 == 0
                    ? TimelineTickLevel.Medium
                    : TimelineTickLevel.Minor;
            var label = index % 5 == 0 ? ClipEditMath.FormatTime(seconds) : null;
            ticks.Add(new TimelineTick(seconds, level, label));
        }

        return ticks;
    }

    /// <summary>
    /// Deterministic pseudo-waveform in 0..1 for a block: a seeded noise sequence shaped by
    /// an envelope. Step 1 has no decoded audio peaks, so the shape is stable, not random.
    /// </summary>
    public static double[] Waveform(string seed, int bars)
    {
        var values = new double[Math.Max(1, bars)];
        var hash = 2166136261u;
        foreach (var ch in seed ?? "")
        {
            hash = (hash ^ ch) * 16777619u;
        }

        var state = hash == 0 ? 1u : hash;
        for (var index = 0; index < values.Length; index++)
        {
            state = state * 1664525u + 1013904223u;
            var noise = (state >> 8) / (double)(1 << 24);
            var position = values.Length == 1 ? 0.5 : index / (double)(values.Length - 1);
            var envelope = 0.35 + 0.65 * Math.Sin(Math.PI * position);
            values[index] = Math.Clamp((0.25 + 0.75 * noise) * envelope, 0.08, 1);
        }

        return values;
    }

    /// <summary>
    /// Splits an item at a timeline position, dividing the source window at the same point.
    /// Returns null when the playhead is not strictly inside the item.
    /// </summary>
    public static (TimelineItem Left, TimelineItem Right)? Split(TimelineItem item, double playhead)
    {
        ArgumentNullException.ThrowIfNull(item);
        const double epsilon = 1e-6;
        if (playhead <= item.TimelineStart + epsilon || playhead >= item.TimelineEnd - epsilon)
        {
            return null;
        }

        var offset = (playhead - item.TimelineStart) * Math.Max(0.01, item.Speed);
        var cut = item.SourceIn + offset;
        if (cut <= item.SourceIn + epsilon || cut >= item.SourceOut - epsilon)
        {
            return null;
        }

        var left = CloneItem(item);
        left.SourceOut = cut;

        var right = CloneItem(item);
        right.Id = Guid.NewGuid().ToString("N");
        right.SourceIn = cut;
        right.TimelineStart = playhead;

        if (item.Caption is not null)
        {
            left.Caption!.End = Math.Min(left.Caption.End, offset);
            right.Caption!.Start = Math.Max(0, right.Caption.Start - offset);
            right.Caption.End = Math.Max(right.Caption.Start, right.Caption.End - offset);
        }

        return (left, right);
    }

    /// <summary><c>mm:ss.mmm</c>; minutes keep counting past 59 for long timelines.</summary>
    public static string FormatTimecode(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)span.TotalMinutes:00}:{span.Seconds:00}.{span.Milliseconds:000}";
    }

    /// <summary>Parses <c>ss</c>, <c>mm:ss</c>, <c>mm:ss.mmm</c> or <c>hh:mm:ss</c>; dot or comma decimals.</summary>
    public static bool TryParseTimecode(string? text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Replace(',', '.').Split(':');
        if (parts.Length is < 1 or > 3)
        {
            return false;
        }

        var total = 0d;
        foreach (var part in parts)
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                value < 0 || double.IsNaN(value) || double.IsInfinity(value))
            {
                return false;
            }

            total = total * 60 + value;
        }

        seconds = Math.Round(total, 3, MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>Deep copy of an item (effects, parameters, text, caption) without changing its id.</summary>
    public static TimelineItem CloneItem(TimelineItem item) => new()
    {
        Id = item.Id,
        SourcePath = item.SourcePath,
        SourceIn = item.SourceIn,
        SourceOut = item.SourceOut,
        TimelineStart = item.TimelineStart,
        Speed = item.Speed,
        Volume = item.Volume,
        Muted = item.Muted,
        Effects = item.Effects.Select(effect => new EffectInstance
        {
            TypeId = effect.TypeId,
            Enabled = effect.Enabled,
            Parameters = new Dictionary<string, string>(effect.Parameters)
        }).ToList(),
        Text = item.Text is null
            ? null
            : new TextOverlay
            {
                Content = item.Text.Content,
                FontFamily = item.Text.FontFamily,
                FontSize = item.Text.FontSize,
                Color = item.Text.Color,
                OutlineColor = item.Text.OutlineColor,
                OutlineWidth = item.Text.OutlineWidth,
                Position = new TextPosition
                {
                    Preset = item.Text.Position.Preset,
                    X = item.Text.Position.X,
                    Y = item.Text.Position.Y
                },
                FadeIn = item.Text.FadeIn,
                FadeOut = item.Text.FadeOut,
                Shadow = item.Text.Shadow
            },
        Caption = item.Caption is null
            ? null
            : new CaptionSegment { Start = item.Caption.Start, End = item.Caption.End, Text = item.Caption.Text }
    };
}
