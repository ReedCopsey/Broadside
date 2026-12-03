using Broadside.Graphics;
using Broadside.TestSupport;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>The page geometry a host asks for on every pointer move and viewport change (#817) allocates nothing.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class PageGeometryAllocationTests
{
    [Fact]
    public void Mapping_a_view_point_and_reading_a_page_transform_allocate_nothing() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(6));
        ViewerController controller = shell.Controller;
        double found = 0;

        Action map = () =>
        {
            found += controller.TryGetPagePoint(200, 300, out PagePoint point) ? point.X : 0;
            found += controller.TryGetPageTransform(3, out Matrix transform) ? transform.A : 0;
        };

        Assert.Equal(0, Allocations.Measure(map));
        Assert.True(found > 0);
    });
}
