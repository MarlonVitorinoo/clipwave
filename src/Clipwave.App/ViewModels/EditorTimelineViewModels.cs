using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Clipwave.Core.Editing.Project;
using Clipwave.Core.Models;

namespace Clipwave.App.ViewModels;

/// <summary>One row of the media bin: a library clip or a file imported into the workspace.</summary>
public sealed partial class MediaBinItemViewModel : ObservableObject
{
    public MediaBinItemViewModel(
        string absolutePath,
        string relativePath,
        string title,
        string? game,
        double durationSeconds,
        bool fromLibrary)
    {
        AbsolutePath = absolutePath;
        RelativePath = relativePath;
        Title = title;
        GameLabel = string.IsNullOrWhiteSpace(game) ? "Sem jogo" : game.Trim();
        _durationSeconds = durationSeconds;
        FromLibrary = fromLibrary;
    }

    public string AbsolutePath { get; }

    /// <summary>Path relative to the Clipwave data root; what the project stores.</summary>
    public string RelativePath { get; }

    public string Title { get; }

    public string GameLabel { get; }

    public bool FromLibrary { get; }

    public ImageSource? Thumbnail { get; init; }

    [ObservableProperty]
    private double _durationSeconds;

    public string DurationLabel => DurationSeconds > 0 ? TimelineLayout.FormatTimecode(DurationSeconds) : "--:--";

    partial void OnDurationSecondsChanged(double value) => OnPropertyChanged(nameof(DurationLabel));

    public bool Matches(string needle) =>
        Title.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
        GameLabel.Contains(needle, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Colours for one track family, straight from the Midnight Wave palette.</summary>
public sealed record TrackPalette(Brush Accent, Brush Fill, Brush Wave);

public static class EditorPalette
{
    public static readonly TrackPalette Video = Make("#8B5CF6", "#2E1A1726", "#8B5CF6");
    public static readonly TrackPalette Game = Make("#5EEAD4", "#FF122320", "#5EEAD4");
    public static readonly TrackPalette Microphone = Make("#FF9C9C", "#FF2A171D", "#FF9C9C");
    public static readonly TrackPalette Music = Make("#F45C9A", "#FF251725", "#F45C9A");
    public static readonly TrackPalette Text = Make("#C93D7E", "#FF261724", "#C93D7E");
    public static readonly TrackPalette Other = Make("#8B84A3", "#FF1D1A26", "#8B84A3");

    /// <summary>Subtle zebra wash for alternating lanes and headers.</summary>
    public static readonly Brush Zebra = Frozen("#08FFFFFF");

    public static readonly Brush LaneEven = Frozen("#FF0B0A10");
    public static readonly Brush LaneOdd = Frozen("#FF0E0D14");
    public static readonly Brush HeaderEven = Frozen("#FF11101A");
    public static readonly Brush HeaderOdd = Frozen("#FF151320");

    public static TrackPalette ForTrack(TimelineTrack track) => track.Kind switch
    {
        TrackKind.Video => Video,
        TrackKind.Text or TrackKind.Captions => Text,
        TrackKind.Overlay => Music,
        _ => track.AudioRole switch
        {
            AudioTrackRole.Game => Game,
            AudioTrackRole.Microphone => Microphone,
            AudioTrackRole.Music => Music,
            _ => Other
        }
    };

    private static TrackPalette Make(string accent, string fill, string wave) =>
        new(Frozen(accent), Frozen(fill), Frozen(wave));

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

/// <summary>One timeline lane: header text, palette and the laid-out item blocks.</summary>
public sealed partial class TimelineTrackViewModel : ObservableObject
{
    public TimelineTrackViewModel(TimelineTrack model, int index)
    {
        Model = model;
        Palette = EditorPalette.ForTrack(model);
        IsAlternate = index % 2 == 1;
    }

    public TimelineTrack Model { get; }

    public TrackPalette Palette { get; }

    public Brush AccentBrush => Palette.Accent;

    public ObservableCollection<TimelineItemViewModel> Items { get; } = new();

    public bool IsAlternate { get; }

    public Brush LaneBrush => IsAlternate ? EditorPalette.LaneOdd : EditorPalette.LaneEven;

    public Brush HeaderBrush => IsAlternate ? EditorPalette.HeaderOdd : EditorPalette.HeaderEven;

    public bool CanRemove { get; set; }

    public string Name
    {
        get => string.IsNullOrWhiteSpace(Model.Name) ? KindLabel : Model.Name;
        set
        {
            if (Model.Name == value) return;
            Model.Name = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(Subtitle));
        }
    }

    public bool Muted
    {
        get => Model.Muted;
        set
        {
            if (Model.Muted == value) return;
            Model.Muted = value;
            OnPropertyChanged();
        }
    }

    public bool Locked
    {
        get => Model.Locked;
        set
        {
            if (Model.Locked == value) return;
            Model.Locked = value;
            OnPropertyChanged();
        }
    }

    public double Volume
    {
        get => Model.Volume;
        set
        {
            var clamped = EditorLimits.ClampVolume(value);
            if (Math.Abs(Model.Volume - clamped) < 1e-9) return;
            Model.Volume = clamped;
            OnPropertyChanged();
        }
    }

    public string AudioRoleLabel
    {
        get => TrackLabels.AudioRole(Model.AudioRole);
        set
        {
            var role = TrackLabels.ParseAudioRole(value);
            if (Model.AudioRole == role) return;
            Model.AudioRole = role;
            OnPropertyChanged();
            OnPropertyChanged(nameof(KindLabel));
        }
    }

    public string KindLabel => Model.Kind switch
    {
        TrackKind.Video => "Vídeo",
        TrackKind.Text => "Texto",
        TrackKind.Captions => "Legendas",
        TrackKind.Overlay => "Sobreposição",
        _ => Model.AudioRole switch
        {
            AudioTrackRole.Game => "Áudio do jogo",
            AudioTrackRole.Microphone => "Microfone",
            AudioTrackRole.Music => "Música",
            _ => "Áudio"
        }
    };

    /// <summary>Second header line: item count when the name already says the kind.</summary>
    public string Subtitle => Name == KindLabel
        ? $"{Items.Count} {(Items.Count == 1 ? "item" : "itens")}"
        : $"{KindLabel} · {Items.Count} itens";
}

/// <summary>A block on a lane; position, width, waveform and thumbnail recompute on zoom.</summary>
public sealed partial class TimelineItemViewModel : ObservableObject
{
    private const double BlockHeight = 32;

    public TimelineItemViewModel(TimelineItem model, TimelineTrackViewModel track, ImageSource? thumbnail)
    {
        Model = model;
        Track = track;
        Thumbnail = thumbnail;
    }

    public TimelineItem Model { get; }

    public TimelineTrackViewModel Track { get; }

    public ImageSource? Thumbnail { get; }

    public bool IsAudio => Track.Model.Kind == TrackKind.Audio;

    public bool IsText => Model.Text is not null || Track.Model.Kind is TrackKind.Text or TrackKind.Captions;

    public bool IsVideo => !IsAudio && !IsText;

    public Brush FillBrush => Track.Palette.Fill;

    public string Title
    {
        get
        {
            if (Model.Text is not null)
            {
                return Model.Text.Content.Length == 0 ? "Texto" : Model.Text.Content;
            }

            if (Model.Caption is not null)
            {
                return Model.Caption.Text.Length == 0 ? "Legenda" : Model.Caption.Text;
            }

            var name = Path.GetFileNameWithoutExtension(Model.SourcePath ?? "");
            return string.IsNullOrWhiteSpace(name) ? "Item" : name.Replace('_', ' ').Replace('-', ' ');
        }
    }

    public string DurationLabel => TimelineLayout.FormatTimecode(Model.Duration);

    public string MetaLabel => $"{TimelineLayout.FormatTimecode(Model.TimelineStart)} · {DurationLabel}";

    [ObservableProperty] private double _left;
    [ObservableProperty] private double _width;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _showMeta = true;
    [ObservableProperty] private Geometry? _waveform;

    public void Refresh(double pixelsPerSecond)
    {
        Left = TimelineLayout.TimeToPixels(Model.TimelineStart, pixelsPerSecond);
        Width = Math.Max(24, TimelineLayout.TimeToPixels(Model.Duration, pixelsPerSecond));
        ShowMeta = Width >= 96;
        Waveform = IsAudio ? BuildWaveform(Math.Max(8, Width)) : null;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(DurationLabel));
        OnPropertyChanged(nameof(MetaLabel));
    }

    /// <summary>Stylised bars from the deterministic waveform helper (no audio decoding yet).</summary>
    private Geometry BuildWaveform(double width)
    {
        const double barWidth = 2.5;
        const double gap = 2;
        var count = Math.Max(4, (int)(width / (barWidth + gap)));
        var values = TimelineLayout.Waveform(Model.Id, count);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var mid = BlockHeight / 2;
            for (var index = 0; index < count; index++)
            {
                var x = index * (barWidth + gap) + 1;
                var half = Math.Max(0.9, values[index] * (mid - 3));
                context.BeginFigure(new Point(x, mid - half), isFilled: true, isClosed: true);
                context.LineTo(new Point(x + barWidth, mid - half), true, false);
                context.LineTo(new Point(x + barWidth, mid + half), true, false);
                context.LineTo(new Point(x, mid + half), true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }
}

/// <summary>One ruler mark: x position in pixels, optional label and visual weight.</summary>
public sealed record TimelineTickViewModel(double Left, string? Label, double Height, double Opacity);
