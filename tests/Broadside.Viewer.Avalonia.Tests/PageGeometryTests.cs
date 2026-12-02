using Avalonia;
using Broadside.Graphics;
using Broadside.TestSupport;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>
/// The Avalonia view maps view points to page points and back and reports when the pages show somewhere else (#817), so a host can
/// draw over the pages and hit test under a pointer.
/// </summary>
public sealed class PageGeometryTests
{
    [Fact]
    public Task A_page_point_maps_to_the_view_and_back_on_turned_cropped_and_scaled_pages() => Ui.RunAsync(async () =>
    {
        // page-rotation.pdf: pages turned 90, 180 and 270 degrees, then one with /UserUnit 2 and a crop box away from the origin.
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("page-rotation.pdf"), scaling: 2);
        PdfView view = viewer.Viewer;

        for (int page = 0; page < viewer.Layout.PageCount; page++)
        {
            PdfRectangle crop = viewer.Layout.GetPageMetrics(page).CropBox;
            double x = crop.Left + (crop.Width * 0.25);
            double y = crop.Bottom + (crop.Height * 0.4);

            Assert.True(view.TryGetPageTransform(page, out Graphics.Matrix transform));
            PathPoint at = transform.Transform(x, y);
            Point expected = viewer.ToView(page, x, y);
            Assert.Equal(expected.X, at.X, 6);
            Assert.Equal(expected.Y, at.Y, 6);

            Assert.True(view.TryGetPagePoint(at.X, at.Y, out PagePoint point));
            Assert.Equal(page, point.PageIndex);
            Assert.Equal(x, point.X, 6);
            Assert.Equal(y, point.Y, 6);
        }

        // The padding around the first page is not a page, and there are no pages beyond the last.
        Assert.False(viewer.Viewer.TryGetPagePoint(0.5, 0.5, out PagePoint none));
        Assert.Equal(default, none);
        Assert.False(viewer.Viewer.TryGetPageTransform(viewer.Layout.PageCount, out Graphics.Matrix beyond));
        Assert.Equal(Graphics.Matrix.Identity, beyond);
    });

    [Fact]
    public Task The_viewport_change_is_reported_by_a_scroll_within_a_page_and_never_by_an_idle_frame() => Ui.RunAsync(async () =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-geometry-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, ManyPagesDocument.Create(6), TestContext.Current.CancellationToken);
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path, height: 300);
            int changes = 0;
            viewer.Viewer.ViewportChanged += (_, _) => changes++;

            // Nothing moves: no report, however many frames run.
            await viewer.SettleAsync();
            viewer.Tick();
            viewer.Tick();
            Assert.Equal(0, changes);

            PdfRectangle crop = viewer.Layout.GetPageMetrics(0).CropBox;
            double x = (crop.Left + crop.Right) / 2;
            double y = crop.Top - 20;
            Assert.True(viewer.Viewer.TryGetPageTransform(0, out Graphics.Matrix before));

            // A scroll within page 1: the page stays, so the view's state does not change; the viewport report tells a host.
            PdfViewState state = viewer.Viewer.State;
            viewer.Viewer.ScrollBy(0, 30);
            await viewer.SettleAsync();
            Assert.True(changes > 0);
            Assert.Equal(state.PageIndex, viewer.Viewer.State.PageIndex);
            Assert.True(viewer.Viewer.TryGetPageTransform(0, out Graphics.Matrix after));
            Assert.Equal(before.Transform(x, y).Y - 30, after.Transform(x, y).Y, 3);

            changes = 0;
            viewer.Tick();
            viewer.Tick();
            Assert.Equal(0, changes);

            // The gap between two pages is not a page; a step into either page is on it.
            Assert.True(viewer.Viewer.TryGetPageTransform(1, out Graphics.Matrix second));
            PathPoint bottom = after.Transform(x, crop.Bottom);
            PathPoint top = second.Transform(x, viewer.Layout.GetPageMetrics(1).CropBox.Top);
            Assert.True(top.Y > bottom.Y);
            Assert.False(viewer.Viewer.TryGetPagePoint(bottom.X, (bottom.Y + top.Y) / 2, out _));
            Assert.True(viewer.Viewer.TryGetPagePoint(bottom.X, bottom.Y - 1, out PagePoint above));
            Assert.Equal(0, above.PageIndex);
            Assert.True(viewer.Viewer.TryGetPagePoint(top.X, top.Y + 1, out PagePoint below));
            Assert.Equal(1, below.PageIndex);

            // A zoom, a resize of the window and another layout are reported too; side by side, page 2 still maps there and back.
            changes = 0;
            viewer.Viewer.ZoomBy(1.25);
            await viewer.SettleAsync();
            Assert.True(changes > 0);

            changes = 0;
            viewer.Window.Width = 500;
            await viewer.SettleAsync();
            Assert.True(changes > 0);

            changes = 0;
            viewer.Viewer.LayoutOptions = new PageLayoutOptions().WithMode(PageLayoutMode.TwoUpContinuous);
            await viewer.SettleAsync();
            Assert.True(changes > 0);
            Assert.True(viewer.Viewer.TryGetPageTransform(1, out Graphics.Matrix beside));
            PathPoint sideBySide = beside.Transform(x, y);
            Assert.True(viewer.Viewer.TryGetPagePoint(sideBySide.X, sideBySide.Y, out PagePoint onSecond));
            Assert.Equal(1, onSecond.PageIndex);
            Assert.Equal(x, onSecond.X, 6);
            Assert.Equal(y, onSecond.Y, 6);

            // The reflow reading mode shows no pages: no geometry, and the switch is reported, as is the switch back.
            changes = 0;
            viewer.Viewer.ViewMode = ViewMode.Reflow;
            Assert.False(viewer.Viewer.TryGetPagePoint(200, 100, out _));
            Assert.False(viewer.Viewer.TryGetPageTransform(0, out Graphics.Matrix reflowing));
            Assert.Equal(Graphics.Matrix.Identity, reflowing);
            await viewer.SettleAsync();
            Assert.True(changes > 0);

            changes = 0;
            viewer.Viewer.ViewMode = ViewMode.Pages;
            await viewer.SettleAsync();
            Assert.True(changes > 0);
            Assert.True(viewer.Viewer.TryGetPageTransform(0, out _));
        }
        finally
        {
            File.Delete(path);
        }
    });
}
