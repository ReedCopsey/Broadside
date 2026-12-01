using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The Blazor shell's content-editing mode (#679): a text block edited in place opens the field editor's input over the block; Enter
/// replaces the block's text, Escape abandons the edit.
/// </summary>
public sealed class ContentEditingViewTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task The_field_editor_edits_a_text_block_in_place()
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

        await page.Locator("[data-action=edit-content-text]").ClickAsync();
        ILocator editor = page.Locator(".bs-viewer input.bs-field");
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === 'input'", null, Wait);
        await page.WaitForFunctionAsync("() => getComputedStyle(document.querySelector('.bs-viewer input.bs-field')).visibility === 'visible'", null, Wait);
        string original = await editor.InputValueAsync();
        Assert.False(string.IsNullOrWhiteSpace(original));
        Assert.True(await page.Locator("[data-input=edit-content]").IsCheckedAsync());

        // Escape abandons the edit: the next edit starts from the same text.
        await editor.FillAsync("never written");
        await editor.PressAsync("Escape");
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === undefined", null, Wait);
        await page.Locator("[data-action=edit-content-text]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === 'input'", null, Wait);
        Assert.Equal(original, await editor.InputValueAsync());

        // Enter replaces the block's text.
        await editor.FillAsync("Edited in place");
        await editor.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === undefined", null, Wait);
        await page.Locator("[data-action=edit-content-text]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer')?.dataset.fieldEditor === 'input'", null, Wait);
        Assert.Equal("Edited in place", await editor.InputValueAsync());
    }
}
