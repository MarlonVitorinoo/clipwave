using System.Text.Json.Serialization;

namespace Clipwave.Core.Editing.Project;

/// <summary>
/// One entry on a track. For media items <see cref="SourceIn"/>..<see cref="SourceOut"/> is a
/// window into the source file and <see cref="Speed"/> scales it. For text/caption items there
/// is no source file: the window is measured directly on the timeline and speed is ignored.
/// </summary>
public sealed class TimelineItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Project-relative media path; null for text and caption items.</summary>
    public string? SourcePath { get; set; }

    public double SourceIn { get; set; }
    public double SourceOut { get; set; }
    public double TimelineStart { get; set; }

    /// <summary>0.25x to 4x. Video uses setpts, audio an atempo chain.</summary>
    public double Speed { get; set; } = 1;

    /// <summary>Item volume in percent (0-200).</summary>
    public double Volume { get; set; } = 100;

    /// <summary>Off: the item is neither drawn nor mixed (text/captions are not burned either).</summary>
    public bool Muted { get; set; }

    public List<EffectInstance> Effects { get; set; } = new();

    public TextOverlay? Text { get; set; }

    /// <summary>Times are relative to <see cref="TimelineStart"/>.</summary>
    public CaptionSegment? Caption { get; set; }

    /// <summary>On-timeline length in seconds (source window divided by speed for media items).</summary>
    [JsonIgnore]
    public double Duration
    {
        get
        {
            var window = Math.Max(0, SourceOut - SourceIn);
            if (SourcePath is null)
            {
                return Math.Max(window, Caption?.End ?? 0);
            }

            return window / Math.Max(0.01, Speed);
        }
    }

    [JsonIgnore]
    public double TimelineEnd => TimelineStart + Duration;
}

/// <summary>A named ffmpeg effect with its parameters; see <c>EffectPresets</c> for the catalog.</summary>
public sealed class EffectInstance
{
    public string TypeId { get; set; } = "";

    /// <summary>Off keeps the effect (and its parameters) but emits no filters.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Parameter values are invariant-culture strings ("0.5", "#00ff00").</summary>
    public Dictionary<string, string> Parameters { get; set; } = new();
}

/// <summary>A styled text overlay rendered through the ASS subtitle file.</summary>
public sealed class TextOverlay
{
    public string Content { get; set; } = "";
    public string FontFamily { get; set; } = "Arial";
    public int FontSize { get; set; } = 48;

    /// <summary>#RRGGBB or #AARRGGBB.</summary>
    public string Color { get; set; } = "#FFFFFF";

    public string OutlineColor { get; set; } = "#000000";
    public double OutlineWidth { get; set; } = 2;
    public TextPosition Position { get; set; } = new();

    /// <summary>Seconds; capped to the item duration when the ASS file is written.</summary>
    public double FadeIn { get; set; }

    public double FadeOut { get; set; }
    public bool Shadow { get; set; }
}

/// <summary>Where the overlay sits: a nine-way preset, optionally overridden by a normalized point.</summary>
public sealed class TextPosition
{
    public TextPositionPreset Preset { get; set; } = TextPositionPreset.Bottom;

    /// <summary>0-1 across the canvas; when both X and Y are set they win over the preset margins.</summary>
    public double? X { get; set; }

    public double? Y { get; set; }
}

public enum TextPositionPreset
{
    TopLeft,
    Top,
    TopRight,
    CenterLeft,
    Center,
    CenterRight,
    BottomLeft,
    Bottom,
    BottomRight
}

/// <summary>One subtitle line; times in seconds.</summary>
public sealed class CaptionSegment
{
    public double Start { get; set; }
    public double End { get; set; }
    public string Text { get; set; } = "";

    public double Duration => Math.Max(0, End - Start);
}
