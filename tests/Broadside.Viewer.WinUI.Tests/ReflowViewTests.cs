using Broadside.TestSupport;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>
/// The WinUI shell's reading mode (issue #693) apart from its framework: <c>ReflowFlow</c> over the controller's session reads the page
/// in view, finds the block at the top of the view, and lays the document out as list rows (a placeholder per page until it is read,
/// then its heading row and blocks) that the view's virtualized list shows; the place maps back for the switch to the pages. The
/// list itself runs in the platform UI tests.
/// </summary>
public sealed class ReflowViewTests
{
    [Fact]
    public void Entering_the_reading_mode_reads_the_page_in_view_into_rows_and_finds_the_block_there() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Corpus.Bytes("layout-headings-lists.pdf"));
        DocumentSession session = shell.Controller.Session!;
        var read = new List<int>();
        using var flow = new ReflowFlow(read.Add);

        (int page, PdfRectangle? area) = ReflowFlow.VisibleArea(shell.Controller.Zoom!.Layout, shell.Controller.Zoom.Viewport);
        Assert.Equal(0, page);
        Assert.NotNull(area);
        int block = await flow.EnterAsync(session, page, area);

        Assert.Equal(0, block); // the top of page 1: its title
        int row = flow.IndexOf(page, block);
        ReflowItem title = flow.Items[row];
        Assert.Equal(("Headings and Lists", ReflowBlockKind.Heading, 1), (title.Block!.Text, title.Block.Kind, title.Block.Level));
        Assert.Equal(new ReflowItem(0, null, true), flow.Items[row - 1]); // the page's heading row
        Assert.Equal(0, flow.PageOf(row));
        Assert.Equal(1.75, ReflowFlow.SizeFactor(title.Block));

        ReflowItem nested = flow.Items.First(item => item.Block is { Kind: ReflowBlockKind.ListItem, Level: 3 });
        Assert.Equal("i. a roman item at the third level", nested.Block!.Text);
        Assert.Equal(row - 1 + 1 + nested.Block.Index, flow.IndexOf(0, nested.Block.Index));
        Assert.Equal(2, ReflowFlow.ClampScale(2));
        Assert.Equal(ReflowFlow.MaxScale, ReflowFlow.ClampScale(40));
    });

    [Fact]
    public void Pages_are_placeholders_until_the_list_reaches_them_and_a_scan_page_says_it_has_no_text() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Corpus.Bytes("layout-tables.pdf"));
        var read = new List<int>();
        using var flow = new ReflowFlow(read.Add);
        flow.Attach(shell.Controller.Session!);

        Assert.Equal([new ReflowItem(0, null, false), new ReflowItem(1, null, false), new ReflowItem(2, null, false)], flow.Items);
        Assert.Null(flow.Blocks(2)); // starts reading it
        for (int i = 0; i < 3000 && !read.Contains(2); i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Contains(2, read);
        Assert.Equal([0, 1], flow.Items.Where(item => !item.IsRead).Select(item => item.PageIndex));
        Assert.Equal(ReflowBlockKind.Table, flow.Items[flow.IndexOf(2, 0)].Block!.Kind);
        Assert.Equal("https://example.com/", ReflowFlow.SafeLink(new Uri("https://example.com/")));
        Assert.Null(ReflowFlow.SafeLink(new Uri("javascript:alert(1)")));

        var scan = new ReflowBlock(0, ReflowBlockKind.PageImage, 0, string.Empty, [], null, null, null, null);
        Assert.Equal("This page has no text to reflow, so it is shown as an image.", ReflowFlow.Notice(scan, null, null));
        Assert.Equal("This page could not be reflowed, so it is shown as an image: bad", ReflowFlow.Notice(scan with { Diagnostic = "bad" }, null, null));
    });

    [Fact]
    public void A_reading_mode_link_to_an_address_becomes_the_ActionRequested_event_the_view_raises() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Corpus.Bytes("layout-tagged.pdf"));
        using var flow = new ReflowFlow(_ => { });
        await flow.EnterAsync(shell.Controller.Session!, 0, null);

        ReflowSpan link = flow.Items.Select(item => item.Block).OfType<ReflowBlock>().SelectMany(block => block.Spans).Single(span => span.Link is not null);
        ViewerActionEventArgs action = ReflowFlow.LinkAction(link)!;
        Assert.Equal(new Uri("https://example.com/report"), action.Uri);
        Assert.Equal(PdfActionKind.Uri, action.Kind);
        Assert.Same(link.Annotation, action.Annotation);
        Assert.Equal("Open https://example.com/report", ReflowFlow.LinkTip(link, null, null));
        Assert.Null(ReflowFlow.LinkAction(new ReflowSpan(0, 1, false, false, null, null)));
    });
}
