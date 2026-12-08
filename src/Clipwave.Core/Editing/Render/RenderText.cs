using System.Globalization;

namespace Clipwave.Core.Editing.Render;

/// <summary>PT-BR text for render progress: percent, fps and the ETA derived from the encoding rate.</summary>
public static class RenderText
{
    public static string Percent(double percent) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(percent, 0, 100):0}%");

    public static string Fps(double fps) =>
        fps > 0 ? string.Create(CultureInfo.InvariantCulture, $"{fps:0} fps") : "";

    /// <summary>Remaining time estimated from how much real time each encoded second cost so far.</summary>
    public static TimeSpan? EstimateRemaining(RenderProgress progress, TimeSpan elapsed)
    {
        if (progress.Processed <= TimeSpan.Zero || progress.Total <= TimeSpan.Zero || elapsed <= TimeSpan.Zero)
        {
            return null;
        }

        var encoded = progress.Processed.TotalSeconds;
        var rate = encoded / elapsed.TotalSeconds; // seconds of output per second of wall clock
        if (rate <= 0)
        {
            return null;
        }

        var remaining = Math.Max(0, progress.Total.TotalSeconds - encoded);
        return TimeSpan.FromSeconds(remaining / rate);
    }

    /// <summary><c>m:ss</c> (or <c>h:mm:ss</c> past an hour).</summary>
    public static string Short(TimeSpan value)
    {
        var span = value < TimeSpan.Zero ? TimeSpan.Zero : value;
        return span.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{span.Minutes}:{span.Seconds:00}");
    }

    public static string Eta(TimeSpan? remaining) =>
        remaining is { } value ? $"~{Short(value)} restantes" : "calculando…";

    /// <summary>One line for the progress label: <c>42% · ~0:12 restantes · 48 fps</c>.</summary>
    public static string Line(RenderProgress progress, TimeSpan elapsed)
    {
        var parts = new List<string> { Percent(progress.Percent), Eta(EstimateRemaining(progress, elapsed)) };
        var fps = Fps(progress.Fps);
        if (fps.Length > 0)
        {
            parts.Add(fps);
        }

        return string.Join(" · ", parts);
    }
}
