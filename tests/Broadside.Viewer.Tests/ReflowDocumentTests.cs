using Broadside.Annotations;
using Broadside.Content;
using Broadside.Layout;
using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>
/// The reading mode's block model (issue #693): each page's layout tree as headings, paragraphs, list items, tables, figures, captions
/// and notes in reading order (ISO 32000-2 §14.8.1, §14.8.2.5), on the tagged and untagged layout corpus files, a scan, and the
/// mapping between a page position and a block that keeps the reader's place across a mode switch.
/// </summary>
public sealed class ReflowDocumentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(DocumentSession Session, ReflowDocument Reflow)> OpenAsync(
        string file, ReflowOptions? options = null, ViewerThreading threading = ViewerThreading.Background)
    {
        DocumentSession session = DocumentSession.Open(Corpus.Bytes(file), new ViewerOptions().WithThreading(threading));
        return (session, await ReflowDocument.CreateAsync(session, options, Token));
    }

    [Theory]
    [InlineData(ViewerThreading.Background)]
    [InlineData(ViewerThreading.Cooperative)]
    public async Task A_tagged_page_reads_as_its_heading_paragraph_link_note_figures_and_table_in_structure_order(ViewerThreading threading)
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tagged.pdf", threading: threading);
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);

        Assert.Equal(
            [ReflowBlockKind.Heading, ReflowBlockKind.Paragraph, ReflowBlockKind.Note, ReflowBlockKind.Figure, ReflowBlockKind.Caption,
                ReflowBlockKind.Figure, ReflowBlockKind.Table, ReflowBlockKind.Paragraph],
            blocks.Select(b => b.Kind));
        Assert.Equal(Enumerable.Range(0, blocks.Count), blocks.Select(b => b.Index));
        Assert.All(blocks, b => Assert.Equal(0, b.PageIndex));
        Assert.All(blocks, b => Assert.Equal("en-US", b.Language)); // the catalog's Lang (§14.9.2)

        // H nested in one Sect: level 1 (Table 366).
        Assert.Equal(("Results", 1), (blocks[0].Text, blocks[0].Level));

        // The Link element's URI action, on exactly its word.
        ReflowBlock paragraph = blocks[1];
        Assert.Equal("See the report.", paragraph.Text);
        Assert.Equal(paragraph.Text.Length, paragraph.Spans.Sum(s => s.Length)); // the spans cover the text
        ReflowSpan link = Assert.Single(paragraph.Spans, s => s.Link is not null);
        Assert.Equal("report", paragraph.Text.Substring(link.Start, link.Length));
        Assert.Equal(new Uri("https://example.com/report"), link.Link);

        Assert.Equal("1 Fetched in 2026.", blocks[2].Text);

        // The Figure's Alt (§14.9.3), its graphic without the caption below it, then the caption; the Formula's Alt and BBox.
        Assert.Equal("A grey square", blocks[3].AlternateText);
        Assert.Equal(string.Empty, blocks[3].Text);
        Assert.True(blocks[3].Bounds!.Value.Bottom > blocks[4].Bounds!.Value.Bottom);
        Assert.Equal("Figure 1. A grey square", blocks[4].Text);
        Assert.Equal("E = mc2", blocks[5].AlternateText);
        Assert.Equal(new PdfRectangle(200, 580, 300, 620), blocks[5].Bounds);

        // The table's grid: Name spans two rows, First half two columns.
        Assert.Equal(
            [["Name", "First half", ""], ["", "Q1", "Q2"], ["Alpha", "1", "2"], ["Beta", "", "4"]],
            blocks[6].TableCells!.Select(row => row.ToArray()));
        Assert.Equal("Grouped without structure.", blocks[7].Text);
    }

    [Fact]
    public async Task A_tagged_link_carries_its_annotation_and_URI_action_for_the_shells_to_raise()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tagged.pdf");
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);

        ReflowSpan link = Assert.Single(blocks[1].Spans, s => s.Link is not null);
        Assert.NotNull(link.Annotation);
        PdfUriAction action = Assert.IsType<PdfUriAction>(link.Action);
        Assert.Equal("https://example.com/report", action.Uri);
        Assert.All(blocks[1].Spans.Where(s => s.Link is null), s => Assert.Null(s.Annotation));

        // The event a native shell raises for it (issue #808), as the annotation layer raises it for the same link.
        var args = new ViewerActionEventArgs(link.Annotation, link.Action, null);
        Assert.Same(link.Annotation, args.Annotation);
        Assert.Equal(PdfActionKind.Uri, args.Kind);
        Assert.Equal(new Uri("https://example.com/report"), args.Uri);
        Assert.Null(args.PageIndex);
        Assert.False(args.IsScript);
    }

    [Theory]
    [InlineData(ViewerThreading.Background)]
    [InlineData(ViewerThreading.Cooperative)]
    public async Task A_page_read_from_its_geometry_takes_its_links_from_the_link_annotations_under_its_words(ViewerThreading threading)
    {
        // Detecting every page ignores the Link element: the word "report" lies under the link annotation's Rect [116 692 148 708].
        ReflowOptions options = new ReflowOptions().WithLayoutOptions(new LayoutOptions().WithDetection(LayoutDetection.AllPages));
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tagged.pdf", options, threading);
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);

        ReflowBlock paragraph = Assert.Single(blocks, b => b.Spans.Any(s => s.Link is not null));
        ReflowSpan link = Assert.Single(paragraph.Spans, s => s.Link is not null);
        Assert.Equal("report", paragraph.Text.Substring(link.Start, link.Length));
        Assert.Equal(new Uri("https://example.com/report"), link.Link);
        Assert.Null(link.Target);
        Assert.NotNull(link.Annotation);
        Assert.IsType<PdfUriAction>(link.Action);
        Assert.Equal(paragraph.Text.Length, paragraph.Spans.Sum(s => s.Length));
    }

    [Fact]
    public async Task Detected_headings_keep_their_levels_and_list_items_their_depth_and_labels()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-headings-lists.pdf");
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);

        Assert.Equal(
            [("Headings and Lists", 1), ("1 Bulleted items", 2), ("1.1 Three levels", 3), ("2 Numbered items", 2), ("2.1 Closing", 3)],
            blocks.Where(b => b.Kind == ReflowBlockKind.Heading).Select(b => (b.Text, b.Level)));
        ReflowSpan heading = Assert.Single(blocks[0].Spans);
        Assert.True(heading.IsBold); // Helvetica-Bold

        ReflowBlock[] items = [.. blocks.Where(b => b.Kind == ReflowBlockKind.ListItem).Take(8)];
        Assert.Equal(
            [
                ("• The first item has a body long enough to wrap onto a second line under its own text.", 1),
                ("• The second item holds a nested list:", 1),
                ("a) a lettered item at the second level", 2),
                ("b) another lettered item, which nests deeper:", 2),
                ("i. a roman item at the third level", 3),
                ("ii. and a second roman item", 3),
                ("c) a third lettered item", 2),
                ("• The third item closes the list.", 1),
            ],
            items.Select(b => (b.Text, b.Level)));
    }

    [Fact]
    public async Task A_detected_table_becomes_rows_of_cells_and_a_table_continued_on_the_next_page_stays_in_order()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tables.pdf");
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> first = await reflow.ReadPageAsync(0, Token);
        ReflowBlock ruled = first.First(b => b.Kind == ReflowBlockKind.Table);
        Assert.Equal(
            [["Region", "Product", "Sales", ""], ["", "", "Q1", "Q2"], ["North", "Apples", "120", "135"], ["", "Pears", "80", "95"],
                ["South", "Apples", "150", "160"], ["Total", "", "350", "390"]],
            ruled.TableCells!.Select(row => row.ToArray()));
        Assert.StartsWith("Region\tProduct\tSales\t\n", ruled.Text, StringComparison.Ordinal);
        Assert.Equal(2, first.Count(b => b.Kind == ReflowBlockKind.Table));

        IReadOnlyList<ReflowBlock> third = await reflow.ReadPageAsync(2, Token);
        Assert.Equal([ReflowBlockKind.Table, ReflowBlockKind.Paragraph], third.Select(b => b.Kind));
        Assert.Equal(["Part 12", "36", "15.00"], third[0].TableCells![0]);
    }

    [Fact]
    public async Task Detected_figures_are_shown_at_the_requested_width_with_their_captions_after_them()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-figures.pdf");
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);
        ReflowBlock chart = blocks.First(b => b.Kind == ReflowBlockKind.Figure);
        Assert.Equal(ReflowBlockKind.Caption, blocks[chart.Index + 1].Kind);
        Assert.Equal("Figure 1: Quarterly sales drawn as a bar chart.", blocks[chart.Index + 1].Text);
        Assert.Equal(ReflowBlockKind.Caption, blocks[blocks.First(b => b.Text.StartsWith("Table 1", StringComparison.Ordinal)).Index].Kind);
        Assert.Equal(ReflowBlockKind.Table, blocks[blocks.First(b => b.Text.StartsWith("Table 1", StringComparison.Ordinal)).Index + 1].Kind);

        Tile tile = await reflow.GetFigureTileAsync(chart, 560, Token);
        Assert.Equal(0, tile.PageIndex);
        Assert.Equal(2, tile.Scale, 3); // 560 pixels over the chart's 280 points
        Assert.InRange(tile.Region.Width, 559, 562);

        using Bitmap pixels = await reflow.RenderFigureAsync(chart, 560, Token);
        Assert.Equal(tile.Region.Width, pixels.Width);
        Assert.Equal(tile.Region.Height, pixels.Height);
        Assert.True(HasInk(pixels)); // the bars are drawn
    }

    [Fact]
    public async Task Without_figures_a_figure_with_alternate_text_is_a_paragraph_of_it()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tagged.pdf", new ReflowOptions().WithFigures(false));
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);

        Assert.DoesNotContain(blocks, b => b.Kind == ReflowBlockKind.Figure);
        Assert.Contains(blocks, b => b is { Kind: ReflowBlockKind.Paragraph, Text: "A grey square" });
        Assert.Contains(blocks, b => b is { Kind: ReflowBlockKind.Paragraph, Text: "E = mc2" });
    }

    [Fact]
    public async Task An_untagged_two_column_page_reads_down_each_column_as_its_tagged_twin_does()
    {
        (DocumentSession untaggedSession, ReflowDocument untagged) = await OpenAsync("layout-two-column-untagged.pdf");
        (DocumentSession taggedSession, ReflowDocument tagged) = await OpenAsync("layout-two-column-tagged.pdf");
        await using DocumentSession owned1 = untaggedSession;
        await using DocumentSession owned2 = taggedSession;
        using ReflowDocument document1 = untagged;
        using ReflowDocument document2 = tagged;

        IReadOnlyList<ReflowBlock> inferred = await untagged.ReadPageAsync(0, Token);
        IReadOnlyList<ReflowBlock> structured = await tagged.ReadPageAsync(0, Token);

        Assert.Equal(4, inferred.Count);
        Assert.All(inferred, b => Assert.Equal(ReflowBlockKind.Paragraph, b.Kind));
        Assert.StartsWith("Columns are found", inferred[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("A paragraph starts", inferred[1].Text, StringComparison.Ordinal);
        Assert.StartsWith("The second column", inferred[2].Text, StringComparison.Ordinal);
        Assert.StartsWith("Extra space", inferred[3].Text, StringComparison.Ordinal);
        Assert.True(inferred[1].Bounds!.Value.Right < inferred[2].Bounds!.Value.Left); // left column, then right
        Assert.Equal(structured.Select(b => b.Text), inferred.Select(b => b.Text));
    }

    [Fact]
    public async Task Reading_tags_only_leaves_an_untagged_page_as_its_image()
    {
        ReflowOptions options = new ReflowOptions().WithLayoutOptions(new LayoutOptions().WithDetection(LayoutDetection.None));
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-two-column-untagged.pdf", options);
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        ReflowBlock page = Assert.Single(await reflow.ReadPageAsync(0, Token));

        Assert.Equal(ReflowBlockKind.PageImage, page.Kind);
    }

    [Fact]
    public async Task A_page_of_images_only_is_one_page_image_block_rendered_whole()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("dct-baseline.pdf");
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        ReflowBlock page = Assert.Single(await reflow.ReadPageAsync(0, Token));

        Assert.Equal(ReflowBlockKind.PageImage, page.Kind);
        Assert.Null(page.Diagnostic); // no text, not a failure
        Assert.Equal(session.Document.Pages[0].CropBox, page.Bounds);
        using Bitmap pixels = await reflow.RenderFigureAsync(page, 306, Token);
        Assert.InRange(pixels.Width, 305, 307); // half of the 612-point page
        Assert.True(HasInk(pixels));
    }

    [Fact]
    public async Task A_page_whose_layout_fails_is_its_image_with_the_reason_and_the_next_page_still_reads()
    {
        var options = new ReflowOptions().WithLayoutOptions(
            new LayoutOptions().WithContentOptions(new ContentOptions { Progress = new ThrowingProgress() }));
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tables.pdf", options);
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        ReflowBlock failed = Assert.Single(await reflow.ReadPageAsync(0, Token));
        Assert.Equal(ReflowBlockKind.PageImage, failed.Kind);
        Assert.Equal(ThrowingProgress.Message, failed.Diagnostic);
        Assert.Equal(ReflowBlockKind.PageImage, Assert.Single(await reflow.ReadPageAsync(1, Token)).Kind);
    }

    [Fact]
    public async Task A_page_position_maps_to_the_block_there_and_back_for_a_mode_switch()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-headings-lists.pdf");
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;
        var top = new PdfRectangle(0, 400, 612, 792);

        Assert.Equal(-1, reflow.FindBlock(0, top)); // not read yet
        IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0, Token);

        Assert.Equal(0, reflow.FindBlock(0, top)); // the top of the page: the first block
        int numbered = reflow.FindBlock(0, new PdfRectangle(0, 300, 612, 470)); // scrolled to "2 Numbered items"
        Assert.Equal("2 Numbered items", blocks[numbered].Text);

        // Between blocks: the next one down.
        int below = reflow.FindBlock(0, new PdfRectangle(0, 410, 612, 420));
        Assert.Equal("1. Decimal numbers with a full stop", blocks[below].Text);

        // Back to the pages: the block's bounds are where it lies, so the same area finds it again.
        Assert.Equal(numbered, reflow.FindBlock(0, blocks[numbered].Bounds!.Value));
    }

    [Fact]
    public async Task Pages_are_read_once_and_kept_up_to_the_cache_size_and_dropped_when_the_pages_change()
    {
        (DocumentSession session, ReflowDocument reflow) = await OpenAsync("layout-tables.pdf", new ReflowOptions().WithCachedPages(2));
        await using DocumentSession owned = session;
        using ReflowDocument document = reflow;

        IReadOnlyList<ReflowBlock> first = await reflow.ReadPageAsync(0, Token);
        Assert.Same(first, await reflow.ReadPageAsync(0, Token));
        await reflow.ReadPageAsync(1, Token);
        await reflow.ReadPageAsync(2, Token);
        Assert.False(reflow.TryGetPage(0, out _)); // the least recently read page went
        Assert.True(reflow.TryGetPage(2, out _));

        int changed = 0;
        reflow.Changed += (_, _) => changed++;
        var organizer = new PageOrganizer(session);
        Assert.True(organizer.Rotate([2], 1));
        Assert.Equal(1, changed);
        Assert.False(reflow.TryGetPage(2, out _));
    }

    [Fact]
    public void Options_chain_and_reject_an_empty_cache()
    {
        var options = new ReflowOptions();
        Assert.Same(options, options.WithFigures(false).WithHyphenJoining(false).WithCachedPages(4).WithLayoutOptions(null));
        Assert.False(options.IncludeFigures);
        Assert.False(options.JoinHyphens);
        Assert.Equal(4, options.CachedPages);
        Assert.Throws<ArgumentOutOfRangeException>(() => options.WithCachedPages(0));
    }

    private static bool HasInk(Bitmap pixels)
    {
        for (int y = 0; y < pixels.Height; y++)
        {
            Span<byte> row = pixels.GetRow(y);
            for (int x = 0; x < pixels.Width * 4; x += 4)
            {
                if (row[x] < 200 || row[x + 1] < 200 || row[x + 2] < 200)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private sealed class ThrowingProgress : IProgress<double>
    {
        public const string Message = "The content could not be read.";

        public void Report(double value) => throw new InvalidOperationException(Message);
    }
}
