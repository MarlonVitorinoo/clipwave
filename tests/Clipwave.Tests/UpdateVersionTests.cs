using Clipwave.Core.Updates;
using Xunit;

namespace Clipwave.Tests;

public sealed class UpdateVersionTests
{
    [Theory]
    [InlineData("1.2.3")]
    [InlineData("v1.2.3")]
    [InlineData("V1.2.3")]
    [InlineData("1.2.3-beta.1")]
    [InlineData("v1.2.3-rc.2+build.7")]
    public void Parses_valid_versions(string text)
    {
        Assert.True(UpdateVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("a.b.c")]
    [InlineData("1.2.-3")]
    [InlineData("1.2.3-")]
    [InlineData("v")]
    public void Rejects_invalid_versions(string text)
    {
        Assert.False(UpdateVersion.TryParse(text, out _));
    }

    [Fact]
    public void Numeric_parts_compare_as_numbers_not_text()
    {
        Assert.True(UpdateVersion.Parse("1.2.10").IsNewerThan(UpdateVersion.Parse("1.2.3")));
        Assert.True(UpdateVersion.Parse("1.10.0").IsNewerThan(UpdateVersion.Parse("1.9.9")));
        Assert.True(UpdateVersion.Parse("2.0.0").IsNewerThan(UpdateVersion.Parse("1.99.99")));
        Assert.False(UpdateVersion.Parse("1.2.3").IsNewerThan(UpdateVersion.Parse("1.2.3")));
    }

    [Fact]
    public void V_prefix_is_ignored()
    {
        Assert.Equal(UpdateVersion.Parse("1.2.3"), UpdateVersion.Parse("v1.2.3"));
    }

    [Fact]
    public void Prerelease_is_lower_than_the_release()
    {
        Assert.True(UpdateVersion.Parse("1.2.3").IsNewerThan(UpdateVersion.Parse("1.2.3-beta.1")));
        Assert.True(UpdateVersion.Parse("1.2.4-beta.1").IsNewerThan(UpdateVersion.Parse("1.2.3")));
        Assert.True(UpdateVersion.Parse("1.2.3-beta.10").IsNewerThan(UpdateVersion.Parse("1.2.3-beta.2")));
        Assert.True(UpdateVersion.Parse("1.2.3-beta.1").IsNewerThan(UpdateVersion.Parse("1.2.3-alpha.9")));
        Assert.True(UpdateVersion.Parse("1.2.3-alpha.1").IsNewerThan(UpdateVersion.Parse("1.2.3-alpha")));
    }

    [Fact]
    public void Numeric_prerelease_ids_sort_below_alphanumeric()
    {
        Assert.True(UpdateVersion.Parse("1.0.0-1").CompareTo(UpdateVersion.Parse("1.0.0-alpha")) < 0);
        Assert.True(UpdateVersion.Parse("1.0.0-alpha.1").IsNewerThan(UpdateVersion.Parse("1.0.0-alpha")));
    }

    [Fact]
    public void Build_metadata_is_ignored()
    {
        Assert.Equal(UpdateVersion.Parse("1.2.3"), UpdateVersion.Parse("1.2.3+sha.abcdef"));
    }

    [Fact]
    public void Assembly_version_maps_to_three_parts()
    {
        Assert.Equal(UpdateVersion.Parse("0.2.0"), UpdateVersion.FromAssemblyVersion(new Version(0, 2, 0, 0)));
        Assert.Equal("1.2.3-beta.1", UpdateVersion.Parse("v1.2.3-beta.1").ToString());
    }
}
