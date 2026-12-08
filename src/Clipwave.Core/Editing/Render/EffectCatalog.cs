using System.Globalization;
using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Render;

public enum EffectParameterKind
{
    Number,
    Color
}

/// <summary>One editable knob of an effect: label, kind and the range the renderer accepts.</summary>
public sealed record EffectParameterDescriptor(
    string Name,
    string Label,
    EffectParameterKind Kind,
    double Min = 0,
    double Max = 0,
    double Default = 0,
    string Unit = "");

/// <summary>Friendly presentation of an <see cref="EffectInstance"/> type (PT-BR label + parameters).</summary>
public sealed record EffectDescriptor(
    string TypeId,
    string Label,
    string Description,
    IReadOnlyList<EffectParameterDescriptor> Parameters);

/// <summary>
/// PT-BR catalog over <see cref="EffectPresets"/>: which effects exist, their labels and the
/// exact parameter ranges the renderer validates. Values written here are always normalized -
/// clamped numbers, #RRGGBB colours - so the UI can never persist an invalid parameter.
/// </summary>
public static class EffectCatalog
{
    private static readonly EffectDescriptor[] Descriptors =
    {
        new(EffectPresets.ColorGrade, "Cor e tom", "Brilho, contraste e saturação.",
            new[]
            {
                new EffectParameterDescriptor("brightness", "Brilho", EffectParameterKind.Number, -1, 1, 0),
                new EffectParameterDescriptor("contrast", "Contraste", EffectParameterKind.Number, 0, 4, 1),
                new EffectParameterDescriptor("saturation", "Saturação", EffectParameterKind.Number, 0, 5, 1)
            }),
        new(EffectPresets.Vignette, "Vinheta", "Escurece as bordas do quadro.",
            new[] { new EffectParameterDescriptor("angle", "Ângulo", EffectParameterKind.Number, 0, 180, 36, "°") }),
        new(EffectPresets.Sharpen, "Nitidez", "Realça detalhes e texturas.",
            new[] { new EffectParameterDescriptor("amount", "Intensidade", EffectParameterKind.Number, 0, 2, 1) }),
        new(EffectPresets.Blur, "Desfoque", "Suaviza o quadro por inteiro.",
            new[] { new EffectParameterDescriptor("sigma", "Suavidade", EffectParameterKind.Number, 0, 50, 5) }),
        new(EffectPresets.Grayscale, "Preto e branco", "Remove toda a cor.", Array.Empty<EffectParameterDescriptor>()),
        new(EffectPresets.Sepia, "Sépia", "Tom quente de filme antigo.", Array.Empty<EffectParameterDescriptor>()),
        new(EffectPresets.ZoomPunch, "Zoom dramático", "Aproxima o quadro no centro.",
            new[] { new EffectParameterDescriptor("zoom", "Zoom", EffectParameterKind.Number, 1, 3, 1.2, "x") }),
        new(EffectPresets.Mirror, "Espelho", "Inverte o quadro na horizontal.", Array.Empty<EffectParameterDescriptor>()),
        new(EffectPresets.Fade, "Fade", "Entra e sai suavemente.",
            new[]
            {
                new EffectParameterDescriptor("in", "Entrada", EffectParameterKind.Number, 0, 60, 0, "s"),
                new EffectParameterDescriptor("out", "Saída", EffectParameterKind.Number, 0, 60, 0, "s")
            }),
        new(EffectPresets.FilmGrain, "Granulado", "Textura de película.",
            new[] { new EffectParameterDescriptor("strength", "Força", EffectParameterKind.Number, 1, 100, 15) }),
        new(EffectPresets.ChromaKey, "Chroma key", "Remove um fundo pela cor.",
            new[]
            {
                new EffectParameterDescriptor("color", "Cor do fundo", EffectParameterKind.Color),
                new EffectParameterDescriptor("similarity", "Semelhança", EffectParameterKind.Number, 0, 1, 0.3),
                new EffectParameterDescriptor("blend", "Mistura", EffectParameterKind.Number, 0, 1, 0.1)
            })
    };

    public static IReadOnlyList<EffectDescriptor> All { get; } = Descriptors;

    public static EffectDescriptor? Find(string? typeId) =>
        Descriptors.FirstOrDefault(descriptor => string.Equals(descriptor.TypeId, typeId, StringComparison.Ordinal));

    public static EffectParameterDescriptor? Parameter(string typeId, string name) =>
        Find(typeId)?.Parameters.FirstOrDefault(parameter => parameter.Name == name);

    /// <summary>A new effect with every parameter at its default.</summary>
    public static EffectInstance Create(string typeId)
    {
        var descriptor = Find(typeId) ?? throw new ArgumentException($"efeito desconhecido: '{typeId}'", nameof(typeId));
        var effect = new EffectInstance { TypeId = typeId };
        foreach (var parameter in descriptor.Parameters)
        {
            effect.Parameters[parameter.Name] = parameter.Kind == EffectParameterKind.Color
                ? "#00FF00"
                : F(parameter.Default);
        }

        return effect;
    }

    /// <summary>Number clamped into the descriptor range or the colour normalized; invalid text becomes the default.</summary>
    public static string Normalize(EffectParameterDescriptor parameter, string? raw)
    {
        if (parameter.Kind == EffectParameterKind.Color)
        {
            return TryNormalizeColor(raw, out var color) ? color : "#00FF00";
        }

        var value = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
                    !double.IsNaN(parsed) && !double.IsInfinity(parsed)
            ? parsed
            : parameter.Default;
        return F(Math.Clamp(value, parameter.Min, parameter.Max));
    }

    /// <summary>Writes a normalized value into the effect; unknown parameters are ignored.</summary>
    public static bool Apply(EffectInstance effect, string name, string? raw)
    {
        var parameter = Parameter(effect.TypeId, name);
        if (parameter is null)
        {
            return false;
        }

        effect.Parameters[name] = Normalize(parameter, raw);
        return true;
    }

    /// <summary>#RRGGBB (accepts 0xRRGGBB and drops alpha); false when it is not a colour.</summary>
    public static bool TryNormalizeColor(string? text, out string color)
    {
        color = "";
        var value = (text ?? "").Trim();
        if (value.StartsWith('#')) value = value[1..];
        else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value[2..];
        if (value.Length == 8)
        {
            value = value[2..]; // drop the alpha channel: the renderer takes RGB
        }

        if (value.Length != 6 || !uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        color = "#" + value.ToUpperInvariant();
        return true;
    }

    /// <summary>Every problem the renderer would raise for this effect, already in PT-BR; empty means valid.</summary>
    public static IReadOnlyList<string> Validate(EffectInstance effect, EffectContext context)
    {
        try
        {
            EffectPresets.ToFilters(effect, context);
            return Array.Empty<string>();
        }
        catch (Exception error) when (error is ArgumentException or FormatException)
        {
            return new[] { error.Message };
        }
    }

    private static string F(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
