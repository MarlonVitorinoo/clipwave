using Clipwave.Core.Editing.Render;
using Xunit;

namespace Clipwave.Tests;

public sealed class EffectCatalogTests
{
    private static readonly EffectContext Context = new(ItemDuration: 2, Width: 1280, Height: 720, Fps: 30);

    [Fact]
    public void Catalog_CoversEveryRendererPresetExactlyOnce()
    {
        Assert.Equal(
            EffectPresets.All.OrderBy(type => type, StringComparer.Ordinal),
            EffectCatalog.All.Select(descriptor => descriptor.TypeId).OrderBy(type => type, StringComparer.Ordinal));
    }

    [Fact]
    public void EveryDescriptor_HasPortugueseLabelAndDescription()
    {
        Assert.All(EffectCatalog.All, descriptor =>
        {
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Label));
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Description));
            Assert.All(descriptor.Parameters, parameter => Assert.False(string.IsNullOrWhiteSpace(parameter.Label)));
        });
    }

    [Fact]
    public void Defaults_ProduceValidFiltersForEveryEffect()
    {
        foreach (var descriptor in EffectCatalog.All)
        {
            var effect = EffectCatalog.Create(descriptor.TypeId);
            Assert.Empty(EffectCatalog.Validate(effect, Context));
        }
    }

    [Fact]
    public void Normalize_ClampsNumbersIntoTheRendererRange()
    {
        var sigma = EffectCatalog.Parameter(EffectPresets.Blur, "sigma")!;

        Assert.Equal("50", EffectCatalog.Normalize(sigma, "500"));
        Assert.Equal("0", EffectCatalog.Normalize(sigma, "-5"));
        Assert.Equal("12.5", EffectCatalog.Normalize(sigma, "12.5"));
        Assert.Equal("5", EffectCatalog.Normalize(sigma, "muito"));
    }

    [Fact]
    public void Normalize_ColorsAreUppercaseRgbOrTheDefault()
    {
        var color = EffectCatalog.Parameter(EffectPresets.ChromaKey, "color")!;

        Assert.Equal("#00FF00", EffectCatalog.Normalize(color, "#00ff00"));
        Assert.Equal("#FF0000", EffectCatalog.Normalize(color, "0xFF0000"));
        Assert.Equal("#112233", EffectCatalog.Normalize(color, "#AA112233"));
        Assert.Equal("#00FF00", EffectCatalog.Normalize(color, "verde"));
    }

    [Fact]
    public void Apply_WritesTheNormalizedValue()
    {
        var effect = EffectCatalog.Create(EffectPresets.ColorGrade);

        Assert.True(EffectCatalog.Apply(effect, "contrast", "9"));
        Assert.Equal("4", effect.Parameters["contrast"]);
        Assert.False(EffectCatalog.Apply(effect, "nao-existe", "1"));
    }

    [Fact]
    public void Validate_ReportsAFadeLongerThanTheItem()
    {
        var effect = EffectCatalog.Create(EffectPresets.Fade);
        effect.Parameters["in"] = "1.5";
        effect.Parameters["out"] = "1";

        var errors = EffectCatalog.Validate(effect, Context);

        Assert.Single(errors);
        Assert.Contains("fade", errors[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Create_UnknownType_Throws() =>
        Assert.Throws<ArgumentException>(() => EffectCatalog.Create("explode"));
}
