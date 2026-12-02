using System.Globalization;
using System.Text;
using Broadside.Graphics;
using Broadside.Rendering;
using Broadside.Rendering.Tests;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>Comparing two open documents for a compare view (issue #680): page alignment, text and visual changes, overlay.</summary>
public sealed class DocumentComparisonTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ViewerThreading.Background)]
    [InlineData(ViewerThreading.Cooperative)]
    public async Task A_page_the_revision_inserted_pairs_with_nothing_and_the_pages_after_it_still_pair(ViewerThreading threading)
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", threading);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", threading);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token);
        await comparison.Completion.WaitAsync(Token);

        Assert.Equal([new PagePair(0, 0), new PagePair(null, 1), new PagePair(1, 2)], comparison.Pages);
        Assert.True(comparison.IsComplete);
        CompareChange page = Assert.Single(comparison.Changes, change => change.Kind == CompareChangeKind.PageInserted);
        Assert.Equal(1, page.RevisedPage);
        Assert.Null(page.OriginalPage);

        // The inserted page's words are the page change, not a text insertion of their own.
        Assert.DoesNotContain(comparison.Changes, change => change.Kind == CompareChangeKind.Inserted && change.RevisedPage == 1);
        Assert.Equal(0, comparison.GetCounterpart(DocumentSide.Revised, 1));
        Assert.Equal(2, comparison.GetCounterpart(DocumentSide.Original, 1));
        Assert.Equal(1, comparison.GetPairIndex(DocumentSide.Revised, 1));
    }

    [Fact]
    public async Task Text_changes_carry_their_words_and_map_to_quads_on_both_sides()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token);
        await comparison.Completion.WaitAsync(Token);

        CompareChange replaced = Assert.Single(comparison.Changes, change => change.Kind == CompareChangeKind.Replaced);
        Assert.Equal("delivery.", replaced.OldText);
        Assert.Equal("acceptance.", replaced.NewText);
        Assert.Equal(0, replaced.OriginalPage);
        Assert.Equal(0, replaced.RevisedPage);
        Assert.NotNull(replaced.OriginalArea);
        Assert.NotNull(replaced.RevisedArea);
        Assert.InRange(replaced.RevisedArea!.Value.Bottom, 690, 712);

        CompareChange inserted = Assert.Single(comparison.Changes, change => change.Kind == CompareChangeKind.Inserted);
        Assert.Equal("Late payments carry a fee of two percent.", inserted.NewText);
        Assert.Null(inserted.OldText);
        Assert.Equal(0, inserted.OriginalPage); // the page paired with the revision's, for navigation
        Assert.Null(inserted.OriginalArea);

        Span<Quad> quads = stackalloc Quad[16];
        Assert.Equal(1, comparison.GetQuads(DocumentSide.Original, 0, CompareChangeKind.Replaced, quads));
        Assert.Equal(1, comparison.GetQuads(DocumentSide.Revised, 0, CompareChangeKind.Replaced, quads));
        Assert.Equal(0, comparison.GetQuads(DocumentSide.Original, 0, CompareChangeKind.Inserted, quads));
        int lines = comparison.GetQuads(DocumentSide.Revised, 0, CompareChangeKind.Inserted, quads);
        Assert.True(lines >= 1);
        Assert.Equal(lines + 1, comparison.GetQuads(DocumentSide.Revised, 0, quads));

        // The inserted page is highlighted whole; a page with no change has no quads; a short buffer gets the count.
        Assert.Equal(1, comparison.GetQuads(DocumentSide.Revised, 1, CompareChangeKind.PageInserted, quads));
        Assert.Equal(0, comparison.GetQuads(DocumentSide.Original, 1, quads));
        Assert.Equal(lines + 1, comparison.GetQuads(DocumentSide.Revised, 0, []));

        // Page order, top to bottom: the replacement, the inserted paragraph, then the inserted page.
        Assert.Equal(
            [CompareChangeKind.Replaced, CompareChangeKind.Inserted, CompareChangeKind.PageInserted],
            comparison.Changes.Select(change => change.Kind));
        Assert.Equal("Page 1: \"delivery.\" replaced by \"acceptance.\"", comparison.Describe(replaced));
        Assert.Equal("Page 2 inserted", comparison.Describe(comparison.Changes[2]));
    }

    [Fact]
    public async Task Next_and_previous_step_through_the_changes_and_stop_at_the_ends()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token);
        await comparison.Completion.WaitAsync(Token);
        IReadOnlyList<CompareChange> changes = comparison.Changes;

        Assert.Same(changes[0], comparison.Next(null));
        Assert.Same(changes[1], comparison.Next(changes[0]));
        Assert.Null(comparison.Next(changes[^1]));
        Assert.Same(changes[^1], comparison.Previous(null));
        Assert.Same(changes[0], comparison.Previous(changes[1]));
        Assert.Null(comparison.Previous(changes[0]));
    }

    [Fact]
    public async Task Identical_documents_have_no_changes()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, original, cancellationToken: Token);
        await comparison.Completion.WaitAsync(Token);

        Assert.Empty(comparison.Changes);
        Assert.Equal([new PagePair(0, 0), new PagePair(1, 1)], comparison.Pages);
        Assert.Null(comparison.Next(null));
    }

    [Fact]
    public async Task The_visual_comparison_finds_a_moved_image_that_text_comparison_cannot_see()
    {
        await using DocumentSession original = OpenCorpus("compare-old.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-new.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(
            original, revised, new CompareOptions().WithVisualComparison(true, threshold: 0.001), Token);
        await comparison.Completion.WaitAsync(Token);

        CompareChange[] visual = [.. comparison.Changes.Where(change => change.Kind == CompareChangeKind.VisualOnly)];
        Assert.NotEmpty(visual);

        // The image was at x 72 to 172 and moved to 300 to 400, both from y 400 to 500: each area covers one of them.
        Assert.Contains(visual, change => change.RevisedArea is { } a && a.Left < 180 && a.Right > 70 && a.Bottom < 500 && a.Top > 400);
        Assert.Contains(visual, change => change.RevisedArea is { } a && a.Left < 400 && a.Right > 300 && a.Bottom < 500 && a.Top > 400);
        Assert.All(visual, change => Assert.NotNull(change.OriginalArea));
        Span<Quad> quads = stackalloc Quad[16];
        Assert.Equal(visual.Length, comparison.GetQuads(DocumentSide.Revised, 0, CompareChangeKind.VisualOnly, quads));

        // The text changes are still there, and the changed words' areas are not reported again as visual changes.
        Assert.Contains(comparison.Changes, change => change.Kind == CompareChangeKind.Replaced);
        Assert.DoesNotContain(visual, change => change.RevisedArea is { } a && a.Bottom > 690);
    }

    [Fact]
    public async Task A_scanned_page_shows_only_visual_changes()
    {
        // Pages without text: the text comparison finds nothing, the visual one finds the drawn box that moved.
        await using DocumentSession original = DocumentSession.Open(Drawn("0 0 0 rg 100 600 200 100 re f"), Options(ViewerThreading.Background));
        await using DocumentSession revised = DocumentSession.Open(Drawn("0 0 0 rg 300 200 200 100 re f"), Options(ViewerThreading.Background));
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(
            original, revised, new CompareOptions().WithVisualComparison(true), Token);
        await comparison.Completion.WaitAsync(Token);

        Assert.Equal([new PagePair(0, 0)], comparison.Pages);
        Assert.NotEmpty(comparison.Changes);
        Assert.All(comparison.Changes, change => Assert.Equal(CompareChangeKind.VisualOnly, change.Kind));
    }

    [Fact]
    public async Task Ignoring_case_leaves_a_change_of_case_out()
    {
        await using DocumentSession original = DocumentSession.Open(Pages(new[] { "The Quick fox" }), Options(ViewerThreading.Background));
        await using DocumentSession revised = DocumentSession.Open(Pages(new[] { "the quick fox" }), Options(ViewerThreading.Background));
        using (DocumentComparison exact = await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token))
        {
            await exact.Completion.WaitAsync(Token);
            Assert.Single(exact.Changes);
        }

        using DocumentComparison folded = await DocumentComparison.CreateAsync(original, revised, new CompareOptions().WithIgnoreCase(), Token);
        await folded.Completion.WaitAsync(Token);
        Assert.Empty(folded.Changes);
    }

    [Fact]
    public async Task A_canceled_token_stops_the_comparison_before_it_starts()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", ViewerThreading.Background);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DocumentComparison.CreateAsync(original, revised, cancellationToken: canceled.Token));

        // The sessions are released by the stopped comparison: they still open and close normally.
        Assert.False(original.IsClosed);
        await original.DisposeAsync();
        Assert.True(original.IsClosed);
    }

    [Fact]
    public async Task Closing_a_session_cancels_the_comparison_and_disposing_it_does_too()
    {
        DocumentSession original = DocumentSession.Open(Pages([.. Enumerable.Range(0, 40).Select(i => new[] { $"Page {i} words" })]), Options(ViewerThreading.Background));
        await using DocumentSession revised = DocumentSession.Open(Pages([.. Enumerable.Range(0, 40).Select(i => new[] { $"Page {i} other" })]), Options(ViewerThreading.Background));
        DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, new CompareOptions().WithVisualComparison(true), Token);
        Task closing = original.DisposeAsync().AsTask();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => comparison.Completion.WaitAsync(Token));
        await closing.WaitAsync(Token);
        Assert.False(comparison.IsComplete);
        comparison.Dispose();

        await using DocumentSession again = DocumentSession.Open(Pages(new[] { "One" }), Options(ViewerThreading.Background));
        using DocumentComparison stopped = await DocumentComparison.CreateAsync(again, revised, new CompareOptions().WithVisualComparison(true), Token);
        stopped.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped.Completion.WaitAsync(Token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token));
    }

    [Fact]
    public async Task A_page_that_cannot_be_read_is_listed_with_its_diagnostics_and_the_comparison_goes_on()
    {
        // Strict mode: the second page's content uses a font its resources do not have, which a strict read stops at.
        ViewerOptions strict = new ViewerOptions()
            .WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UseStrict())
            .WithThreading(ViewerThreading.Background);
        byte[] bytes = Pages(new[] { "First page" }, new[] { "Second page" });
        byte[] broken = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(bytes).Replace("BT /F1 12 Tf 14 TL 72 700 Td (Second", "BT /F9 12 Tf 14 TL 72 700 Td (Second", StringComparison.Ordinal));
        await using DocumentSession original = DocumentSession.Open(bytes, strict);
        await using DocumentSession revised = DocumentSession.Open(broken, strict);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token);
        await comparison.Completion.WaitAsync(Token);

        Assert.True(comparison.IsComplete);
        CompareChange failed = Assert.Single(comparison.Changes, change => change.Kind == CompareChangeKind.Failed && change.RevisedPage == 1);
        Assert.NotEmpty(failed.Diagnostics);
        Assert.Equal("Could not compare page 2", comparison.Describe(failed));
    }

    [Fact]
    public void Pages_align_by_their_words_and_long_documents_pair_by_index()
    {
        int[] a = [1, 2, 3], b = [4, 5, 6], c = [7, 8, 9], d = [10, 11, 12];

        // One page inserted between two that stay.
        Assert.Equal([new PagePair(0, 0), new PagePair(null, 1), new PagePair(1, 2)], DocumentComparison.Align([a, c], [a, b, c]));

        // One page deleted at the start.
        Assert.Equal([new PagePair(0, null), new PagePair(1, 0), new PagePair(2, 1)], DocumentComparison.Align([d, a, b], [a, b]));

        // A rewritten page still pairs with the one in its place rather than standing alone twice.
        Assert.Equal([new PagePair(0, 0), new PagePair(1, 1), new PagePair(2, 2), new PagePair(null, 3)], DocumentComparison.Align([a, b, c], [a, d, c, b]));

        // Pages without words pair with each other; a page that could not be read pairs with none by its words.
        Assert.True(DocumentComparison.Similar([], []));
        Assert.False(DocumentComparison.Similar(null, []));
        Assert.True(DocumentComparison.Similar([1, 2, 3, 4], [1, 2, 3, 5]));
        Assert.False(DocumentComparison.Similar([1, 2, 3, 4], [1, 5, 6, 7]));
    }

    [Fact]
    public void Compose_tints_the_original_red_and_the_revision_cyan_and_multiplies_them()
    {
        using var original = new Bitmap(4, 1);
        using var revised = new Bitmap(4, 1);
        using var result = new Bitmap(4, 1);

        // Pixels: ink on both, ink on the original only, ink on the revision only, paper on both (premultiplied BGRA, opaque).
        uint[] old = [0xFF000000, 0xFF000000, 0xFFFFFFFF, 0xFFFFFFFF];
        uint[] @new = [0xFF000000, 0xFFFFFFFF, 0xFF000000, 0xFFFFFFFF];
        Fill(original, old);
        Fill(revised, @new);

        CompareOverlay.Compose(original, revised, result, 1);
        Assert.Equal([0xFF000000u, 0xFFFF0000u, 0xFF00FFFFu, 0xFFFFFFFFu], Read(result));

        // At opacity 0 only the original shows: its ink red, the rest white.
        CompareOverlay.Compose(original, revised, result, 0);
        Assert.Equal([0xFFFF0000u, 0xFFFF0000u, 0xFFFFFFFFu, 0xFFFFFFFFu], Read(result));

        // A transparent pixel is read over white.
        Fill(original, [0x00000000, 0x00000000, 0x00000000, 0x00000000]);
        CompareOverlay.Compose(original, original, result, 1);
        Assert.Equal([0xFFFFFFFFu, 0xFFFFFFFFu, 0xFFFFFFFFu, 0xFFFFFFFFu], Read(result));

        using var small = new Bitmap(2, 1);
        Assert.Throws<ArgumentException>(() => CompareOverlay.Compose(original, small, result, 1));
    }

    [Fact]
    public async Task The_overlay_of_a_page_pair_matches_its_reviewed_snapshot()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, new CompareOptions().WithTextComparison(false), Token);
        var overlay = new CompareOverlay(comparison) { Opacity = 1 };
        using var surface = new HeadlessSurface();

        // The top of the first page pair at 72 DPI: the shared words dark, "delivery." red, "acceptance." and the new paragraph cyan.
        Tile page = await original.GetPageTileAsync(0, 1, cancellationToken: Token);
        var top = new Tile(0, 1, new PixelRectangle(page.Region.X + 60, page.Region.Y + 80, 300, 60));
        await overlay.RenderTileAsync(0, top, surface, Token);
        PresentedTile presented = Assert.Single(surface.Tiles);
        Assert.Equal(top, presented.Tile);
        using MemoryStream png = PngSnapshots.Encode(presented.Pixels);
        await Verify(png, "png");
    }

    [Fact]
    public async Task The_overlay_draws_an_inserted_page_alone_and_moves_the_revision_by_the_anchor()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, new CompareOptions().WithTextComparison(false), Token);
        var overlay = new CompareOverlay(comparison);
        using var surface = new HeadlessSurface();

        // The inserted page has no original: its ink is cyan, nothing is red.
        Tile inserted = await overlay.RenderPageAsync(1, 0.5, surface, Token);
        Assert.Equal(1, inserted.PageIndex);
        uint[] pixels = Read(surface.Tiles[0].Pixels);
        Assert.Contains(pixels, p => p == 0xFF00FFFFu || ((p >> 16) & 0xFF) < 0x80 && (p & 0xFF) > 0xF0);
        Assert.DoesNotContain(pixels, p => ((p >> 16) & 0xFF) > 0xF0 && (p & 0xFF) < 0x80);

        // Moving the revision by a whole page leaves the original alone on the tile: red ink, no cyan.
        overlay.OffsetX = 1000;
        using var moved = new HeadlessSurface();
        await overlay.RenderPageAsync(0, 0.5, moved, Token);
        uint[] alone = Read(moved.Tiles[0].Pixels);
        Assert.Contains(alone, p => ((p >> 16) & 0xFF) > 0xF0 && (p & 0xFF) < 0x80);
        Assert.DoesNotContain(alone, p => ((p >> 16) & 0xFF) < 0x80 && (p & 0xFF) > 0xF0);
        Assert.Throws<ArgumentOutOfRangeException>(() => overlay.Opacity = 2);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => overlay.RenderPageAsync(3, 1, moved, Token));
    }

    [Fact]
    public async Task The_view_sync_brings_the_other_view_to_the_paired_page_and_zoom_without_chasing()
    {
        await using DocumentSession original = OpenCorpus("compare-original.pdf", ViewerThreading.Background);
        await using DocumentSession revised = OpenCorpus("compare-revised.pdf", ViewerThreading.Background);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, cancellationToken: Token);
        await comparison.Completion.WaitAsync(Token);
        var left = new FakeViewer(original);
        var right = new FakeViewer(revised);
        using var sync = new CompareViewSync(comparison, left, right);

        left.Move(1, 1.5);
        Assert.Equal(2, right.PageIndex);
        Assert.Equal(1.5, right.Zoom, 6);

        // The revision's inserted page: the original stays on the page before it.
        left.Move(0, 1.5);
        right.Move(1, 1.5);
        Assert.Equal(0, left.PageIndex);

        // Revealing a change shows its area on both sides.
        CompareChange replaced = comparison.Changes.First(change => change.Kind == CompareChangeKind.Replaced);
        sync.Reveal(replaced);
        Assert.Equal((0, replaced.OriginalArea), left.Revealed);
        Assert.Equal((0, replaced.RevisedArea), right.Revealed);

        sync.Dispose();
        left.Move(1, 2);
        Assert.Equal(0, right.PageIndex);
    }

    private static DocumentSession OpenCorpus(string name, ViewerThreading threading) =>
        DocumentSession.Open(Corpus.Path(name), ViewerTestSupport.OptionsFor(name, threading));

    private static ViewerOptions Options(ViewerThreading threading) =>
        new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts()).WithThreading(threading);

    private static void Fill(Bitmap bitmap, uint[] argb)
    {
        Span<byte> row = bitmap.GetRow(0);
        for (int i = 0; i < argb.Length; i++)
        {
            row[i * 4] = (byte)argb[i];
            row[(i * 4) + 1] = (byte)(argb[i] >> 8);
            row[(i * 4) + 2] = (byte)(argb[i] >> 16);
            row[(i * 4) + 3] = (byte)(argb[i] >> 24);
        }
    }

    private static uint[] Read(Bitmap bitmap)
    {
        var argb = new uint[bitmap.Width * bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
        {
            ReadOnlySpan<byte> row = bitmap.GetRow(y);
            for (int x = 0; x < bitmap.Width; x++)
            {
                int i = x * 4;
                argb[(y * bitmap.Width) + x] = (uint)(row[i] | (row[i + 1] << 8) | (row[i + 2] << 16) | (row[i + 3] << 24));
            }
        }

        return argb;
    }

    /// <summary>A Letter page that draws the given content and has no text.</summary>
    private static byte[] Drawn(string content) => Build(1, _ => content);

    /// <summary>Letter pages, each showing its lines in Helvetica 12 from (72, 700) down 14 points a line.</summary>
    private static byte[] Pages(params string[][] pages) =>
        Build(pages.Length, i => "BT /F1 12 Tf 14 TL 72 700 Td " + string.Join(" T* ", pages[i].Select(line => $"({line}) Tj")) + " ET");

    private static byte[] Build(int count, Func<int, string> content)
    {
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        void Add(string body)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        Add("<< /Type /Catalog /Pages 2 0 R >>");
        Add($"<< /Type /Pages /Count {count} /Kids [{string.Join(' ', Enumerable.Range(0, count).Select(i => $"{4 + (2 * i)} 0 R"))}] >>");
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        for (int i = 0; i < count; i++)
        {
            string stream = content(i);
            Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + (2 * i)} 0 R >>");
            Add($"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream");
        }

        int xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    /// <summary>A view that moves where it is told and raises <see cref="ViewChanged"/> as a shell's view does.</summary>
    private sealed class FakeViewer(DocumentSession session) : IDocumentViewer
    {
        public event EventHandler? ViewChanged;

        public event EventHandler? ViewportChanged { add { } remove { } }

        public bool TryGetPagePoint(double x, double y, out PagePoint point)
        {
            point = default;
            return false;
        }

        public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
        {
            transform = Broadside.Graphics.Matrix.Identity;
            return false;
        }

        public DocumentSession? Session => session;

        public int PageIndex { get; private set; }

        public int PageCount => session.PageCount;

        public double Zoom { get; private set; } = 1;

        public (int Page, PdfRectangle? Area) Revealed { get; private set; }

        public TextSelection? Selection => null;

        public DocumentSearch? Search => null;

        public AnnotationLayer? Annotations => null;

        public PageLabelTable? PageLabels => null;

        public PageLayoutOptions? LayoutOptions => null;

        public ColorFilter? ColorFilter { get; set; }

        public void Move(int page, double zoom)
        {
            PageIndex = page;
            Zoom = zoom;
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }

        public void GoToPage(int pageIndex) => Move(pageIndex, Zoom);

        public void NextPage() => GoToPage(PageIndex + 1);

        public void PreviousPage() => GoToPage(PageIndex - 1);

        public void GoTo(ViewTarget target) => GoToPage(target.PageIndex);

        public void ZoomTo(ZoomMode mode)
        {
        }

        public void ZoomBy(double factor) => Move(PageIndex, Zoom * factor);

        public void SetLayout(PageLayoutOptions options)
        {
        }

        public void Reveal(int pageIndex, PdfRectangle area)
        {
            Revealed = (pageIndex, area);
            Move(pageIndex, Zoom);
        }
    }
}
