using System.Globalization;

namespace Clipwave.Core.Editing;

/// <summary>
/// Pure trim/formatting math shared by the trim editor and the library cards.
/// Seconds are rounded to milliseconds - the precision ffmpeg consumes anyway.
/// </summary>
public static class ClipEditMath
{
    public const double MinTrimSeconds = 0.5;

    /// <summary>
    /// Normalizes a trim range into <c>[0, duration]</c> and enforces the minimum
    /// length by moving the end when possible, otherwise the start.
    /// </summary>
    public static (double Start, double End) ClampTrim(double start, double end, double duration, double minimum = MinTrimSeconds)
    {
        if (duration <= 0)
        {
            return (0, 0);
        }

        start = Math.Clamp(start, 0, duration);
        end = Math.Clamp(end, 0, duration);
        if (end < start)
        {
            end = start;
        }

        if (minimum > 0)
        {
            if (duration < minimum)
            {
                return (0, Round(duration));
            }

            if (end - start < minimum)
            {
                if (start + minimum <= duration)
                {
                    end = start + minimum;
                }
                else
                {
                    start = duration - minimum;
                    end = duration;
                }
            }
        }

        return (Round(start), Round(end));
    }

    public static bool IsValidTrim(double start, double end, double duration) =>
        start >= 0 && end <= duration + 1e-9 && end - start >= MinTrimSeconds - 1e-9;

    public static double Round(double seconds) => Math.Round(seconds, 3, MidpointRounding.AwayFromZero);

    public static string FormatTime(double seconds) => FormatTime(TimeSpan.FromSeconds(Math.Max(0, seconds)));

    /// <summary><c>m:ss</c> under an hour, <c>h:mm:ss</c> above. Whole seconds, truncated.</summary>
    public static string FormatTime(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
        {
            value = TimeSpan.Zero;
        }

        return value.TotalHours >= 1
            ? $"{(int)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}"
            : $"{value.Minutes}:{value.Seconds:00}";
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 20):0.0} MB"),
        >= 1L << 10 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0} KB"),
        _ => $"{bytes} B"
    };
}
