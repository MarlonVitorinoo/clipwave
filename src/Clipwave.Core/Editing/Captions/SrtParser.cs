using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Captions;

/// <summary>
/// Reads and writes SubRip (.srt): multiline text, comma or dot milliseconds, optional hour
/// field, BOM and CRLF tolerated. Blocks without a valid time line are skipped, so a stray
/// header does not abort an import.
/// </summary>
public static class SrtParser
{
    private static readonly Regex TimeLine = new(
        @"^\s*(?:(\d{1,3}):)?(\d{1,2}):(\d{1,2})[,.](\d{1,3})\s*-->\s*(?:(\d{1,3}):)?(\d{1,2}):(\d{1,2})[,.](\d{1,3})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<CaptionSegment> Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var segments = new List<CaptionSegment>();
        foreach (var block in Blocks(content))
        {
            var timeIndex = block.FindIndex(line => TimeLine.IsMatch(line));
            if (timeIndex < 0) continue;

            var match = TimeLine.Match(block[timeIndex]);
            var start = Seconds(match, 1);
            var end = Seconds(match, 5);
            if (end <= start) continue;

            var text = string.Join("\n", block.Skip(timeIndex + 1)).TrimEnd();
            if (text.Length == 0) continue;
            segments.Add(new CaptionSegment { Start = start, End = end, Text = text });
        }

        return segments;
    }

    public static IReadOnlyList<CaptionSegment> ParseFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    public static string Write(IEnumerable<CaptionSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var builder = new StringBuilder();
        var index = 1;
        foreach (var segment in segments.OrderBy(segment => segment.Start))
        {
            builder.AppendLine(index.ToString(CultureInfo.InvariantCulture));
            builder.AppendLine(CultureInfo.InvariantCulture, $"{Timecode(segment.Start)} --> {Timecode(segment.End)}");
            builder.AppendLine(segment.Text.Replace("\r\n", "\n").Replace('\r', '\n'));
            builder.AppendLine();
            index++;
        }

        return builder.ToString();
    }

    /// <summary>
    /// Turns parsed subtitles into a ready Captions track: each segment becomes an item starting
    /// at its time, with the caption window relative to the item.
    /// </summary>
    public static TimelineTrack ToTrack(IEnumerable<CaptionSegment> segments, string name = "Legendas")
    {
        ArgumentNullException.ThrowIfNull(segments);
        var track = new TimelineTrack { Kind = TrackKind.Captions, Name = name };
        foreach (var segment in segments)
        {
            var duration = Math.Max(0.04, segment.Duration);
            track.Items.Add(new TimelineItem
            {
                TimelineStart = segment.Start,
                SourceIn = 0,
                SourceOut = duration,
                Caption = new CaptionSegment { Start = 0, End = duration, Text = segment.Text }
            });
        }

        return track;
    }

    /// <summary>SRT timestamp <c>HH:MM:SS,mmm</c>.</summary>
    public static string Timecode(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
        var total = (long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero);
        var ms = total % 1000;
        var s = total / 1000 % 60;
        var m = total / 60000 % 60;
        var h = total / 3600000;
        return string.Create(CultureInfo.InvariantCulture, $"{h:00}:{m:00}:{s:00},{ms:000}");
    }

    private static List<List<string>> Blocks(string content)
    {
        var text = content.Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];

        var blocks = new List<List<string>>();
        var current = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (current.Count > 0)
                {
                    blocks.Add(current);
                    current = new List<string>();
                }
            }
            else
            {
                current.Add(line);
            }
        }

        if (current.Count > 0) blocks.Add(current);
        return blocks;
    }

    /// <summary>Groups 1-4 are the start timestamp, 5-8 the end.</summary>
    private static double Seconds(Match match, int firstGroup)
    {
        var hours = match.Groups[firstGroup].Success ? int.Parse(match.Groups[firstGroup].Value, CultureInfo.InvariantCulture) : 0;
        var minutes = int.Parse(match.Groups[firstGroup + 1].Value, CultureInfo.InvariantCulture);
        var seconds = int.Parse(match.Groups[firstGroup + 2].Value, CultureInfo.InvariantCulture);
        var fraction = match.Groups[firstGroup + 3].Value.PadRight(3, '0');
        var milliseconds = int.Parse(fraction, CultureInfo.InvariantCulture);
        return (hours * 3600) + (minutes * 60) + seconds + (milliseconds / 1000.0);
    }
}
