using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>The overlay composer (#680) runs per tile and allocates nothing (CompareOverlayBenchmarks measures its time).</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class CompareOverlayAllocationTests
{
    [Fact]
    public void Composing_a_tile_allocates_nothing()
    {
        using var original = new Bitmap(256, 256);
        using var revised = new Bitmap(256, 256);
        using var result = new Bitmap(256, 256);
        original.Pixels.Fill(0x80);
        revised.Pixels.Fill(0xFF);
        Action compose = () => CompareOverlay.Compose(original, revised, result, 0.5);

        Assert.Equal(0, Allocations.Measure(compose));
    }
}
