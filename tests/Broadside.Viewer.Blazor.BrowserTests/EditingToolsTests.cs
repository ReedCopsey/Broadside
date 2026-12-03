using System.Runtime.CompilerServices;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Forms;
using Microsoft.Playwright;

namespace Broadside.Viewer.Blazor.BrowserTests;

/// <summary>
/// The Blazor shell's editing input, driven through the sample's Annotate panel (#810): pointer input routed to the annotation tools
/// (#637), Ctrl+Z and Ctrl+Y on the viewer (#638), the signature dialog from an unsigned field and from the Sign button (#639), and the
/// redaction mode's marks, confirmation and apply (#653). The panel lists the page's annotations (<c>data-annotation-count</c>) and the
/// redaction marks (<c>data-redaction-marks</c>); the test file has one page with two lines of text and an unsigned signature field.
/// </summary>
public sealed class EditingToolsTests(BrowserHost host)
{
    private static readonly PageWaitForFunctionOptions Wait = new() { Timeout = 120_000 };

    private const double PageWidth = 612, PageHeight = 792;

    /// <summary>The unsigned signature field, in page space (a US Letter page).</summary>
    private static readonly PdfRectangle FieldArea = new(320, 560, 520, 620);

    [Theory]
    [InlineData("chromium")]
    [InlineData("firefox")]
    public async Task Pointer_input_goes_to_the_active_annotation_tool(string browserName)
    {
        await using Session session = await OpenAsync(browserName);
        IPage page = session.Page;
        await page.Locator("[data-input=annotation-tool]").SelectOptionAsync("Rectangle");
        await DragAsync(page, (0.15, 0.25), (0.35, 0.32));
        await CountAsync(page, 2);
        Assert.Equal("None", await page.Locator("[data-input=annotation-tool]").InputValueAsync()); // a shape tool is not sticky

        // The pen stays active after a stroke.
        await page.Locator("[data-input=annotation-tool]").SelectOptionAsync("Ink");
        await DragAsync(page, (0.15, 0.4), (0.4, 0.46));
        await CountAsync(page, 3);
        Assert.Equal("Ink", await page.Locator("[data-input=annotation-tool]").InputValueAsync());

        // The eraser removes the annotation it is dragged across.
        await page.Locator("[data-input=annotation-tool]").SelectOptionAsync("Eraser");
        await DragAsync(page, (0.1, 0.285), (0.4, 0.285));
        await CountAsync(page, 2);

        // With no tool, a drag on the page adds nothing.
        await page.Locator("[data-input=annotation-tool]").SelectOptionAsync("None");
        await DragAsync(page, (0.6, 0.38), (0.8, 0.44));
        await page.WaitForTimeoutAsync(500);
        await CountAsync(page, 2);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("firefox")]
    public async Task Ctrl_z_and_ctrl_y_undo_and_redo_the_viewers_edits(string browserName)
    {
        await using Session session = await OpenAsync(browserName);
        IPage page = session.Page;
        await page.Locator("[data-input=annotation-tool]").SelectOptionAsync("Rectangle");
        await DragAsync(page, (0.15, 0.25), (0.35, 0.32));
        await CountAsync(page, 2);
        await page.Locator("[data-action=add-box]").ClickAsync();
        await CountAsync(page, 3);

        // The field's widget is not an edit: two undos take the page back to it alone.
        await page.Locator(".bs-viewer").FocusAsync();
        await page.Keyboard.PressAsync("ControlOrMeta+z");
        await CountAsync(page, 2);
        await page.Keyboard.PressAsync("ControlOrMeta+z");
        await CountAsync(page, 1);
        await page.Keyboard.PressAsync("ControlOrMeta+y");
        await CountAsync(page, 2);
        await page.Keyboard.PressAsync("ControlOrMeta+Shift+z");
        await CountAsync(page, 3);

        // Nothing left to redo: the history stays where it is.
        await page.Keyboard.PressAsync("ControlOrMeta+y");
        await page.WaitForTimeoutAsync(500);
        await CountAsync(page, 3);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("firefox")]
    public async Task The_signature_dialog_signs_a_field_and_places_a_signature(string browserName)
    {
        await using Session session = await OpenAsync(browserName);
        IPage page = session.Page;
        ILocator dialog = page.Locator(".bs-viewer .bs-signature-dialog");

        // A click on the unsigned field opens the dialog for it; a typed name goes into the field.
        await ClickAsync(page, ((FieldArea.Left + FieldArea.Right) / 2 / PageWidth, 1 - ((FieldArea.Bottom + FieldArea.Top) / 2 / PageHeight)));
        await dialog.WaitForAsync();
        Assert.Contains("Approver", await dialog.InnerTextAsync(), StringComparison.Ordinal);
        Assert.True(await dialog.GetByRole(AriaRole.Button, new() { Name = "Add signature image" }).IsDisabledAsync()); // nothing to sign with yet
        await dialog.GetByRole(AriaRole.Tab, new() { Name = "Type" }).ClickAsync();
        await dialog.GetByRole(AriaRole.Textbox, new() { Name = "Typed name" }).FillAsync("Ada Lovelace");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Add signature image" }).ClickAsync();
        await dialog.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
        await CountAsync(page, 2); // the field's widget and the signature

        // Cancel places nothing.
        await page.Locator("[data-action=sign]").ClickAsync();
        await dialog.WaitForAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await dialog.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });

        // Without a field: a drawn signature goes where the next click lands, and Ctrl+Z takes it away.
        await page.Locator("[data-action=sign]").ClickAsync();
        await dialog.WaitForAsync();
        LocatorBoundingBoxResult pad = (await dialog.GetByRole(AriaRole.Img, new() { Name = "Signature pad" }).BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(pad.X + 40, pad.Y + 100);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(pad.X + 160, pad.Y + 40, new MouseMoveOptions { Steps = 8 });
        await page.Mouse.MoveAsync(pad.X + 300, pad.Y + 110, new MouseMoveOptions { Steps = 8 });
        await page.Mouse.UpAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Add signature image" }).ClickAsync();
        await dialog.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
        await ClickAsync(page, (0.3, 0.42));
        await CountAsync(page, 3);
        await page.Locator(".bs-viewer").FocusAsync();
        await page.Keyboard.PressAsync("ControlOrMeta+z");
        await CountAsync(page, 2);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("firefox")]
    public async Task Redaction_marks_are_confirmed_and_applied(string browserName)
    {
        await using Session session = await OpenAsync(browserName);
        IPage page = session.Page;

        // Mark every match of a search, from the sidebar's search tab.
        await page.Locator("[data-panel-button=view]").ClickAsync();
        ILocator sidebar = page.Locator("[data-sheet=view] .bs-sidebar");
        await sidebar.WaitForAsync();
        await sidebar.Locator("[data-tab=search]").ClickAsync();
        await SearchAsync(sidebar, "SECRET");
        await sidebar.Locator("[data-search-mark-redaction]").ClickAsync();

        // Mark an area with the Redact tool.
        await page.Locator("[data-panel-button=annotate]").ClickAsync();
        await MarksAsync(page, 1);
        await page.Locator("[data-input=annotation-tool]").SelectOptionAsync("Redact");
        await DragAsync(page, (0.1, 0.08), (0.5, 0.13));
        await MarksAsync(page, 2);
        await page.Locator("[data-input=preview-redactions]").CheckAsync();
        Assert.True(await page.Locator("[data-input=preview-redactions]").IsCheckedAsync());

        // The confirmation: Cancel keeps the marks, Apply removes the content under them and opens the redacted file.
        ILocator confirmation = page.Locator(".bs-viewer .bs-redaction-dialog");
        await page.Locator("[data-action=apply-redactions]").ClickAsync();
        await confirmation.WaitForAsync();
        await confirmation.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await confirmation.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
        await MarksAsync(page, 2);
        await page.Locator("[data-action=apply-redactions]").ClickAsync();
        await confirmation.WaitForAsync();
        await confirmation.GetByRole(AriaRole.Button, new() { Name = "Apply" }).ClickAsync();
        await confirmation.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
        await page.WaitForFunctionAsync("() => document.querySelector('.message')?.textContent.includes('Applied 2 redaction marks')", null, Wait);
        await MarksAsync(page, 0);

        // The redacted text is gone from the file the viewer shows.
        await page.Locator("[data-panel-button=view]").ClickAsync();
        await sidebar.WaitForAsync();
        await sidebar.Locator("[data-tab=search]").ClickAsync();
        await SearchAsync(sidebar, "SECRET");
        await page.WaitForFunctionAsync("() => document.querySelector('[data-sheet=view] .bs-sidebar [role=status]')?.textContent === 'No matches.'", null, Wait);
    }

    /// <summary>Opens the test file in the sample and its Annotate panel.</summary>
    private async Task<Session> OpenAsync(string browserName, [CallerMemberName] string test = "")
    {
        BrowserHost.RequireApp();
        string file = Path.Combine(Path.GetTempPath(), $"broadside-editing-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(file, Sample(), TestContext.Current.CancellationToken);
        IBrowser browser = await host.GetBrowserAsync(browserName);
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
        var session = new Session(context, file, $"{test}-{browserName}");
        try
        {
            IPage page = await context.NewPageAsync();
            session.Page = page;
            await page.GotoAsync(host.AppAddress.ToString());
            await page.WaitForFunctionAsync("() => { const v = document.querySelector('.bs-viewer'); return v && Number(v.dataset.pageCount) > 0; }", null, Wait);
            await page.Locator(".bs-viewer input.bs-file-input").First.SetInputFilesAsync(file);
            await page.WaitForFunctionAsync(
                "() => { const v = document.querySelector('.bs-viewer'); return Number(v?.dataset.pageCount) === 1 && Number(v.dataset.tilesPresented) > 0; }", null, Wait);
            await page.WaitForFunctionAsync("() => document.querySelector(\".bs-viewer section[data-bs-page='0']\")?.style.transform.startsWith('matrix') === true", null, Wait);
            if (await page.Locator("[data-sheet=annotate]").CountAsync() == 0)
            {
                await page.Locator("[data-panel-button=annotate]").ClickAsync();
            }

            await page.Locator("[data-input=annotation-tool]:not([disabled])").WaitForAsync();
            await CountAsync(page, 1); // the signature field's widget
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    /// <summary>Waits until the Annotate panel lists this many annotations on the page.</summary>
    private static async Task CountAsync(IPage page, int count) => await page.WaitForFunctionAsync(
        "n => document.querySelector('[data-sheet=annotate] [data-annotation-count]')?.dataset.annotationCount === String(n)", count, Wait);

    /// <summary>Waits until the Annotate panel shows this many redaction marks.</summary>
    private static async Task MarksAsync(IPage page, int count) => await page.WaitForFunctionAsync(
        "n => document.querySelector('[data-sheet=annotate] [data-redaction-marks]')?.dataset.redactionMarks === String(n)", count, Wait);

    private static async Task SearchAsync(ILocator sidebar, string query)
    {
        ILocator box = sidebar.Locator("[data-search-query]");
        await box.FillAsync(query);
        await box.PressAsync("Enter");
        await sidebar.Locator("[role=status]").WaitForAsync();
    }

    /// <summary>
    /// A point on page 0 as fractions of its width and height (from the top), in the browser's coordinates: a probe placed in the page's
    /// accessibility section, which carries the page's transform from user space (y up) to the viewer.
    /// </summary>
    private static async Task<(float X, float Y)> PointAsync(IPage page, (double X, double Y) at)
    {
        float[] point = await page.EvaluateAsync<float[]>(
            """
            ([x, y]) => {
              const s = document.querySelector(".bs-viewer section[data-bs-page='0']");
              const d = document.createElement('div');
              d.style.cssText = `position:absolute;left:${x}px;top:${y}px;width:0;height:0`;
              s.appendChild(d);
              const r = d.getBoundingClientRect();
              d.remove();
              return [r.left, r.top];
            }
            """,
            new[] { at.X * PageWidth, (1 - at.Y) * PageHeight });
        return (point[0], point[1]);
    }

    private static async Task ClickAsync(IPage page, (double X, double Y) at)
    {
        (float x, float y) = await PointAsync(page, at);
        await page.Mouse.ClickAsync(x, y);
    }

    private static async Task DragAsync(IPage page, (double X, double Y) from, (double X, double Y) to)
    {
        (float x0, float y0) = await PointAsync(page, from);
        (float x1, float y1) = await PointAsync(page, to);
        await page.Mouse.MoveAsync(x0, y0);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((x0 + x1) / 2, y1, new MouseMoveOptions { Steps = 6 });
        await page.Mouse.MoveAsync(x1, y1, new MouseMoveOptions { Steps = 6 });
        await page.Mouse.UpAsync();
    }

    /// <summary>One US Letter page: a public line, a secret line, and an unsigned signature field.</summary>
    private static byte[] Sample()
    {
        using PdfDocument document = PdfDocument.Create();
        PdfPage page = document.Pages[0];
        using (PdfCanvas canvas = page.CreateCanvas())
        {
            foreach ((double y, string text) in new[] { (700.0, "Public line of the agreement"), (650.0, "SECRET account 1234") })
            {
                canvas.BeginText();
                canvas.SetFont(document.GetStandard14Font(Standard14Font.Helvetica), 14);
                canvas.MoveText(72, y);
                canvas.ShowText(text);
                canvas.EndText();
            }
        }

        document.CreateAcroForm().AddSignatureField("Approver", page, FieldArea);
        using var output = new MemoryStream();
        document.Save(output);
        return output.ToArray();
    }

    /// <summary>The browser context and the test file; with BROADSIDE_BROWSER_SCREENSHOTS set, the page's last state is saved there.</summary>
    private sealed class Session(IBrowserContext context, string file, string name) : IAsyncDisposable
    {
        public IPage Page { get; set; } = null!;

        public async ValueTask DisposeAsync()
        {
            if (Page is { IsClosed: false } && Environment.GetEnvironmentVariable("BROADSIDE_BROWSER_SCREENSHOTS") is { Length: > 0 } folder)
            {
                try
                {
                    await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(folder, $"editing-{name}.png") });
                }
                catch (PlaywrightException)
                {
                    // A screenshot is a diagnostic: headless Chromium sometimes cannot capture one.
                }
            }

            await context.DisposeAsync();
            File.Delete(file);
        }
    }
}
