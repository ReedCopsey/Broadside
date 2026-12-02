using Broadside.Graphics;
using Broadside.TestSupport;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>
/// The WPF shell maps view points to page points and back and reports when the pages show somewhere else (#817), so a host can
/// draw over the pages and hit test under a pointer.
/// </summary>
public sealed class PageGeometryTests
{
    [Theory]
    [InlineData(PageLayoutMode.Continuous)]
    [InlineData(PageLayoutMode.TwoUpContinuous)]
    public void A_page_point_maps_to_the_view_and_back_on_turned_cropped_and_scaled_pages(PageLayoutMode mode) => UiThread.Run(async () =>
    {
        // page-rotation.pdf: pages turned 0, 90, 180 and 270 degrees, then one with /UserUnit 2 and a crop box away from the origin.
        using Shell shell = await Shell.OpenAsync(Shell.CorpusFile("page-rotation.pdf"));
        shell.Controller.SetLayoutOptions(new PageLayoutOptions().WithMode(mode));
        await shell.SettleAsync();

        for (int page = 0; page < shell.Layout.PageCount; page++)
        {
            PdfRectangle crop = shell.Layout.GetPageMetrics(page).CropBox;
            double x = crop.Left + (crop.Width * 0.25);
            double y = crop.Bottom + (crop.Height * 0.4);

            Assert.True(shell.Controller.TryGetPageTransform(page, out Matrix transform));
            PathPoint view = transform.Transform(x, y);
            (double expectedX, double expectedY) = shell.ToView(page, x, y);
            Assert.Equal(expectedX, view.X, 6);
            Assert.Equal(expectedY, view.Y, 6);

            Assert.True(shell.Controller.TryGetPagePoint(view.X, view.Y, out PagePoint point));
            Assert.Equal(page, point.PageIndex);
            Assert.Equal(x, point.X, 6);
            Assert.Equal(y, point.Y, 6);
        }
    });

    [Fact]
    public void The_page_transform_carries_the_rotation_the_crop_box_and_the_user_unit_in_view_units() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Shell.CorpusFile("page-rotation.pdf"));
        Viewport viewport = shell.Viewport;
        double unit = viewport.Zoom / shell.Ratio; // device-independent units per point

        // The layout's transform to device pixels, over the pixel ratio.
        for (int page = 0; page < shell.Layout.PageCount; page++)
        {
            Assert.True(shell.Controller.TryGetPageTransform(page, out Matrix transform));
            Matrix pixels = shell.Layout.GetPageTransform(viewport, page);
            Assert.Equal(pixels.A / shell.Ratio, transform.A, 9);
            Assert.Equal(pixels.B / shell.Ratio, transform.B, 9);
            Assert.Equal(pixels.C / shell.Ratio, transform.C, 9);
            Assert.Equal(pixels.D / shell.Ratio, transform.D, 9);
            Assert.Equal(pixels.E / shell.Ratio, transform.E, 9);
            Assert.Equal(pixels.F / shell.Ratio, transform.F, 9);
        }

        // A page turned a quarter clockwise: a step right in user space is a step down the view.
        int quarter = PageTurned(shell, 90, userUnit: 1);
        Assert.True(shell.Controller.TryGetPageTransform(quarter, out Matrix turned));
        AssertLinear(turned, 0, unit, unit, 0);

        // A page turned upside down: right is left, and up the page is down the view.
        int half = PageTurned(shell, 180, userUnit: 1);
        Assert.True(shell.Controller.TryGetPageTransform(half, out Matrix upsideDown));
        AssertLinear(upsideDown, -unit, 0, 0, unit);

        // An upright page with /UserUnit 2: x runs right and y up the page (down the view reversed), at twice the scale; the crop
        // box's top-left corner (not the media box's) is the page's corner in the view.
        int scaled = PageTurned(shell, 0, userUnit: 2);
        Assert.True(shell.Controller.TryGetPageTransform(scaled, out Matrix doubled));
        AssertLinear(doubled, 2 * unit, 0, 0, -2 * unit);
        PdfRectangle crop = shell.Layout.GetPageMetrics(scaled).CropBox;
        Assert.NotEqual(0, crop.Left);
        PathPoint corner = doubled.Transform(crop.Left, crop.Top);
        Assert.True(shell.Controller.TryGetPagePoint(corner.X + 0.01, corner.Y + 0.01, out PagePoint inside));
        Assert.Equal(scaled, inside.PageIndex);
        Assert.Equal(crop.Left, inside.X, 1);
        Assert.Equal(crop.Top, inside.Y, 1);
    });

    [Fact]
    public void A_point_off_every_page_an_unknown_page_and_a_closed_document_have_no_geometry() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(3));

        // The padding around the first page is not a page.
        Assert.False(shell.Controller.TryGetPagePoint(0.5, 0.5, out PagePoint none));
        Assert.Equal(default, none);

        // Nor is the gap between two pages; a step into either page is on it.
        Assert.True(shell.Controller.TryGetPageTransform(0, out Matrix first));
        Assert.True(shell.Controller.TryGetPageTransform(1, out Matrix second));
        PdfRectangle upper = shell.Layout.GetPageMetrics(0).CropBox;
        PdfRectangle lower = shell.Layout.GetPageMetrics(1).CropBox;
        PathPoint bottom = first.Transform(upper.Left + 10, upper.Bottom);
        PathPoint top = second.Transform(lower.Left + 10, lower.Top);
        Assert.True(top.Y > bottom.Y);
        Assert.False(shell.Controller.TryGetPagePoint(bottom.X, (bottom.Y + top.Y) / 2, out _));
        Assert.True(shell.Controller.TryGetPagePoint(bottom.X, bottom.Y - 1, out PagePoint above));
        Assert.Equal(0, above.PageIndex);
        Assert.True(shell.Controller.TryGetPagePoint(top.X, top.Y + 1, out PagePoint below));
        Assert.Equal(1, below.PageIndex);

        Assert.False(shell.Controller.TryGetPageTransform(-1, out Matrix before));
        Assert.Equal(Matrix.Identity, before);
        Assert.False(shell.Controller.TryGetPageTransform(3, out Matrix after));
        Assert.Equal(Matrix.Identity, after);

        shell.Controller.CloseDocument();
        Assert.False(shell.Controller.TryGetPagePoint(200, 300, out _));
        Assert.False(shell.Controller.TryGetPageTransform(0, out Matrix closed));
        Assert.Equal(Matrix.Identity, closed);
    });

    [Fact]
    public void The_viewport_change_is_reported_once_per_frame_that_moves_the_pages_and_never_by_an_idle_frame() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(6), height: 300);
        int changes = 0;
        shell.Controller.ViewportChanged += (_, _) => changes++;

        // Nothing moves: no report, however many frames run.
        await shell.SettleAsync();
        Frame(shell);
        Frame(shell);
        Assert.Equal(0, changes);

        // A wheel scroll within page 1: the page stays, so no state change tells a host; the viewport report does.
        shell.Controller.Wheel(0, 1, WheelDeltaMode.Line, InputModifiers.None, 100, 100);
        Assert.Equal(0, changes); // only a frame reports
        Frame(shell);
        Assert.Equal(1, changes); // one frame, one report
        await shell.SettleAsync();
        Assert.True(shell.Viewport.Y > 0);
        Assert.Equal(0, shell.Controller.Input!.CurrentPage);
        Assert.True(Settled(shell, ref changes) > 0);

        // A zoom.
        Assert.True(shell.Controller.KeyDown("+", InputModifiers.None));
        await shell.SettleAsync();
        Assert.True(Settled(shell, ref changes) > 0);

        // A resize, and another pixel ratio at the same view size.
        shell.Controller.Resize(500, 300, shell.Ratio);
        await shell.SettleAsync();
        Assert.True(Settled(shell, ref changes) > 0);
        shell.Controller.Resize(500, 300, shell.Ratio * 1.25);
        await shell.SettleAsync();
        Assert.True(Settled(shell, ref changes) > 0);

        // The same device pixels at another pixel ratio: the viewport is the same, the view coordinates are not.
        Viewport pixels = shell.Viewport;
        shell.Controller.Resize(250, 150, shell.Ratio * 2.5);
        await shell.SettleAsync();
        Assert.Equal(pixels, shell.Viewport);
        Assert.True(Settled(shell, ref changes) > 0);

        // Another layout of the same pages.
        shell.Controller.SetLayoutOptions(new PageLayoutOptions().WithMode(PageLayoutMode.TwoUpContinuous));
        await shell.SettleAsync();
        Assert.True(Settled(shell, ref changes) > 0);

        // The view hides the pages (its reading mode) and shows them again: each is one report, from the next frame.
        shell.Controller.SetPagesHidden(true);
        Assert.Equal(0, changes);
        Frame(shell);
        Assert.Equal(1, Settled(shell, ref changes));
        shell.Controller.SetPagesHidden(false);
        Frame(shell);
        Assert.Equal(1, Settled(shell, ref changes));

        // Another document.
        await shell.Controller.OpenAsync(_ => Task.FromResult(DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options())), ownsSession: true, null);
        await shell.SettleAsync();
        Assert.True(Settled(shell, ref changes) > 0);

        // Closing the document: one report (there is no geometry any more), then silence.
        shell.Controller.CloseDocument();
        Frame(shell);
        Assert.Equal(1, changes);
        Frame(shell);
        Assert.Equal(1, changes);
    });

    [Fact]
    public void A_handler_that_closes_the_document_ends_its_frame_and_hears_of_the_close_from_the_next() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(6), height: 300);
        int changes = 0;
        shell.Controller.ViewportChanged += (_, _) =>
        {
            if (++changes == 1)
            {
                shell.Controller.CloseDocument();
            }
        };

        // The frame that reports the scroll runs the handler, which closes the document under it.
        shell.Controller.Wheel(0, 1, WheelDeltaMode.Line, InputModifiers.None, 100, 100);
        Frame(shell);
        Assert.Equal(1, changes);
        Assert.False(shell.Controller.TryGetPageTransform(0, out _));

        // The next frame is blank and reports that the geometry is gone; then nothing more.
        Frame(shell);
        Assert.Equal(2, changes);
        Frame(shell);
        Assert.Equal(2, changes);
    });

    [Fact]
    public void The_view_maps_points_reports_viewport_changes_and_has_no_page_geometry_while_it_reflows() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(6), Shell.Options());
        using var view = new PdfView();
        int changes = 0;
        view.ViewportChanged += (_, _) => changes++;

        // Opening the first document is reported.
        view.Measure(new System.Windows.Size(400, 600));
        view.Arrange(new System.Windows.Rect(0, 0, 400, 600));
        view.UpdateLayout();
        view.Session = session;
        await PdfToolbarTests.SettleAsync(view);
        Assert.True(changes > 0);
        changes = 0;

        // The middle of page 1's crop box, through the transform, is under that view point.
        PdfRectangle crop = view.Controller.Zoom!.Layout.GetPageMetrics(0).CropBox;
        double x = (crop.Left + crop.Right) / 2;
        double y = crop.Top - 20;
        Assert.True(view.TryGetPageTransform(0, out Matrix transform));
        PathPoint at = transform.Transform(x, y);
        Assert.InRange(at.X, 0, view.ActualWidth);
        Assert.InRange(at.Y, 0, view.ActualHeight);
        Assert.True(view.TryGetPagePoint(at.X, at.Y, out PagePoint point));
        Assert.Equal(0, point.PageIndex);
        Assert.Equal(x, point.X, 6);
        Assert.Equal(y, point.Y, 6);

        // A scroll moves the pages under the view: the event fires and the same page point is higher up.
        view.ScrollBy(0, 30);
        await PdfToolbarTests.SettleAsync(view);
        Assert.True(changes > 0);
        Assert.True(view.TryGetPageTransform(0, out Matrix scrolled));
        Assert.Equal(at.Y - 30, scrolled.Transform(x, y).Y, 3);

        // The reflow reading mode shows no pages: no geometry, and the switch is reported, as is the switch back.
        changes = 0;
        view.ViewMode = ViewMode.Reflow;
        Assert.False(view.TryGetPagePoint(at.X, at.Y, out _));
        Assert.False(view.TryGetPageTransform(0, out Matrix reflowing));
        Assert.Equal(Matrix.Identity, reflowing);
        await WaitForAsync(view, () => changes > 0);

        changes = 0;
        view.ViewMode = ViewMode.Pages;
        await WaitForAsync(view, () => changes > 0);
        Assert.True(view.TryGetPageTransform(0, out _));
    });

    [Fact]
    public void A_state_handler_that_changes_what_the_frame_showed_puts_the_report_off_to_the_frame_that_shows_it() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(6), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        ViewerController controller = view.Controller;
        int changes = 0;
        view.ViewportChanged += (_, _) => changes++;
        Action? interfere = null;
        view.StateChanged += (_, _) =>
        {
            Action? once = interfere;
            interfere = null;
            once?.Invoke();
        };

        Action[] interferences =
        [
            () => view.ZoomBy(1.1), // moves the view
            () => controller.SetPagesHidden(true), // hides the pages
            () => controller.Resize(controller.Width / 2, controller.Height / 2, controller.PixelRatio * 2), // the same device pixels at another pixel ratio
        ];
        foreach (Action interference in interferences)
        {
            controller.SetPagesHidden(false);
            await PdfToolbarTests.SettleAsync(view);
            changes = 0;
            interfere = interference;

            // The zoom changes the view's state in the next frame, whose state report runs the handler after the frame was composed:
            // the mapping no longer answers for what that frame shows, so it reports nothing.
            view.ZoomBy(1.25);
            view.RunFrame();
            Assert.Null(interfere);
            Assert.Equal(0, changes);

            // The frame that shows the handler's change reports it.
            view.RunFrame();
            Assert.Equal(1, changes);
        }
    });

    private static async Task WaitForAsync(PdfView view, Func<bool> condition)
    {
        for (int i = 0; i < 3000 && !condition(); i++)
        {
            await Sta.YieldAsync();
            view.RunFrame();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), "the viewport change was not reported");
    }

    private static void Frame(Shell shell)
    {
        shell.Clock.Advance(TimeSpan.FromMilliseconds(16));
        shell.Controller.Frame();
    }

    // The reports since the last call; then two idle frames must add none.
    private static int Settled(Shell shell, ref int changes)
    {
        int reported = changes;
        Frame(shell);
        Frame(shell);
        Assert.Equal(reported, changes);
        changes = 0;
        return reported;
    }

    private static int PageTurned(Shell shell, int rotation, double userUnit)
    {
        for (int page = 0; page < shell.Layout.PageCount; page++)
        {
            PageMetrics metrics = shell.Layout.GetPageMetrics(page);
            if (shell.Layout.GetPageRotation(page) == rotation && metrics.UserUnit == userUnit)
            {
                return page;
            }
        }

        Assert.Fail($"page-rotation.pdf has no page turned {rotation} degrees with a user unit of {userUnit}.");
        return -1;
    }

    private static void AssertLinear(Matrix transform, double a, double b, double c, double d)
    {
        Assert.Equal(a, transform.A, 9);
        Assert.Equal(b, transform.B, 9);
        Assert.Equal(c, transform.C, 9);
        Assert.Equal(d, transform.D, 9);
    }
}
