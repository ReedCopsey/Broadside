using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The Blazor shell's measurement tools (#667), through the measure command of the sample's annotate panel: a distance drag over the
/// canvas draws its live reading in the theme's chrome colors, and the reading goes when the line is committed.
/// </summary>
public sealed class MeasureToolRoutingTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task A_distance_drag_draws_its_live_reading_until_released()
    {
        BrowserHost.RequireApp();
        IBrowser browser = await host.GetBrowserAsync("chromium");
        await using IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(host.AppAddress.ToString());
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 0 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);

        if (await page.Locator("[data-sheet=annotate]").CountAsync() == 0)
        {
            await page.Locator("[data-panel-button=annotate]").ClickAsync();
        }

        ILocator measure = page.Locator("[data-section=measure] select[data-command='measure']");
        await measure.WaitForAsync();
        await measure.SelectOptionAsync("1"); // Distance

        ILocator canvas = page.Locator(".bs-viewer canvas");
        LocatorBoundingBoxResult box = (await canvas.BoundingBoxAsync())!;
        float x = box.X + (box.Width / 2), y = box.Y + 150;
        await page.Mouse.MoveAsync(x - 80, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y, new MouseMoveOptions { Steps = 4 });
        await page.Mouse.MoveAsync(x + 80, y, new MouseMoveOptions { Steps = 4 });
        await page.WaitForFunctionAsync("() => (document.querySelector('.bs-viewer')?.dataset.measureReadout ?? '').endsWith(' pt')", null, Wait);
        await page.Mouse.UpAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.measureReadout === undefined", null, Wait);
    }
}
