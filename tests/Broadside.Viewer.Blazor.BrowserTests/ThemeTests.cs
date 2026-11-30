using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The viewer's colors come from <c>ViewerOptions.Theme</c> as CSS custom properties (#665): the sample's <c>?theme=</c> sets it, the
/// canvas draws with them, and an app's own CSS rule for a property wins over the viewer's.
/// </summary>
public sealed class ThemeTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task The_light_theme_is_the_default()
    {
        IPage page = await OpenAsync(string.Empty);
        Assert.Equal("#e8e8ecff", await PropertyAsync(page, "--broadside-background"));
        Assert.Equal("#337aff55", await PropertyAsync(page, "--broadside-selection"));
    }

    [Fact]
    public async Task A_theme_reaches_the_viewer_and_the_toolbar_and_paints_the_canvas()
    {
        IPage page = await OpenAsync("?theme=highcontrast");
        Assert.Equal("#000000ff", await PropertyAsync(page, "--broadside-background"));
        Assert.Equal("#0000e099", await PropertyAsync(page, "--broadside-selection"));
        Assert.Equal("#8c4600cc", await PropertyAsync(page, "--broadside-search-match"));

        await page.Locator("[data-panel-button=view]").ClickAsync();
        ILocator toolbar = page.Locator("[data-sheet=view] .bs-toolbar");
        await toolbar.WaitForAsync();
        Assert.Equal("#000000ff", await toolbar.EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('--broadside-chrome').trim()"));

        // The space around the pages on the canvas is the theme's background (black), not the light gray.
        int[] corner = await page.EvaluateAsync<int[]>(
            "() => Array.from(document.querySelector('.bs-viewer > canvas').getContext('2d').getImageData(1, 1, 1, 1).data)");
        Assert.Equal([0, 0, 0], corner[..3]);
    }

    [Fact]
    public async Task An_app_rule_overrides_a_theme_property()
    {
        IPage page = await OpenAsync(string.Empty);
        await page.AddStyleTagAsync(new PageAddStyleTagOptions { Content = ".bs-viewer{--broadside-selection:#ff0000ff}" });
        Assert.Equal("#ff0000ff", await PropertyAsync(page, "--broadside-selection"));
    }

    private static Task<string> PropertyAsync(IPage page, string name) =>
        page.EvaluateAsync<string>("name => getComputedStyle(document.querySelector('.bs-viewer')).getPropertyValue(name).trim()", name);

    private async Task<IPage> OpenAsync(string query)
    {
        BrowserHost.RequireApp();
        IBrowser browser = await host.GetBrowserAsync("chromium");
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(host.AppAddress + query);
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 2 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);
        return page;
    }
}
