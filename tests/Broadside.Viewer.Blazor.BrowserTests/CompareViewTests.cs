using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The sample's compare view (<c>?compare=1</c>, #680): the corpus pair compare-original.pdf and compare-revised.pdf in two viewers that
/// follow each other's page, the list of changes, and the overlay mode.
/// </summary>
public sealed class CompareViewTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task Scrolling_one_view_brings_the_other_to_the_paired_page_and_the_list_steps_through_the_changes()
    {
        BrowserHost.RequireApp();
        IBrowser browser = await host.GetBrowserAsync("chromium");
        await using IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1400, Height = 900 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(new Uri(host.AppAddress, "?compare=1&worker=0").ToString());
        ILocator compare = page.Locator(".bs-compare");
        await compare.WaitForAsync();
        await page.WaitForFunctionAsync("() => document.querySelectorAll('.bs-compare [data-compare-change]').length === 3", null, Wait);
        await page.WaitForFunctionAsync("() => Number(document.querySelector('[data-compare-side=revised] .bs-viewer')?.dataset.pageCount) === 3", null, Wait);

        // The list: the replaced word, the inserted paragraph, the inserted page.
        Assert.Equal(["Replaced", "Inserted", "PageInserted"], await compare.Locator("[data-compare-change]").EvaluateAllAsync<string[]>("items => items.map(i => i.dataset.compareChange)"));
        Assert.Equal("Page 1: \"delivery.\" replaced by \"acceptance.\"", await compare.Locator("[data-compare-change]").First.InnerTextAsync());

        // Picking the inserted page shows it on the right; the original stays on the page before it, under a placeholder.
        await compare.Locator("[data-compare-change=PageInserted]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('[data-compare-side=revised] .bs-viewer')?.dataset.currentPage === '2'", null, Wait);
        await page.WaitForFunctionAsync("() => document.querySelector('[data-compare-placeholder=original]') !== null", null, Wait);
        Assert.Equal("1", await compare.Locator("[data-compare-side=original] .bs-viewer").GetAttributeAsync("data-current-page"));

        // Overlay mode draws the pair in one image.
        await compare.Locator("[data-compare-overlay]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('[data-compare-overlay-image]')?.naturalWidth > 0", null, Wait);
        Assert.Equal("overlay", await compare.GetAttributeAsync("data-compare-mode"));
    }
}
