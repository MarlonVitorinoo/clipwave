using System.Globalization;
using System.Text;
using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Captions;

/// <summary>
/// Writes the ASS subtitle file burned by libass: caption segments use the Default style,
/// text overlays get inline override tags (font, size, colour, outline, shadow, fade,
/// alignment/position) so every overlay can look different.
/// </summary>
public static class AssWriter
{
    public const string DefaultStyle = "Default";

    public static bool HasSubtitles(ClipProject project) => Collect(project).Count > 0;

    public static string Write(ClipProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var events = Collect(project);

        var builder = new StringBuilder();
        builder.AppendLine("[Script Info]");
        builder.AppendLine("ScriptType: v4.00+");
        builder.AppendLine(CultureInfo.InvariantCulture, $"PlayResX: {project.Width}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"PlayResY: {project.Height}");
        builder.AppendLine("WrapStyle: 0");
        builder.AppendLine("ScaledBorderAndShadow: yes");
        builder.AppendLine("YCbCr Matrix: TV.709");
        builder.AppendLine();
        builder.AppendLine("[V4+ Styles]");
        builder.AppendLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
        builder.AppendLine("Style: Default,Arial,48,&H00FFFFFF,&H000000FF,&H00000000,&H80000000,0,0,0,0,100,100,0,0,1,2,1,2,20,20,20,1");
        builder.AppendLine();
        builder.AppendLine("[Events]");
        builder.AppendLine("Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");
        foreach (var entry in events.OrderBy(e => e.Start).ThenBy(e => e.End))
        {
            builder.AppendLine(CultureInfo.InvariantCulture,
                $"Dialogue: 0,{Timecode(entry.Start)},{Timecode(entry.End)},{DefaultStyle},,0,0,0,,{entry.Text}");
        }

        return builder.ToString();
    }

    /// <summary>ASS timestamp <c>H:MM:SS.cc</c> (centiseconds).</summary>
    public static string Timecode(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
        var total = (long)Math.Round(seconds * 100, MidpointRounding.AwayFromZero);
        var cs = total % 100;
        var s = total / 100 % 60;
        var m = total / 6000 % 60;
        var h = total / 360000;
        return string.Create(CultureInfo.InvariantCulture, $"{h}:{m:00}:{s:00}.{cs:00}");
    }

    /// <summary>#RRGGBB (or #AARRGGBB) to ASS <c>&amp;HAABBGGRR</c>; ASS alpha is 0 = opaque.</summary>
    public static string ToAssColor(string? hex)
    {
        var value = (hex ?? "").Trim();
        if (value.StartsWith('#')) value = value[1..];

        byte alpha = 0;
        if (value.Length == 8)
        {
            if (!byte.TryParse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out alpha))
            {
                throw new FormatException($"cor inválida: {hex}");
            }

            value = value[2..];
        }

        if (value.Length != 6 || !uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            throw new FormatException($"cor inválida: {hex}");
        }

        var red = (byte)(rgb >> 16);
        var green = (byte)(rgb >> 8);
        var blue = (byte)rgb;
        return string.Create(CultureInfo.InvariantCulture, $"&H{alpha:X2}{blue:X2}{green:X2}{red:X2}");
    }

    /// <summary>Escapes ASS control characters: braces are literal, line breaks become \N.</summary>
    public static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Replace("{", "\\{")
            .Replace("}", "\\}")
            .Replace("\n", "\\N");
    }

    private static List<AssEvent> Collect(ClipProject project)
    {
        var events = new List<AssEvent>();
        foreach (var track in project.Tracks)
        {
            if (track.Muted) continue;
            foreach (var item in track.Items)
            {
                if (item.Muted) continue;
                if (track.Kind == TrackKind.Captions && item.Caption is { } caption)
                {
                    var start = item.TimelineStart + caption.Start;
                    var end = item.TimelineStart + caption.End;
                    if (end > start && !string.IsNullOrWhiteSpace(caption.Text))
                    {
                        events.Add(new AssEvent(start, end, Escape(caption.Text)));
                    }
                }
                else if (track.Kind == TrackKind.Text && item.Text is { } text)
                {
                    var start = item.TimelineStart;
                    var end = start + item.Duration;
                    if (end > start && !string.IsNullOrWhiteSpace(text.Content))
                    {
                        events.Add(new AssEvent(start, end, Tags(text, item.Duration, project) + Escape(text.Content)));
                    }
                }
            }
        }

        return events;
    }

    private static string Tags(TextOverlay text, double duration, ClipProject project)
    {
        var parts = new List<string> { $"\\an{Alignment(text.Position.Preset)}" };
        if (text.Position.X is { } x && text.Position.Y is { } y)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"\\pos({x * project.Width:0.#},{y * project.Height:0.#})"));
        }

        parts.Add($"\\fn{text.FontFamily}");
        parts.Add(string.Create(CultureInfo.InvariantCulture, $"\\fs{text.FontSize}"));
        parts.Add($"\\c{ToAssColor(text.Color)}&");
        parts.Add($"\\3c{ToAssColor(text.OutlineColor)}&");
        parts.Add(string.Create(CultureInfo.InvariantCulture, $"\\bord{text.OutlineWidth:0.##}"));
        parts.Add($"\\shad{(text.Shadow ? 2 : 0)}");

        var fadeIn = Math.Min(Math.Max(0, text.FadeIn), duration);
        var fadeOut = Math.Min(Math.Max(0, text.FadeOut), duration);
        if (fadeIn > 0 || fadeOut > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"\\fad({fadeIn * 1000:0},{fadeOut * 1000:0})"));
        }

        return "{" + string.Concat(parts) + "}";
    }

    /// <summary>Numpad alignment used by ASS: 1 bottom-left ... 9 top-right.</summary>
    private static int Alignment(TextPositionPreset preset) => preset switch
    {
        TextPositionPreset.TopLeft => 7,
        TextPositionPreset.Top => 8,
        TextPositionPreset.TopRight => 9,
        TextPositionPreset.CenterLeft => 4,
        TextPositionPreset.Center => 5,
        TextPositionPreset.CenterRight => 6,
        TextPositionPreset.BottomLeft => 1,
        TextPositionPreset.Bottom => 2,
        TextPositionPreset.BottomRight => 3,
        _ => 2
    };

    private readonly record struct AssEvent(double Start, double End, string Text);
}
