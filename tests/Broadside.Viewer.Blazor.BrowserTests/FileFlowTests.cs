using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The viewer's own file flows in the sample (issue #664, "Viewer file commands" in the Documents panel): <c>file.download</c> saves
/// the open document and hands it to the browser as a download (<c>PdfViewer.DownloadAsync</c>), and a picked encrypted file asks for
/// its password in the viewer's overlay, again after a wrong one.
/// </summary>
public sealed class FileFlowTests(BrowserHost host)
{
    // The corpus file's user password (tests/Corpus/README.md): a test value of the fixture.
    private const string LockedPassword = "pässwort";
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task The_download_command_hands_the_saved_document_to_the_browser()
    {
        BrowserHost.RequireApp();
        IPage page = await OpenAsync();
        await OpenPanelAsync(page);

        IDownload download = await page.RunAndWaitForDownloadAsync(
            () => page.Locator("[data-section=file-commands] [data-command='file.download']").ClickAsync());

        Assert.EndsWith(".pdf", download.SuggestedFilename, StringComparison.Ordinal);
        string path = await download.PathAsync();
        byte[] bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
        using PdfDocument saved = await PdfDocument.OpenAsync(bytes, TestContext.Current.CancellationToken);
        Assert.True(saved.Pages.Count > 0);
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task A_picked_encrypted_file_asks_for_its_password_over_the_viewer()
    {
        BrowserHost.RequireApp();
        IPage page = await OpenAsync();
        string locked = Path.Combine(AppContext.BaseDirectory, "Corpus", "encrypted-user-password.pdf");

        await page.Locator(".bs-viewer input.bs-file-input").First.SetInputFilesAsync(locked);
        ILocator box = page.Locator(".bs-viewer .bs-password");
        await box.WaitForAsync();
        Assert.Contains("encrypted-user-password.pdf", await box.Locator("p").InnerTextAsync(), StringComparison.Ordinal);
        await box.Locator("input[type=password]").FillAsync("not-it");
        await box.Locator("[data-action=password-ok]").ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('.bs-viewer .bs-password p')?.textContent.includes('incorrect')", null, Wait);

        await box.Locator("input[type=password]").FillAsync(LockedPassword);
        await box.Locator("input[type=password]").PressAsync("Enter");
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && !v.querySelector('.bs-password') && Number(v.dataset.pageCount) === 1; }", null, Wait);
        await page.Context.CloseAsync();
    }

    private async Task<IPage> OpenAsync()
    {
        IBrowser browser = await host.GetBrowserAsync("chromium");
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 }, AcceptDownloads = true });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync(host.AppAddress.ToString());
        await page.WaitForFunctionAsync(
            "() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 0 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);
        return page;
    }

    private static async Task OpenPanelAsync(IPage page)
    {
        if (await page.Locator("[data-sheet=open]").CountAsync() == 0)
        {
            await page.Locator("[data-panel-button=open]").First.ClickAsync();
        }

        await page.Locator("[data-section=file-commands] .bs-toolbar").WaitForAsync();
    }
}
