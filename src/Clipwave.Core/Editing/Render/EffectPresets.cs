using System.Globalization;
using Clipwave.Core.Editing.Project;

namespace Clipwave.Core.Editing.Render;

/// <summary>Per-item values an effect may need while compiling its filters.</summary>
public readonly record struct EffectContext(double ItemDuration, int Width, int Height, int Fps);

/// <summary>
/// Catalog of the ffmpeg effect presets an <see cref="EffectInstance"/> can reference.
/// Every preset validates its parameters (numeric, invariant culture, bounded) and emits
/// one or more filters; an unknown type or a bad parameter throws instead of rendering
/// something silently different from what the user asked.
/// </summary>
public static class EffectPresets
{
    public const string ColorGrade = "color-grade";
    public const string Vignette = "vignette";
    public const string Sharpen = "sharpen";
    public const string Blur = "blur";
    public const string Grayscale = "grayscale";
    public const string Sepia = "sepia";
    public const string ZoomPunch = "zoom-punch";
    public const string Mirror = "mirror";
    public const string Fade = "fade";
    public const string FilmGrain = "film-grain";
    public const string ChromaKey = "chroma-key";

    public static IReadOnlyList<string> All { get; } = new[]
    {
        ColorGrade, Vignette, Sharpen, Blur, Grayscale, Sepia, ZoomPunch, Mirror, Fade, FilmGrain, ChromaKey
    };

    /// <summary>Flattens every effect of an item into the filters that follow the scale/pad step.</summary>
    public static IReadOnlyList<string> ToFilters(IEnumerable<EffectInstance> effects, EffectContext context)
    {
        ArgumentNullException.ThrowIfNull(effects);
        var filters = new List<string>();
        foreach (var effect in effects)
        {
            filters.AddRange(ToFilters(effect, context));
        }

        return filters;
    }

    public static IReadOnlyList<string> ToFilters(EffectInstance effect, EffectContext context)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var filters = new List<string>();
        if (!effect.Enabled)
        {
            return filters;
        }

        switch (effect.TypeId)
        {
            case ColorGrade:
            {
                var brightness = Number(effect, "brightness", 0, -1, 1);
                var contrast = Number(effect, "contrast", 1, 0, 4);
                var saturation = Number(effect, "saturation", 1, 0, 5);
                filters.Add(Inv($"eq=brightness={F(brightness)}:contrast={F(contrast)}:saturation={F(saturation)}"));
                break;
            }

            case Vignette:
            {
                // angle is exposed in degrees (0-180) and converted to the radians ffmpeg expects.
                var degrees = Number(effect, "angle", 36, 0, 180);
                var radians = degrees * Math.PI / 180;
                filters.Add(Inv($"vignette=angle={F(radians)}"));
                break;
            }

            case Sharpen:
            {
                var amount = Number(effect, "amount", 1, 0, 2);
                filters.Add(Inv($"unsharp=5:5:{F(amount)}:5:5:0"));
                break;
            }

            case Blur:
            {
                var sigma = Number(effect, "sigma", 5, 0, 50);
                filters.Add(Inv($"gblur=sigma={F(sigma)}"));
                break;
            }

            case Grayscale:
                filters.Add("hue=s=0");
                break;

            case Sepia:
                filters.Add("colorchannelmixer=.393:.769:.189:0:.349:.686:.168:0:.272:.534:.131");
                break;

            case ZoomPunch:
            {
                var zoom = Number(effect, "zoom", 1.2, 1, 3);
                filters.Add(Inv(
                    $"zoompan=z={F(zoom)}:x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d=1:s={context.Width}x{context.Height}:fps={context.Fps}"));
                break;
            }

            case Mirror:
                filters.Add("hflip");
                break;

            case Fade:
            {
                var fadeIn = Number(effect, "in", 0, 0, context.ItemDuration);
                var fadeOut = Number(effect, "out", 0, 0, context.ItemDuration);
                if (fadeIn + fadeOut > context.ItemDuration + 0.0001)
                {
                    throw new ArgumentOutOfRangeException(nameof(effect), $"fade ({fadeIn}+{fadeOut}s) é maior que o item ({context.ItemDuration:0.##}s)");
                }

                if (fadeIn > 0) filters.Add(Inv($"fade=t=in:st=0:d={F(fadeIn)}"));
                if (fadeOut > 0) filters.Add(Inv($"fade=t=out:st={F(context.ItemDuration - fadeOut)}:d={F(fadeOut)}"));
                break;
            }

            case FilmGrain:
            {
                var strength = Number(effect, "strength", 15, 1, 100);
                filters.Add(Inv($"noise=alls={F(strength)}:allf=t+u"));
                break;
            }

            case ChromaKey:
            {
                var color = ColorValue(Parameter(effect, "color") ?? "#00FF00");
                var similarity = Number(effect, "similarity", 0.3, 0, 1);
                var blend = Number(effect, "blend", 0.1, 0, 1);
                filters.Add(Inv($"colorkey=0x{color}:{F(similarity)}:{F(blend)}"));
                break;
            }

            default:
                throw new ArgumentException($"efeito desconhecido: '{effect.TypeId}'. Conhecidos: {string.Join(", ", All)}", nameof(effect));
        }

        return filters;
    }

    private static string? Parameter(EffectInstance effect, string name) =>
        effect.Parameters.TryGetValue(name, out var value) ? value : null;

    private static double Number(EffectInstance effect, string name, double fallback, double min, double max)
    {
        var value = ProjectValidator.ParseNumber(effect.TypeId, name, Parameter(effect, name), fallback);
        if (value < min || value > max)
        {
            throw new ArgumentOutOfRangeException($"{effect.TypeId}.{name}", value, $"deve ficar entre {F(min)} e {F(max)}");
        }

        return value;
    }

    /// <summary>#RRGGBB (or 0xRRGGBB) to the 0xRRGGBB ffmpeg colour syntax.</summary>
    private static string ColorValue(string text)
    {
        var value = text.Trim();
        if (value.StartsWith('#')) value = value[1..];
        else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value[2..];
        if (value.Length != 6 || !uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
        {
            throw new FormatException($"cor inválida: {text} (use #RRGGBB)");
        }

        return value.ToUpperInvariant();
    }

    private static string F(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
