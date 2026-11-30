using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The <c>PdfPageOrganizer</c> component bound to the sample's real <c>PdfViewer</c> (#654, "Organize pages" in the Pages panel): it lists
/// the viewer's pages and draws their thumbnails; clicks with modifiers and keys select; a drag and drop moves a page (its thumbnail
/// moves with it, not drawn again); Delete, the rotate button and the "+" gaps edit the document; the viewer's page count follows every
/// change, and Ctrl+Z on the viewer undoes them.
/// </summary>
public sealed class PageOrganizerViewTests(BrowserHost host)
{
    private const string Grid = ".bs-organizer-grid";
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task The_organizer_selects_moves_rotates_inserts_and_deletes_pages_and_the_viewer_follows_and_undoes()
    {
        BrowserHost.RequireApp();
        IBrowser browser = await host.GetBrowserAsync("chromium");
        await using IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(host.AppAddress.ToString());
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 2 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);
        int count = int.Parse(await page.EvalOnSelectorAsync<string>(".bs-viewer", "v => v.dataset.pageCount"), System.Globalization.CultureInfo.InvariantCulture);

        await page.Locator("[data-panel-button=pages]").ClickAsync();
        await page.Locator("[data-action=organize-pages]").CheckAsync();
        ILocator grid = page.Locator(Grid);
        await grid.WaitForAsync();
        await WaitForCountAsync(page, count);
        Assert.Equal("Page 1", await Option(page, 0).GetAttributeAsync("aria-label"));
        Assert.Equal("Page 2", await Option(page, 1).GetAttributeAsync("aria-label"));
        await page.WaitForFunctionAsync($"() => Number(document.querySelector('{Grid}').dataset.rendered) >= 3", null, Wait);

        // Click, Ctrl+click, Shift+click.
        await Option(page, 0).ClickAsync();
        await SelectedAsync(page, [0]);
        await Option(page, 2).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.ControlOrMeta] });
        await SelectedAsync(page, [0, 2]);
        await Option(page, 1).ClickAsync(new LocatorClickOptions { Modifiers = [KeyboardModifier.Shift] });
        await SelectedAsync(page, [1, 2]);

        // Arrow keys move the selection and the focus.
        await page.Keyboard.PressAsync("ArrowLeft");
        await SelectedAsync(page, [0]);
        await page.WaitForFunctionAsync($"() => document.activeElement === document.querySelector('{Grid} [data-page=\"0\"] [role=option]')", null, Wait);

        // A drag of page 1 onto the right half of page 3 moves it after page 3; its thumbnail moves with it.
        string first = (await Option(page, 0).Locator("img").GetAttributeAsync("src"))!;
        string third = (await Option(page, 2).Locator("img").GetAttributeAsync("src"))!;
        ILocator target = Option(page, 2);
        LocatorBoundingBoxResult box = (await target.BoundingBoxAsync())!;
        await Option(page, 0).DragToAsync(target, new LocatorDragToOptions { TargetPosition = new TargetPosition { X = box.Width - 6, Y = box.Height / 2 } });
        await page.WaitForFunctionAsync(
            "src => document.querySelector(\"" + Grid + " [data-page='2'] img\")?.getAttribute('src') === src", first, Wait);
        Assert.Equal(third, await Option(page, 1).Locator("img").GetAttributeAsync("src"));
        await SelectedAsync(page, [2]);
        Assert.Equal(count, await ViewerCountAsync(page));

        // Delete removes the selected page, from the grid and the viewer.
        await Option(page, 2).FocusAsync();
        await page.Keyboard.PressAsync("Delete");
        await WaitForCountAsync(page, count - 1);
        await WaitForViewerCountAsync(page, count - 1);

        // The "+" at the end inserts a blank page; the rotate button turns page 1 (its thumbnail is drawn again).
        await page.Locator(Grid + " .bs-organizer-end").ClickAsync();
        await WaitForCountAsync(page, count);
        await WaitForViewerCountAsync(page, count);
        string before = (await Option(page, 0).Locator("img").GetAttributeAsync("src"))!;
        ILocator cell = page.Locator($"{Grid} [data-page='0']");
        await cell.HoverAsync();
        ILocator rotate = cell.Locator(".bs-organizer-rotate");
        Assert.Equal("Rotate page 1 clockwise", await rotate.GetAttributeAsync("aria-label"));
        await rotate.ClickAsync();
        await page.WaitForFunctionAsync(
            "src => { const i = document.querySelector(\"" + Grid + " [data-page='0'] img\"); return i && i.getAttribute('src') !== src; }", before, Wait);

        // The command row acts on the selection: the inserted page, selected when it was inserted.
        await SelectedAsync(page, [count - 1]);
        await page.Locator("[data-command='organizer.rotate-right']").ClickAsync();

        // Ctrl+Z on the viewer undoes every step, back to the document as it was.
        await page.Locator(".bs-viewer").FocusAsync();
        for (int i = 0; i < 5; i++)
        {
            await page.Keyboard.PressAsync("ControlOrMeta+z");
        }

        await WaitForCountAsync(page, count);
        await WaitForViewerCountAsync(page, count);
        await page.WaitForFunctionAsync(
            "src => document.querySelector(\"" + Grid + " [data-page='0'] img\")?.getAttribute('src') === src", first, Wait);
    }

    [Fact]
    public async Task A_drag_held_near_the_grids_bottom_edge_scrolls_it()
    {
        BrowserHost.RequireApp();
        IBrowser browser = await host.GetBrowserAsync("chromium");
        await using IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 700 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(host.AppAddress.ToString());
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 2 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);
        await page.Locator("[data-panel-button=pages]").ClickAsync();
        await page.Locator("[data-action=organize-pages]").CheckAsync();
        ILocator grid = page.Locator(Grid);
        await grid.WaitForAsync();

        // Blank pages until the grid overflows what scrolls it (the grid, or here the sample's panel; no more than 40).
        const string scroller = "g => { for (let e = g; e; e = e.parentElement) { const o = getComputedStyle(e).overflowY; if ((o === 'auto' || o === 'scroll') && e.scrollHeight > e.clientHeight + 20) return e; } return null; }";
        for (int i = 0; i < 40 && await grid.EvaluateAsync<bool>("g => (" + scroller + ")(g) === null"); i++)
        {
            int before = await grid.EvaluateAsync<int>("g => g.querySelectorAll('[role=option]').length");
            await page.Locator(Grid + " .bs-organizer-end").ClickAsync();
            await WaitForCountAsync(page, before + 1);
        }

        Assert.True(await grid.EvaluateAsync<bool>("g => (" + scroller + ")(g) !== null"), "The grid does not scroll.");
        await grid.EvaluateAsync("g => { (" + scroller + ")(g).scrollTop = 0; }");
        LocatorBoundingBoxResult from = (await Option(page, 0).BoundingBoxAsync())!;
        float[] box = await grid.EvaluateAsync<float[]>("g => { const r = (" + scroller + ")(g).getBoundingClientRect(); return [r.x, r.y, r.width, r.height]; }");
        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2) + 30, new MouseMoveOptions { Steps = 3 });
        await page.Mouse.MoveAsync(box[0] + (box[2] / 2), box[1] + box[3] - 4, new MouseMoveOptions { Steps = 5 });
        await page.WaitForFunctionAsync("g => (" + scroller + ")(g).scrollTop > 40", await grid.ElementHandleAsync(), Wait);
        await page.Mouse.UpAsync();
    }

    private static ILocator Option(IPage page, int index) => page.Locator($"{Grid} [data-page='{index}'] [role=option]");

    private static Task<IJSHandle> WaitForCountAsync(IPage page, int count) =>
        page.WaitForFunctionAsync($"n => document.querySelectorAll('{Grid} [role=option]').length === n", count, Wait);

    private static Task<IJSHandle> WaitForViewerCountAsync(IPage page, int count) =>
        page.WaitForFunctionAsync("n => Number(document.querySelector('.bs-viewer').dataset.pageCount) === n", count, Wait);

    private static async Task<int> ViewerCountAsync(IPage page) =>
        int.Parse(await page.EvalOnSelectorAsync<string>(".bs-viewer", "v => v.dataset.pageCount"), System.Globalization.CultureInfo.InvariantCulture);

    private static Task<IJSHandle> SelectedAsync(IPage page, int[] pages) =>
        page.WaitForFunctionAsync(
            "pages => JSON.stringify([...document.querySelectorAll('" + Grid + " [role=option][aria-selected=true]')].map(o => Number(o.closest('[data-page]').dataset.page))) === JSON.stringify(pages)",
            pages,
            Wait);
}
