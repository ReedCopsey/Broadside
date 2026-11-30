using Broadside.Annotations;
using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The comments tab of the sample's <c>PdfSidebar</c> (#666): a picked file's note lists as one thread with its reply inside; a click
/// opens the thread, whose review state and reply box go through the viewer's annotation layer.
/// </summary>
public sealed class CommentThreadViewTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    [Fact]
    public async Task A_notes_thread_opens_on_click_and_takes_a_review_state_and_a_reply()
    {
        BrowserHost.RequireApp();
        string file = Path.Combine(Path.GetTempPath(), $"broadside-comments-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(file, Sample(), TestContext.Current.CancellationToken);
        try
        {
            IBrowser browser = await host.GetBrowserAsync("chromium");
            await using IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
            IPage page = await context.NewPageAsync();
            await page.GotoAsync(host.AppAddress.ToString());
            await page.WaitForFunctionAsync("() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 0; }", null, Wait);
            await page.Locator(".bs-viewer input.bs-file-input").First.SetInputFilesAsync(file);
            await page.WaitForFunctionAsync("() => Number(document.querySelector('.bs-viewer')?.dataset.pageCount) === 1", null, Wait);

            await page.Locator("[data-panel-button=view]").ClickAsync();
            ILocator sidebar = page.Locator("[data-sheet=view] .bs-sidebar");
            await sidebar.WaitForAsync();
            await sidebar.Locator("[data-tab=annotations]").ClickAsync();
            ILocator item = sidebar.Locator("[data-panel=annotations] [data-annotation]");
            await item.WaitForAsync();
            Assert.Equal(1, await item.CountAsync()); // the reply is inside the thread

            await item.ClickAsync();
            ILocator thread = sidebar.Locator("[data-thread]");
            await thread.WaitForAsync();
            Assert.Equal("Bob: Agreed", await thread.Locator("[data-comment-reply]").InnerTextAsync());

            await thread.Locator("[data-review-state=Accepted]").ClickAsync();
            await page.WaitForFunctionAsync("() => document.querySelector('[data-sheet=view] [data-review-state=Accepted]')?.getAttribute('aria-pressed') === 'true'", null, Wait);
            Assert.EndsWith("[Accepted]", await item.InnerTextAsync(), StringComparison.Ordinal);

            await thread.Locator("[data-comment-reply-box]").FillAsync("Thanks");
            await thread.Locator("[data-comment-reply-box]").PressAsync("Enter");
            await page.WaitForFunctionAsync("() => document.querySelectorAll('[data-sheet=view] [data-comment-reply]').length === 2", null, Wait);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>One page: a note by Carol with a hidden reply by Bob.</summary>
    private static byte[] Sample()
    {
        using PdfDocument document = PdfDocument.Create();
        PdfPage page = document.Pages[0];
        PdfTextAnnotation note = page.AddTextAnnotation(new PdfRectangle(100, 700, 120, 720), "Check this clause", new PdfAnnotationOptions().WithTitle("Carol"));
        page.AddReply(note, "Agreed", new PdfAnnotationOptions().WithTitle("Bob"));
        using var output = new MemoryStream();
        document.Save(output);
        return output.ToArray();
    }
}
