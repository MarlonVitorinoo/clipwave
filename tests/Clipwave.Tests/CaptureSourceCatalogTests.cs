using Clipwave.Core.Capture;
using Xunit;
using Clipwave.Core.Models;

namespace Clipwave.Tests;

public class CaptureSourceCatalogTests
{
    [Fact]
    public void Listing_sources_never_throws_and_returns_well_formed_items()
    {
        // Tolerant by design: headless CI has no GPU/session and returns an empty list.
        var sources = new CaptureSourceCatalog().ListSources();

        Assert.NotNull(sources);
        Assert.All(sources, source =>
        {
            Assert.False(string.IsNullOrWhiteSpace(source.Id));
            Assert.False(string.IsNullOrWhiteSpace(source.Name));
            Assert.True(source.Kind is CaptureSourceKind.Screen or CaptureSourceKind.Window);
        });
    }

    [Fact]
    public void Window_handles_round_trip_through_the_source_id()
    {
        var handle = new IntPtr(0x1234);
        Assert.Equal(handle, CaptureOptionsFactory.ParseWindowHandle($"window:{handle}"));
        Assert.Throws<ArgumentException>(() => CaptureOptionsFactory.ParseWindowHandle("window:not-a-number"));
    }
}
