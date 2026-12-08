using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clipwave.App.Services;
using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;

namespace Clipwave.App.ViewModels;

/// <summary>
/// Contextual property panel: item media/time/audio/effects/text when an item is selected,
/// track settings when a track is, and a usage hint otherwise. Every edit is clamped by
/// <see cref="EditorLimits"/> / <see cref="EffectCatalog"/> before it reaches the project.
/// </summary>
public partial class EditorViewModel
{
    public static IReadOnlyList<string> TextPalette { get; } = new[]
    {
        "#FFFFFF", "#F4F1FA", "#F45C9A", "#8B5CF6", "#5EEAD4", "#FF6B6B", "#FFD166", "#0B0A10"
    };

    public static IReadOnlyList<string> FontOptions { get; } = new[]
    {
        "Arial", "Segoe UI", "Inter", "Space Grotesk", "Cascadia Code", "Georgia", "Times New Roman", "Verdana", "Consolas"
    };

    public static IReadOnlyList<string> TextPositionOptions { get; } = new[] { "Topo", "Centro", "Base" };

    public ObservableCollection<EffectViewModel> Effects { get; } = new();

    public IReadOnlyList<EffectDescriptor> EffectCatalogItems => EffectCatalog.All;

    public IReadOnlyList<string> AudioRoleOptions => TrackLabels.AudioRoleOptions;

    // ---- item: media / time / audio ----
    [ObservableProperty] private string _selectedMediaName = "";
    [ObservableProperty] private string _selectedMediaPath = "";
    [ObservableProperty] private string _selectedSourceDuration = "";
    [ObservableProperty] private string _selectedGame = "";
    [ObservableProperty] private string _selectedStartLabel = "";
    [ObservableProperty] private string _selectedDurationLabel = "";
    [ObservableProperty] private double _selectedSpeed = 1;
    [ObservableProperty] private double _selectedVolume = 100;
    [ObservableProperty] private bool _selectedMuted;
    [ObservableProperty] private string _selectedTrackRole = "";

    // ---- track ----
    [ObservableProperty] private string _selectedAudioRole = "Outro";

    // ---- effects ----
    [ObservableProperty] private bool _isEffectCatalogOpen;

    // ---- text ----
    [ObservableProperty] private string _textContent = "";
    [ObservableProperty] private string _textFontFamily = "Arial";
    [ObservableProperty] private int _textFontSize = 48;
    [ObservableProperty] private string _textColor = "#FFFFFF";
    [ObservableProperty] private string _textOutlineColor = "#000000";
    [ObservableProperty] private double _textOutlineWidth = 2;
    [ObservableProperty] private string _textPositionLabel = "Base";
    [ObservableProperty] private double _textPositionX = 0.5;
    [ObservableProperty] private double _textPositionY = 0.5;
    [ObservableProperty] private bool _hasTextPositionOverride;
    [ObservableProperty] private double _textFadeIn;
    [ObservableProperty] private double _textFadeOut;
    [ObservableProperty] private bool _textShadow;

    public bool HasPanelSelection => HasSelection || HasTrackSelection;

    public bool HasTrackSelection => SelectedTrack is not null;

    public bool HasTrackAudioRole => SelectedTrack?.Model.Kind == TrackKind.Audio;

    public bool IsMediaItemSelected => SelectedItem?.Model.SourcePath is not null;

    public bool IsTextItemSelected => SelectedItem?.Model.Text is not null;

    public bool HasSelectedGame => SelectedGame.Length > 0;

    public bool HasEffects => Effects.Count > 0;

    public string SelectedSpeedLabel => $"{SelectedSpeed:0.##}x";

    public string SelectedVolumeLabel => $"{SelectedVolume:0}%";

    public double TextMaxFade => Math.Max(0.1, SelectedItem?.Model.Duration ?? 1);

    private TextOverlay? SelectedText => SelectedItem?.Model.Text;

    // ===================== selection -> panel =====================

    /// <summary>Copies the current selection into the bindable fields (never writes back).</summary>
    private void SyncProperties()
    {
        _syncingProperties = true;
        try
        {
            SelectedTrackAudioRoleSync();
            if (SelectedItem is { } selected)
            {
                SyncItem(selected);
            }
        }
        finally
        {
            _syncingProperties = false;
        }

        OnPropertyChanged(nameof(IsTextItemSelected));
        OnPropertyChanged(nameof(IsMediaItemSelected));
        OnPropertyChanged(nameof(HasSelectedGame));
        OnPropertyChanged(nameof(HasEffects));
        OnPropertyChanged(nameof(SelectedSpeedLabel));
        OnPropertyChanged(nameof(SelectedVolumeLabel));
        NotifyTextPreview();
        RebuildEffects();
    }

    private void SelectedTrackAudioRoleSync()
    {
        SelectedAudioRole = SelectedTrack is null
            ? "Outro"
            : TrackLabels.AudioRole(SelectedTrack.Model.AudioRole);
    }

    private void SyncItem(TimelineItemViewModel selected)
    {
        var item = selected.Model;
        SelectedMediaName = item.SourcePath is not null
            ? Path.GetFileName(item.SourcePath)
            : item.Text is not null ? "Texto" : item.Caption is not null ? "Legenda" : "Item";
        SelectedMediaPath = ResolveMedia(item.SourcePath) ?? item.SourcePath ?? "";
        var sourceDuration = item.SourcePath is null ? 0 : SourceDurationOf(item);
        SelectedSourceDuration = sourceDuration > 0 ? TimelineLayout.FormatTimecode(sourceDuration) : "—";
        SelectedGame = item.SourcePath is null
            ? ""
            : _allMedia.FirstOrDefault(media =>
                    media.FromLibrary &&
                    media.GameLabel is not ("Sem jogo" or "") &&
                    string.Equals(media.RelativePath, item.SourcePath, StringComparison.OrdinalIgnoreCase))
                ?.GameLabel ?? "";
        SelectedStartLabel = TimelineLayout.FormatTimecode(item.TimelineStart);
        SelectedDurationLabel = TimelineLayout.FormatTimecode(item.Duration);
        SelectedSpeed = item.Speed;
        SelectedVolume = item.Volume;
        SelectedMuted = item.Muted;
        SelectedTrackRole = selected.Track.Model.Kind == TrackKind.Audio
            ? TrackLabels.AudioRole(selected.Track.Model.AudioRole)
            : "";

        if (item.Text is { } text)
        {
            TextContent = text.Content;
            TextFontFamily = text.FontFamily;
            TextFontSize = text.FontSize;
            TextColor = text.Color;
            TextOutlineColor = text.OutlineColor;
            TextOutlineWidth = text.OutlineWidth;
            TextPositionLabel = PositionLabel(text.Position.Preset);
            HasTextPositionOverride = text.Position.X is not null && text.Position.Y is not null;
            TextPositionX = text.Position.X ?? 0.5;
            TextPositionY = text.Position.Y ?? 0.5;
            TextFadeIn = text.FadeIn;
            TextFadeOut = text.FadeOut;
            TextShadow = text.Shadow;
        }
    }

    private static string PositionLabel(TextPositionPreset preset) => preset switch
    {
        TextPositionPreset.Top or TextPositionPreset.TopLeft or TextPositionPreset.TopRight => "Topo",
        TextPositionPreset.Center or TextPositionPreset.CenterLeft or TextPositionPreset.CenterRight => "Centro",
        _ => "Base"
    };

    // ===================== item edits =====================

    partial void OnSelectedSpeedChanged(double value)
    {
        if (_syncingProperties || SelectedItem is not { } selected)
        {
            return;
        }

        var speed = EditorLimits.ClampSpeed(value);
        if (Math.Abs(selected.Model.Speed - speed) < 1e-9)
        {
            return;
        }

        selected.Model.Speed = speed;
        if (Math.Abs(value - speed) > 1e-9)
        {
            _syncingProperties = true;
            SelectedSpeed = speed;
            _syncingProperties = false;
        }

        OnPropertyChanged(nameof(SelectedSpeedLabel));
        AfterLiveItemEdit();
    }

    partial void OnSelectedVolumeChanged(double value)
    {
        if (_syncingProperties || SelectedItem is not { } selected)
        {
            return;
        }

        var volume = EditorLimits.ClampVolume(value);
        if (Math.Abs(selected.Model.Volume - volume) < 1e-9)
        {
            return;
        }

        selected.Model.Volume = volume;
        if (Math.Abs(value - volume) > 1e-9)
        {
            _syncingProperties = true;
            SelectedVolume = volume;
            _syncingProperties = false;
        }

        OnPropertyChanged(nameof(SelectedVolumeLabel));
        AfterLiveItemEdit();
    }

    partial void OnSelectedMutedChanged(bool value)
    {
        if (_syncingProperties || SelectedItem is not { } selected || selected.Model.Muted == value)
        {
            return;
        }

        selected.Model.Muted = value;
        AfterLiveItemEdit();
    }

    private void AfterLiveItemEdit()
    {
        RefreshLive();
        MarkDirty();
        QueueHistory();
    }

    [RelayCommand]
    private void CopyMediaPath()
    {
        if (SelectedMediaPath.Length == 0)
        {
            return;
        }

        var copied = _dialogs.CopyText(SelectedMediaPath);
        _notifications.Notify(
            copied ? "Caminho copiado." : "Não foi possível copiar o caminho.",
            copied ? ToastKind.Success : ToastKind.Error);
    }

    // ===================== track edits =====================

    partial void OnSelectedAudioRoleChanged(string value)
    {
        if (_syncingProperties || SelectedTrack is not { } track)
        {
            return;
        }

        var role = TrackLabels.ParseAudioRole(value);
        if (track.Model.AudioRole == role)
        {
            return;
        }

        // The lane palette follows the role: rebuild once through the history.
        Commit(() => track.Model.AudioRole = role);
    }

    // ===================== effects =====================

    private void RebuildEffects()
    {
        Effects.Clear();
        if (SelectedItem is { } selected)
        {
            foreach (var effect in selected.Model.Effects)
            {
                var vm = new EffectViewModel(effect, ApplyEffectParameter);
                if (selected.Model.Duration > 0)
                {
                    foreach (var parameter in vm.Parameters.Where(parameter => parameter.Name is "in" or "out"))
                    {
                        parameter.LimitTo(selected.Model.Duration);
                    }
                }

                Effects.Add(vm);
            }
        }

        OnPropertyChanged(nameof(HasEffects));
    }

    /// <summary>Writes one parameter and returns the normalized value (null when nothing changed).</summary>
    private string? ApplyEffectParameter(EffectViewModel effect, string name, string? raw)
    {
        if (_syncingProperties)
        {
            return null;
        }

        if (name.Length == 0)
        {
            MarkDirty();
            QueueHistory();
            return null;
        }

        var instance = effect.Model;
        if (name is "in" or "out")
        {
            // Fade is validated against the item duration: cap it against the other side too.
            var duration = Math.Max(0, SelectedItem?.Model.Duration ?? 0);
            var otherName = name == "in" ? "out" : "in";
            var other = instance.Parameters.TryGetValue(otherName, out var otherText) &&
                        double.TryParse(otherText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedOther)
                ? parsedOther
                : 0;
            var value = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            value = Math.Clamp(value, 0, Math.Max(0, duration - other));
            var normalized = value.ToString("0.######", CultureInfo.InvariantCulture);
            instance.Parameters[name] = normalized;
            MarkDirty();
            QueueHistory();
            effect.RefreshParameters();
            return normalized;
        }

        if (!EffectCatalog.Apply(instance, name, raw))
        {
            return null;
        }

        MarkDirty();
        QueueHistory();
        return instance.Parameters[name];
    }

    [RelayCommand]
    private void ToggleEffectCatalog() => IsEffectCatalogOpen = !IsEffectCatalogOpen;

    [RelayCommand]
    private void AddEffect(EffectDescriptor? descriptor)
    {
        if (descriptor is null || SelectedItem is not { } selected || IsLocked(selected))
        {
            return;
        }

        var effect = EffectCatalog.Create(descriptor.TypeId);
        IsEffectCatalogOpen = false;
        Commit(() => selected.Model.Effects.Add(effect));
    }

    [RelayCommand]
    private void RemoveEffect(EffectViewModel? effect)
    {
        if (effect is null || SelectedItem is not { } selected || IsLocked(selected))
        {
            return;
        }

        Commit(() => selected.Model.Effects.Remove(effect.Model));
    }

    // ===================== text edits =====================

    private void AfterTextEdit()
    {
        RefreshLive();
        NotifyTextPreview();
        MarkDirty();
        QueueHistory();
    }

    private void NotifyTextPreview()
    {
        OnPropertyChanged(nameof(TextPreviewForeground));
        OnPropertyChanged(nameof(TextPreviewOutline));
        OnPropertyChanged(nameof(TextPreviewOutlineColor));
        OnPropertyChanged(nameof(TextPreviewOutlineBlur));
        OnPropertyChanged(nameof(TextPreviewFont));
        OnPropertyChanged(nameof(TextPreviewFontSize));
        OnPropertyChanged(nameof(TextPreviewHorizontalAlignment));
        OnPropertyChanged(nameof(TextPreviewVerticalAlignment));
        OnPropertyChanged(nameof(TextPreviewOffsetX));
        OnPropertyChanged(nameof(TextPreviewOffsetY));
        OnPropertyChanged(nameof(TextMaxFade));
    }

    partial void OnTextContentChanged(string value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.Content = EditorLimits.ClampText(value);
        AfterTextEdit();
    }

    partial void OnTextFontFamilyChanged(string value)
    {
        if (_syncingProperties || SelectedText is not { } text || value.Length == 0)
        {
            return;
        }

        text.FontFamily = value;
        AfterTextEdit();
    }

    partial void OnTextFontSizeChanged(int value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.FontSize = EditorLimits.ClampFontSize(value);
        AfterTextEdit();
    }

    partial void OnTextColorChanged(string value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        if (!EffectCatalog.TryNormalizeColor(value, out var color))
        {
            return; // keep the last valid colour while the user types
        }

        text.Color = color;
        AfterTextEdit();
    }

    partial void OnTextOutlineColorChanged(string value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        if (!EffectCatalog.TryNormalizeColor(value, out var color))
        {
            return;
        }

        text.OutlineColor = color;
        AfterTextEdit();
    }

    partial void OnTextOutlineWidthChanged(double value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.OutlineWidth = EditorLimits.ClampOutlineWidth(value);
        AfterTextEdit();
    }

    partial void OnTextPositionLabelChanged(string value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.Position.Preset = value switch
        {
            "Topo" => TextPositionPreset.Top,
            "Centro" => TextPositionPreset.Center,
            _ => TextPositionPreset.Bottom
        };
        // A preset wins until the fine position is touched again.
        text.Position.X = null;
        text.Position.Y = null;
        HasTextPositionOverride = false;
        AfterTextEdit();
    }

    partial void OnTextPositionXChanged(double value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.Position.X = EditorLimits.ClampPosition(value);
        text.Position.Y = EditorLimits.ClampPosition(TextPositionY);
        HasTextPositionOverride = true;
        AfterTextEdit();
    }

    partial void OnTextPositionYChanged(double value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.Position.Y = EditorLimits.ClampPosition(value);
        text.Position.X = EditorLimits.ClampPosition(TextPositionX);
        HasTextPositionOverride = true;
        AfterTextEdit();
    }

    partial void OnTextFadeInChanged(double value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.FadeIn = EditorLimits.ClampFade(value, TextMaxFade);
        AfterTextEdit();
    }

    partial void OnTextFadeOutChanged(double value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.FadeOut = EditorLimits.ClampFade(value, TextMaxFade);
        AfterTextEdit();
    }

    partial void OnTextShadowChanged(bool value)
    {
        if (_syncingProperties || SelectedText is not { } text)
        {
            return;
        }

        text.Shadow = value;
        AfterTextEdit();
    }

    [RelayCommand]
    private void SetTextColor(string? hex)
    {
        if (SelectedText is not { } text || hex is null)
        {
            return;
        }

        _syncingProperties = true;
        text.Color = hex;
        TextColor = hex;
        _syncingProperties = false;
        AfterTextEdit();
    }

    [RelayCommand]
    private void SetTextOutlineColor(string? hex)
    {
        if (SelectedText is not { } text || hex is null)
        {
            return;
        }

        _syncingProperties = true;
        text.OutlineColor = hex;
        TextOutlineColor = hex;
        _syncingProperties = false;
        AfterTextEdit();
    }

    [RelayCommand]
    private void ClearTextPosition()
    {
        if (SelectedText is not { } text)
        {
            return;
        }

        text.Position.X = null;
        text.Position.Y = null;
        HasTextPositionOverride = false;
        AfterTextEdit();
    }

    // ===================== text preview =====================

    public Brush TextPreviewForeground => ToBrush(TextColor) ?? Brushes.White;

    public Brush TextPreviewOutline => ToBrush(TextOutlineColor) ?? Brushes.Black;

    public double TextPreviewOutlineBlur => Math.Max(0, TextOutlineWidth) * 2;

    public FontFamily TextPreviewFont => new(string.IsNullOrWhiteSpace(TextFontFamily) ? "Arial" : TextFontFamily);

    public double TextPreviewFontSize => TextFontSize;

    public HorizontalAlignment TextPreviewHorizontalAlignment => HorizontalAlignment.Center;

    public VerticalAlignment TextPreviewVerticalAlignment => TextPositionLabel switch
    {
        "Topo" => VerticalAlignment.Top,
        "Centro" => VerticalAlignment.Center,
        _ => VerticalAlignment.Bottom
    };

    public double TextPreviewOffsetX => HasTextPositionOverride ? (TextPositionX - 0.5) * ProjectWidth : 0;

    public double TextPreviewOffsetY => HasTextPositionOverride ? (TextPositionY - 0.5) * ProjectHeight : 0;

    public Color TextPreviewOutlineColor => ToColor(TextOutlineColor) ?? Colors.Black;

    private static Brush? ToBrush(string? hex)
    {
        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex ?? ""));
            brush.Freeze();
            return brush;
        }
        catch
        {
            return null;
        }
    }

    private static Color? ToColor(string? hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex ?? "");
        }
        catch
        {
            return null;
        }
    }
}
