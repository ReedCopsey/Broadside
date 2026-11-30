using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// Editing a free text in place in the Blazor shell (#752): the field editor's text area opens over the box, styled from the box's
/// default appearance; Tab commits its text, Escape cancels.
/// </summary>
public sealed class FreeTextEditingTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task The_field_editor_edits_a_free_text_in_place()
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

        await page.Locator("[data-action=add-text]").ClickAsync();
        await page.Locator("[data-action=edit-text]").ClickAsync();
        ILocator editor = page.Locator(".bs-viewer textarea.bs-field");
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === 'textarea'", null, Wait);
        await page.WaitForFunctionAsync("() => getComputedStyle(document.querySelector('.bs-viewer textarea.bs-field')).visibility === 'visible'", null, Wait);
        Assert.Equal("Typed with Broadside", await editor.InputValueAsync());
        Assert.Equal("left", await editor.EvaluateAsync<string>("e => e.style.textAlign"));
        Assert.StartsWith("Helvetica", await editor.EvaluateAsync<string>("e => e.style.fontFamily"), StringComparison.Ordinal);

        // Tab commits the text to the annotation: the next edit starts from it.
        await editor.FillAsync("Edited in place");
        await editor.PressAsync("Tab");
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === undefined", null, Wait);
        await page.Locator("[data-action=edit-text]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === 'textarea'", null, Wait);
        Assert.Equal("Edited in place", await editor.InputValueAsync());

        // Escape abandons an edit: the text stays.
        await editor.FillAsync("never written");
        await editor.PressAsync("Escape");
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === undefined", null, Wait);
        await page.Locator("[data-action=edit-text]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === 'textarea'", null, Wait);
        Assert.Equal("Edited in place", await editor.InputValueAsync());
    }
}
