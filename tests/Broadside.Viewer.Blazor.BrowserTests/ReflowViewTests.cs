using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The reading mode (#693): the document's text as HTML with the semantics of its blocks, headings as <c>h1</c> to <c>h6</c>, list items
/// as <c>li</c> with their depth, notes, links, tables and figures, in place of the canvas; the sample's <c>?mode=reflow</c> starts in it.
/// </summary>
public sealed class ReflowViewTests(BrowserHost host)
{
    private static readonly PageWaitForSelectorOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task Detected_headings_and_lists_are_emitted_as_headings_and_list_items()
    {
        IPage page = await OpenAsync("layout-headings-lists.pdf");
        ILocator reflow = page.Locator(".bs-reflow");

        Assert.Equal("Reading mode", await reflow.GetAttributeAsync("aria-label"));
        Assert.Equal("Headings and Lists", await reflow.Locator("h1").TextContentAsync());
        Assert.Equal(["1 Bulleted items", "2 Numbered items"], await reflow.Locator("h2").AllTextContentsAsync());
        Assert.Equal(["1.1 Three levels", "2.1 Closing"], await reflow.Locator("h3").AllTextContentsAsync());
        Assert.Equal(["i. a roman item at the third level", "ii. and a second roman item"], await reflow.Locator("li[aria-level='3']").AllTextContentsAsync());
        Assert.True(await reflow.Locator("ul > li").CountAsync() >= 18);

        // The screen reader sees the same structure.
        string snapshot = await reflow.AriaSnapshotAsync();
        Assert.Contains("heading \"Headings and Lists\" [level=1]", snapshot, StringComparison.Ordinal);
        Assert.Contains("listitem: • The third item closes the list.", snapshot, StringComparison.Ordinal);

        // The pages are hidden while the reading mode shows.
        Assert.Equal("none", await page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.bs-viewer > canvas')).display"));

        // The sample's toolbar switches back to the pages.
        await page.Locator("[data-panel-button=view]").ClickAsync();
        await page.Locator("[data-sheet=view] [data-command='view.readingMode']").ClickAsync();
        await page.WaitForFunctionAsync("() => !document.querySelector('.bs-reflow')", null, new PageWaitForFunctionOptions { Timeout = 120_000 });
        Assert.Equal("block", await page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('.bs-viewer > canvas')).display"));
    }

    [Fact]
    public async Task A_tagged_page_keeps_its_link_note_table_and_figure_with_alternate_text()
    {
        IPage page = await OpenAsync("layout-tagged.pdf");
        ILocator reflow = page.Locator(".bs-reflow");

        Assert.Equal("Results", await reflow.Locator("h1").TextContentAsync());
        Assert.Equal("en-US", await reflow.Locator("h1").GetAttributeAsync("lang"));
        Assert.Equal("https://example.com/report", await reflow.Locator("p a").GetAttributeAsync("href"));
        Assert.Equal("1 Fetched in 2026.", await reflow.Locator("aside[role=note]").TextContentAsync());
        Assert.Equal(["Alpha", "1", "2"], await reflow.Locator("table tr").Nth(2).Locator("td").AllTextContentsAsync());

        // The figure is drawn at the view's width and named by its Alt.
        ILocator figure = reflow.Locator("figure img[alt='A grey square']");
        await figure.WaitForAsync(new LocatorWaitForOptions { Timeout = 120_000 });
        Assert.StartsWith("data:image/png;base64,", await figure.GetAttributeAsync("src"), StringComparison.Ordinal);
    }

    private async Task<IPage> OpenAsync(string file)
    {
        BrowserHost.RequireApp();
        byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Corpus", file), TestContext.Current.CancellationToken);
        host.Serve(file, bytes);
        IBrowser browser = await host.GetBrowserAsync("chromium");
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 400, Height = 800 } });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(new Uri(host.AppAddress, $"?file=../files/{file}&mode=reflow").ToString());
        await page.WaitForSelectorAsync(".bs-reflow h1", Wait);
        return page;
    }
}
