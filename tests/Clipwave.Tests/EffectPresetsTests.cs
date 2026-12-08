using Clipwave.Core.Editing.Project;
using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class EffectPresetsTests
{
    private static readonly EffectContext Context = new(ItemDuration: 2, Width: 1280, Height: 720, Fps: 30);

    private static IReadOnlyList<string> Apply(string type, params (string Key, string Value)[] parameters)
    {
        var effect = new EffectInstance { TypeId = type };
        foreach (var (key, value) in parameters)
        {
            effect.Parameters[key] = value;
        }

        return EffectPresets.ToFilters(effect, Context);
    }

    [Fact]
    public void Catalog_ListsAllPresets()
    {
        Assert.Equal(11, EffectPresets.All.Count);
        Assert.Contains(EffectPresets.ChromaKey, EffectPresets.All);
    }

    [Fact]
    public void ColorGrade_EmitsEq() =>
        Assert.Equal(
            new[] { "eq=brightness=0.2:contrast=1.5:saturation=0.8" },
            Apply(EffectPresets.ColorGrade, ("brightness", "0.2"), ("contrast", "1.5"), ("saturation", "0.8")));

    [Fact]
    public void Vignette_ConvertsDegreesToRadians() =>
        Assert.Equal(new[] { "vignette=angle=0.523599" }, Apply(EffectPresets.Vignette, ("angle", "30")));

    [Fact]
    public void Sharpen_EmitsUnsharp() =>
        Assert.Equal(new[] { "unsharp=5:5:0.8:5:5:0" }, Apply(EffectPresets.Sharpen, ("amount", "0.8")));

    [Fact]
    public void Blur_EmitsGaussian() =>
        Assert.Equal(new[] { "gblur=sigma=12.5" }, Apply(EffectPresets.Blur, ("sigma", "12.5")));

    [Fact]
    public void Grayscale_EmitsHue() => Assert.Equal(new[] { "hue=s=0" }, Apply(EffectPresets.Grayscale));

    [Fact]
    public void Sepia_EmitsChannelMixer() =>
        Assert.Equal(
            new[] { "colorchannelmixer=.393:.769:.189:0:.349:.686:.168:0:.272:.534:.131" },
            Apply(EffectPresets.Sepia));

    [Fact]
    public void ZoomPunch_UsesCanvasAndFps() =>
        Assert.Equal(
            new[] { "zoompan=z=1.5:x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d=1:s=1280x720:fps=30" },
            Apply(EffectPresets.ZoomPunch, ("zoom", "1.5")));

    [Fact]
    public void Mirror_FlipsHorizontally() => Assert.Equal(new[] { "hflip" }, Apply(EffectPresets.Mirror));

    [Fact]
    public void Fade_EmitsInAndOutWithinItem()
    {
        var filters = Apply(EffectPresets.Fade, ("in", "0.5"), ("out", "0.25"));

        Assert.Equal(new[] { "fade=t=in:st=0:d=0.5", "fade=t=out:st=1.75:d=0.25" }, filters);
    }

    [Fact]
    public void Fade_LongerThanItem_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Apply(EffectPresets.Fade, ("in", "1.5"), ("out", "1")));

    [Fact]
    public void FilmGrain_EmitsTemporalNoise() =>
        Assert.Equal(new[] { "noise=alls=20:allf=t+u" }, Apply(EffectPresets.FilmGrain, ("strength", "20")));

    [Fact]
    public void ChromaKey_EmitsColorkey() =>
        Assert.Equal(
            new[] { "colorkey=0x00FF00:0.25:0.05" },
            Apply(EffectPresets.ChromaKey, ("color", "#00ff00"), ("similarity", "0.25"), ("blend", "0.05")));

    [Fact]
    public void ChromaKey_InvalidColor_Throws() =>
        Assert.Throws<FormatException>(() => Apply(EffectPresets.ChromaKey, ("color", "verde")));

    [Fact]
    public void UnknownEffect_Throws() =>
        Assert.Throws<ArgumentException>(() => Apply("explode"));

    [Fact]
    public void OutOfRangeParameter_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Apply(EffectPresets.Blur, ("sigma", "500")));

    [Fact]
    public void NonNumericParameter_Throws() =>
        Assert.Throws<ArgumentException>(() => Apply(EffectPresets.Blur, ("sigma", "muito")));

    [Fact]
    public void MultipleEffects_FlattenInOrder()
    {
        var item = new TimelineItem
        {
            Effects =
            {
                new EffectInstance { TypeId = EffectPresets.Mirror },
                new EffectInstance { TypeId = EffectPresets.Grayscale }
            }
        };

        Assert.Equal(new[] { "hflip", "hue=s=0" }, EffectPresets.ToFilters(item.Effects, Context));
    }

    [Fact]
    public void DisabledEffect_EmitsNothing()
    {
        var effect = new EffectInstance { TypeId = EffectPresets.Blur, Enabled = false, Parameters = { ["sigma"] = "5" } };

        Assert.Empty(EffectPresets.ToFilters(effect, Context));
    }
}
