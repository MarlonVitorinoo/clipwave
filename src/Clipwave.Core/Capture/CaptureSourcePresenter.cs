using Clipwave.Core.Models;

namespace Clipwave.Core.Capture;

/// <summary>Status tone the UI maps to its own brushes (live = cyan, fallback = caution, unavailable = coral).</summary>
public enum CaptureSourceTone
{
    Idle,
    Live,
    Warning,
    Unavailable
}

/// <summary>A capture mode with the label shown in the UI.</summary>
public sealed record CaptureModeOption(CaptureMode Mode, string Label)
{
    /// <summary>Screen readers read the label, not the record's debug text.</summary>
    public override string ToString() => Label;
}

/// <summary>One entry of the manual source picker; <see cref="Id"/> null is the "Automático" entry.</summary>
public sealed record CaptureSourceChoice(string? Id, string Label, bool IsAutomatic = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// Everything the capture-source card shows, already localized and truncated:
/// the live foreground app, the resolved source with its short reason, and fallback state.
/// </summary>
public sealed record CaptureSourcePresentation(
    bool DetectionAvailable,
    bool HasForeground,
    string AppTitle,
    string ProcessLabel,
    string StateLabel,
    CaptureSourceTone Tone,
    string ResolvedSourceLabel,
    string ReasonLabel,
    bool HasFallback,
    string? FallbackMessage);

/// <summary>
/// Pure presentation logic for foreground capture: turns
/// <see cref="ForegroundWindowInfo"/> + <see cref="CaptureResolution"/> into PT-BR labels.
/// No WPF, no native calls - fully testable.
/// </summary>
public static class CaptureSourcePresenter
{
    public const int TitleLimit = 46;
    public const int SourceLabelLimit = 60;

    public static CaptureSourceChoice Automatic { get; } = new(null, "Automático", true);

    public static IReadOnlyList<CaptureModeOption> ModeOptions { get; } = new[]
    {
        new CaptureModeOption(CaptureMode.Auto, "Automático"),
        new CaptureModeOption(CaptureMode.Window, "Janela do app"),
        new CaptureModeOption(CaptureMode.Display, "Monitor inteiro")
    };

    public static string ModeLabel(CaptureMode mode) =>
        ModeOptions.FirstOrDefault(option => option.Mode == mode)?.Label ?? ModeOptions[0].Label;

    public static CaptureSourcePresentation Describe(
        ForegroundWindowInfo? foreground,
        CaptureResolution? resolution,
        CaptureMode mode,
        bool detectionAvailable,
        bool autoDetect = true,
        string? preferredSourceId = null,
        CaptureSourceInfo? fallbackSource = null,
        IReadOnlyList<DisplayInfo>? displays = null)
    {
        var source = resolution is null ? fallbackSource : resolution.Source;
        var resolvedLabel = source is null ? "Nenhuma fonte disponível" : SourceLabel(source, displays);
        var stateLabel = StateLabel(foreground, detectionAvailable);
        var hasFallback = resolution?.FellBack == true;

        return new CaptureSourcePresentation(
            DetectionAvailable: detectionAvailable,
            HasForeground: foreground is not null,
            AppTitle: foreground is null
                ? stateLabel
                : CompactTitle(foreground.ProcessName, foreground.WindowTitle),
            ProcessLabel: foreground is null ? string.Empty : AppName(foreground.ProcessName),
            StateLabel: stateLabel,
            Tone: Tone(foreground, resolution, detectionAvailable, autoDetect),
            ResolvedSourceLabel: resolvedLabel,
            ReasonLabel: $"{resolvedLabel} · {Reason(foreground, resolution, mode, detectionAvailable, autoDetect, preferredSourceId)}",
            HasFallback: hasFallback,
            FallbackMessage: hasFallback
                ? FallbackMessage(resolution!, mode, preferredSourceId)
                : null);
    }

    /// <summary>Human label for a source; monitors become "Monitor N" using the display index.</summary>
    public static string SourceLabel(CaptureSourceInfo? source, IReadOnlyList<DisplayInfo>? displays = null)
    {
        if (source is null)
        {
            return "Nenhuma fonte disponível";
        }

        if (source.Kind == CaptureSourceKind.Screen)
        {
            var display = displays?.FirstOrDefault(
                d => string.Equals(d.DeviceName, source.Id, StringComparison.OrdinalIgnoreCase));
            if (display is not null)
            {
                return $"Monitor {display.Index + 1}";
            }
        }

        return Truncate(source.Name, SourceLabelLimit);
    }

    /// <summary>Picker entries: "Automático" first, then every source in catalog order.</summary>
    public static IReadOnlyList<CaptureSourceChoice> SourceChoices(
        IEnumerable<CaptureSourceInfo>? sources,
        IReadOnlyList<DisplayInfo>? displays = null)
    {
        var choices = new List<CaptureSourceChoice> { Automatic };
        if (sources is null)
        {
            return choices;
        }

        foreach (var source in sources)
        {
            // Capturing the app's own window is a hall of mirrors, not a source.
            if (string.IsNullOrWhiteSpace(source.Id) || IsSelf(source))
            {
                continue;
            }

            choices.Add(new CaptureSourceChoice(source.Id, SourceLabel(source, displays)));
        }

        return choices;
    }

    private static bool IsSelf(CaptureSourceInfo source)
    {
        var process = source.ProcessName?.Trim() ?? string.Empty;
        if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            process = process[..^4];
        }

        return string.Equals(process, "clipwave", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Valorant - Partida ranqueada" style label; the app name is not repeated when the title already has it.</summary>
    public static string CompactTitle(string? processName, string? windowTitle, int limit = TitleLimit)
    {
        var app = AppName(processName);
        var title = windowTitle?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            return Truncate(app, limit);
        }

        var label = title.Contains(app, StringComparison.OrdinalIgnoreCase) ? title : $"{app} - {title}";
        return Truncate(label, limit);
    }

    /// <summary>"VALORANT.exe" becomes "Valorant"; "cs2" becomes "Cs2".</summary>
    public static string AppName(string? processName)
    {
        var name = (processName ?? string.Empty).Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        if (name.Length == 0)
        {
            return "App";
        }

        var letters = name.Where(char.IsLetter).ToArray();
        if (letters.Length > 0 && letters.All(char.IsUpper))
        {
            name = name.ToLowerInvariant();
        }

        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    public static string Truncate(string? value, int limit)
    {
        var text = value?.Trim() ?? string.Empty;
        if (limit <= 1 || text.Length <= limit)
        {
            return text;
        }

        return text[..(limit - 1)].TrimEnd() + "…";
    }

    private static string StateLabel(ForegroundWindowInfo? foreground, bool detectionAvailable) =>
        foreground?.WindowState switch
        {
            ForegroundWindowState.FullscreenExclusive => "Fullscreen",
            ForegroundWindowState.BorderlessFullscreen => "Janela sem bordas",
            ForegroundWindowState.Windowed => "Janela",
            _ => detectionAvailable ? "Nenhum app detectado" : "Detecção indisponível"
        };

    private static CaptureSourceTone Tone(
        ForegroundWindowInfo? foreground,
        CaptureResolution? resolution,
        bool detectionAvailable,
        bool autoDetect)
    {
        if (!detectionAvailable)
        {
            return CaptureSourceTone.Unavailable;
        }

        if (!autoDetect || foreground is null)
        {
            return CaptureSourceTone.Idle;
        }

        return resolution?.FellBack == true ? CaptureSourceTone.Warning : CaptureSourceTone.Live;
    }

    private static string Reason(
        ForegroundWindowInfo? foreground,
        CaptureResolution? resolution,
        CaptureMode mode,
        bool detectionAvailable,
        bool autoDetect,
        string? preferredSourceId)
    {
        if (!detectionAvailable)
        {
            return "detecção indisponível · escolha uma fonte";
        }

        if (resolution?.Reason.StartsWith("manual selection", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "escolha manual";
        }

        if (!autoDetect)
        {
            return string.IsNullOrWhiteSpace(preferredSourceId) ? "fonte fixa" : "fonte preferida";
        }

        if (foreground is null)
        {
            return mode == CaptureMode.Display ? "monitor inteiro" : "sem app em primeiro plano";
        }

        if (resolution?.FellBack == true)
        {
            return mode == CaptureMode.Window
                ? "janela não encontrada · usando o monitor"
                : "usando o monitor";
        }

        return mode switch
        {
            CaptureMode.Display => "monitor inteiro",
            CaptureMode.Window => "janela do app",
            _ => foreground.WindowState switch
            {
                ForegroundWindowState.FullscreenExclusive => "fullscreen exclusivo",
                ForegroundWindowState.BorderlessFullscreen => "janela sem bordas",
                _ => "janela do app"
            }
        };
    }

    private static string FallbackMessage(CaptureResolution resolution, CaptureMode mode, string? preferredSourceId)
    {
        if (resolution.Source is null)
        {
            return "Nenhuma fonte de captura disponível.";
        }

        if (!string.IsNullOrWhiteSpace(preferredSourceId) &&
            resolution.Reason.Contains("preferred source", StringComparison.OrdinalIgnoreCase))
        {
            return "A fonte preferida não está disponível. Usando outra fonte.";
        }

        return mode == CaptureMode.Window
            ? "A janela do app não foi encontrada. Usando o monitor."
            : "Usando o monitor como reserva.";
    }
}
