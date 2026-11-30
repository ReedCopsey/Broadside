using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The viewer's text and direction follow <c>ViewerOptions.Culture</c> (#665): the sample's <c>?culture=</c> sets it. A right-to-left
/// culture lays the toolbar, the sidebar and its panels out right to left while the pages stay as they are; the pseudo-locale shows
/// every built-in label through the text table.
/// </summary>
public sealed class LocalizationTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task A_right_to_left_culture_flows_the_toolbar_and_panels_but_not_the_pages()
    {
        IPage page = await OpenViewPanelAsync("ar");
        await page.Locator("[data-sheet=view] .bs-toolbar[dir=rtl]").WaitForAsync();
        await page.Locator("[data-sheet=view] .bs-sidebar[dir=rtl]").WaitForAsync();
        await page.Locator("[data-sheet=view] .bs-sidebar .bs-panel[dir=rtl]").WaitForAsync();

        // The pages are never mirrored: the viewer and its canvas keep the document's direction.
        Assert.Null(await page.Locator(".bs-viewer").First.GetAttributeAsync("dir"));
        Assert.Equal("ltr", await page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.bs-viewer > canvas')).direction"));
    }

    [Fact]
    public async Task A_left_to_right_culture_leaves_the_toolbar_without_a_direction()
    {
        IPage page = await OpenViewPanelAsync("en-US");
        ILocator toolbar = page.Locator("[data-sheet=view] .bs-toolbar");
        await toolbar.WaitForAsync();
        Assert.Null(await toolbar.GetAttributeAsync("dir"));
        Assert.Equal("Zoom in", await toolbar.Locator("[data-command='zoom.in']").GetAttributeAsync("aria-label"));
    }

    [Fact]
    public async Task The_pseudo_locale_reaches_the_toolbar_and_the_sidebar()
    {
        IPage page = await OpenViewPanelAsync("qps-ploc");
        ILocator toolbar = page.Locator("[data-sheet=view] .bs-toolbar");
        await toolbar.WaitForAsync();

        // Pseudo-localized text is bracketed and accented ("Zoom in" -> "[Ẑööɱ îñ ··]"): none of it bypassed the table.
        string zoomIn = await toolbar.Locator("[data-command='zoom.in']").GetAttributeAsync("aria-label") ?? string.Empty;
        Assert.StartsWith("[", zoomIn, StringComparison.Ordinal);
        Assert.DoesNotContain("Zoom in", zoomIn, StringComparison.Ordinal);
        Assert.StartsWith("[", await toolbar.GetAttributeAsync("aria-label") ?? string.Empty, StringComparison.Ordinal);
        string tab = await page.Locator("[data-sheet=view] .bs-sidebar [data-tab=outline]").InnerTextAsync();
        Assert.StartsWith("[", tab, StringComparison.Ordinal);
    }

    private async Task<IPage> OpenViewPanelAsync(string culture)
    {
        BrowserHost.RequireApp();
        IBrowser browser = await host.GetBrowserAsync("chromium");
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(host.AppAddress + "?culture=" + culture);
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 2 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);
        await page.Locator("[data-panel-button=view]").ClickAsync();
        await page.Locator("[data-sheet=view] .bs-toolbar").WaitForAsync();
        return page;
    }
}
