using System.Globalization;

namespace Clipwave.Core.Editing.Render;

/// <summary>
/// State fed by ffmpeg's <c>-progress pipe:1</c> output. Each line is <c>key=value</c>;
/// unknown keys are ignored so a newer ffmpeg cannot break parsing.
/// Note: <c>out_time_ms</c> is historically microseconds, not milliseconds.
/// </summary>
public sealed class FfmpegProgress
{
    public TimeSpan OutTime { get; private set; }
    public int Frame { get; private set; }
    public double Fps { get; private set; }
    public double Speed { get; private set; }
    public bool IsFinished { get; private set; }

    /// <summary>Applies one line; false when the line is not progress data.</summary>
    public bool Apply(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        var separator = line.IndexOf('=');
        if (separator <= 0) return false;

        var key = line[..separator].Trim();
        var value = line[(separator + 1)..].Trim();
        switch (key)
        {
            case "out_time_ms":
            case "out_time_us":
                if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var microseconds) && microseconds >= 0)
                {
                    OutTime = TimeSpan.FromMicroseconds(microseconds);
                }

                return true;
            case "out_time":
                if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var parsed) && parsed >= TimeSpan.Zero)
                {
                    OutTime = parsed;
                }

                return true;
            case "frame":
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frame))
                {
                    Frame = frame;
                }

                return true;
            case "fps":
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var fps))
                {
                    Fps = fps;
                }

                return true;
            case "speed":
                if (double.TryParse(value.TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var speed))
                {
                    Speed = speed;
                }

                return true;
            case "progress":
                IsFinished = string.Equals(value, "end", StringComparison.OrdinalIgnoreCase);
                return true;
            default:
                return false;
        }
    }
}
