// CA1849: the tests open and save small in-memory files synchronously, as the organizer's callers do on the UI thread.
// CA5394: a seeded Random drives the move sequences, so a failure repeats.
#pragma warning disable CA1849, CA5394
using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>The page organizer (#654): move, rotate, delete, insert and extract, each undone and redone through the edit history.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class PageOrganizerTests
{
    private static readonly CosName Rotate = new("Rotate");
    private static readonly CosName Parent = new("Parent");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Moving_pages_puts_them_together_at_the_drop_point_and_undo_and_redo_restore_each_order()
    {
        await using DocumentSession session = Open(Numbered(5));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        var changes = new List<PagesChangedEventArgs>();
        organizer.PagesChanged += (_, e) => changes.Add(e);
        await LoadMetricsAsync(session);

        Assert.True(organizer.Move([0, 1], 4));

        Assert.Equal([3, 4, 1, 2, 5], Widths(session));
        PagesChangedEventArgs change = Assert.Single(changes);
        Assert.Equal([2, 3, 0, 1, 4], change.OldToNew);
        Assert.Equal(5, change.PageCount);
        AssertMetrics(session); // remapped, not read again
        Assert.Equal("Move pages", history.UndoName);

        Assert.True(history.Undo());
        Assert.Equal([1, 2, 3, 4, 5], Widths(session));
        Assert.Equal([2, 3, 0, 1, 4], changes[^1].OldToNew); // the inverse move (this one is its own inverse)
        AssertMetrics(session);
        Assert.True(history.Redo());
        Assert.Equal([3, 4, 1, 2, 5], Widths(session));

        Assert.False(organizer.Move([2, 3], 2)); // already there
        Assert.True(organizer.Move([4], 0));
        Assert.Equal([5, 3, 4, 1, 2], Widths(session));
        AssertSavedPages(session, [5, 3, 4, 1, 2]);
    }

    [Fact]
    public async Task Any_sequence_of_moves_matches_a_list_model_and_undoes_back_to_the_start()
    {
        await using DocumentSession session = Open(Numbered(12));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        var random = new Random(654);
        List<int> model = [.. Enumerable.Range(1, 12)];
        int moves = 0;
        for (int round = 0; round < 25; round++)
        {
            int[] pages = [.. Enumerable.Range(0, 12).Where(_ => random.Next(4) == 0)];
            if (pages.Length == 0)
            {
                continue;
            }

            int to = random.Next(13);
            List<int> expected = [.. model.Take(to).Where((_, i) => !pages.Contains(i)), .. pages.Select(i => model[i]), .. model.Skip(to).Where((_, i) => !pages.Contains(i + to))];
            bool changed = !expected.SequenceEqual(model);
            Assert.Equal(changed, organizer.Move(pages, to));
            moves += changed ? 1 : 0;
            model = expected;
            Assert.Equal(model, Widths(session));
        }

        while (history.Undo())
        {
            moves--;
        }

        Assert.Equal(0, moves);
        Assert.Equal(Enumerable.Range(1, 12), Widths(session));
    }

    [Fact]
    public async Task Rotating_writes_each_page_s_own_entry_and_undo_puts_back_the_inherited_rotation()
    {
        PdfDocument source = PdfDocument.Open(Corpus.Bytes("page-tree-inherited.pdf"));
        ((CosDictionary)source.Resolve(source.Pages[0].Dictionary[Parent]))[Rotate] = new CosInteger(90);
        await using DocumentSession session = Open(Save(source));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        await LoadMetricsAsync(session);
        PdfPage first = session.Document.Pages[0];
        Assert.False(first.Dictionary.ContainsKey(Rotate));
        Assert.Equal(90, first.Rotation);

        Assert.True(organizer.Rotate([0], 1));
        Assert.Equal(180, first.Rotation);
        Assert.True(session.TryGetPageMetrics(0, out PageMetrics metrics));
        Assert.Equal(180, metrics.Rotation);
        Assert.Equal(90, session.Document.Pages[1].Rotation);

        Assert.True(history.Undo());
        Assert.False(first.Dictionary.ContainsKey(Rotate)); // the inherited value shows again
        Assert.Equal(90, first.Rotation);
        Assert.True(session.TryGetPageMetrics(0, out metrics));
        Assert.Equal(90, metrics.Rotation);

        Assert.True(history.Redo());
        Assert.Equal(180, first.Rotation);
        Assert.True(organizer.Rotate([0, 1], -1));
        Assert.Equal([90, 0], session.Document.Pages.Select(page => page.Rotation));
        Assert.False(organizer.Rotate([0], 4)); // a full turn changes nothing
    }

    [Fact]
    public async Task Rotating_the_rotation_corpus_page_turns_it_and_undo_restores_its_own_entry()
    {
        await using DocumentSession session = Open(Corpus.Bytes("page-rotation.pdf"));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        PdfPage page = session.Document.Pages[0];
        int rotation = page.Rotation;
        CosObject? own = page.Dictionary.TryGetValue(Rotate, out CosObject? value) ? value : null;

        Assert.True(organizer.Rotate([0], 3));
        Assert.Equal((rotation + 270) % 360, page.Rotation);
        Assert.True(history.Undo());
        Assert.Equal(rotation, page.Rotation);
        Assert.Equal(own, page.Dictionary.TryGetValue(Rotate, out value) ? value : null);
    }

    [Fact]
    public async Task Deleting_keeps_each_page_s_reference_so_undo_puts_back_the_same_objects_and_every_page_cannot_be_deleted()
    {
        await using DocumentSession session = Open(Numbered(5));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        PdfDocument document = session.Document;
        (CosDictionary Dictionary, CosReference Reference)[] before = [.. document.Pages.Select(page => (page.Dictionary, page.Reference!))];
        organizer.Select(3);
        PagesChangedEventArgs? change = null;
        organizer.PagesChanged += (_, e) => change = e;

        Assert.False(organizer.Delete([0, 1, 2, 3, 4]));
        Assert.True(organizer.Delete([1, 3]));

        Assert.Equal([1, 3, 5], Widths(session));
        Assert.Equal(3, session.PageCount);
        Assert.Equal([0, -1, 1, -1, 2], change!.OldToNew);
        Assert.Empty(organizer.Selected);
        Assert.IsType<CosNull>(document.Resolve(before[1].Reference));
        Assert.Equal("Delete pages", history.UndoName);

        Assert.True(history.Undo());
        Assert.Equal([1, 2, 3, 4, 5], Widths(session));
        for (int i = 0; i < 5; i++)
        {
            Assert.Same(before[i].Dictionary, document.Pages[i].Dictionary);
            Assert.Equal(before[i].Reference, document.Pages[i].Reference);
            Assert.Same(before[i].Dictionary, document.Resolve(before[i].Reference));
        }

        Assert.True(history.Redo());
        Assert.Equal([1, 3, 5], Widths(session));
        Assert.True(history.Undo());
        AssertSavedPages(session, [1, 2, 3, 4, 5]);
    }

    [Fact]
    public async Task A_deleted_page_that_inherited_its_attributes_comes_back_with_them()
    {
        await using DocumentSession session = Open(Corpus.Bytes("page-tree-inherited.pdf"));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        PdfPage page = session.Document.Pages[0];
        PdfRectangle mediaBox = page.MediaBox;
        CosDictionary resources = page.Resources!;

        Assert.True(organizer.Delete([0]));
        Assert.True(history.Undo());

        PdfPage restored = session.Document.Pages[0];
        Assert.Same(page.Dictionary, restored.Dictionary);
        Assert.Equal(mediaBox, restored.MediaBox);
        Assert.Same(resources, restored.Resources);
        using var stream = new MemoryStream();
        session.Document.Save(stream);
        using PdfDocument saved = PdfDocument.Open(stream.ToArray());
        Assert.Equal(2, saved.Pages.Count);
        Assert.Equal(mediaBox, saved.Pages[0].MediaBox);
        Assert.NotNull(saved.Pages[0].Resources);
        Assert.DoesNotContain(saved.Diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task A_blank_page_takes_its_neighbor_s_size_and_is_removed_and_restored_by_undo_and_redo()
    {
        await using DocumentSession session = Open(Numbered(3));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        PagesChangedEventArgs? change = null;
        organizer.PagesChanged += (_, e) => change = e;

        Assert.Equal(1, organizer.InsertBlank(1));
        Assert.Equal([1, 1, 2, 3], Widths(session));
        Assert.Equal([0, 2, 3], change!.OldToNew);
        Assert.Equal([1], organizer.Selected);
        Assert.Equal(3, organizer.InsertBlank(3, new PdfRectangle(0, 0, 700, 500)));
        Assert.Equal([1, 1, 2, 7, 3], Widths(session));
        CosDictionary blank = session.Document.Pages[1].Dictionary;

        Assert.True(history.Undo());
        Assert.True(history.Undo());
        Assert.Equal([1, 2, 3], Widths(session));
        Assert.True(history.Redo());
        Assert.Same(blank, session.Document.Pages[1].Dictionary);
        Assert.Equal([1, 1, 2, 3], Widths(session));
        AssertSavedPages(session, [1, 1, 2, 3]);
    }

    [Fact]
    public async Task Pages_inserted_from_another_document_are_copied_once_and_undo_and_redo_take_them_out_and_back()
    {
        await using DocumentSession session = Open(Numbered(2));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);
        using PdfDocument other = PdfDocument.Open(Numbered(4, scale: 10));

        Assert.Equal(2, await organizer.InsertFromAsync(other, 1..3, 1, Token));
        Assert.Equal([1, 20, 30, 2], Widths(session));
        Assert.Equal([1, 2], organizer.Selected.Order());
        Assert.Equal("Insert pages", history.UndoName);
        Assert.Equal(0, await organizer.InsertFromAsync(other, 2..2, 0, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => organizer.InsertFromAsync(session.Document, .., 0, Token));

        Assert.True(history.Undo());
        Assert.Equal([1, 2], Widths(session));
        Assert.True(history.Redo());
        Assert.Equal([1, 20, 30, 2], Widths(session));
        AssertSavedPages(session, [1, 20, 30, 2]);
    }

    [Fact]
    public async Task Extracting_writes_the_pages_in_the_order_given_and_leaves_the_document_as_it_is()
    {
        await using DocumentSession session = Open(Numbered(5));
        using var organizer = new PageOrganizer(session);
        using var output = new MemoryStream();

        await organizer.ExtractAsync([3, 1, 2], output, Token);

        using PdfDocument extracted = PdfDocument.Open(output.ToArray());
        Assert.Equal([4, 2, 3], extracted.Pages.Select(page => (int)(page.MediaBox.Width / 100)));
        Assert.Equal([1, 2, 3, 4, 5], Widths(session));
        await Assert.ThrowsAsync<ArgumentException>(() => organizer.ExtractAsync([], output, Token));
    }

    [Fact]
    public async Task Selection_follows_the_pages_and_ranges_extend_from_the_last_page_chosen()
    {
        await using DocumentSession session = Open(Numbered(6));
        using var organizer = new PageOrganizer(session);
        int changes = 0;
        organizer.SelectionChanged += (_, _) => changes++;

        organizer.Select(1);
        organizer.Select(3, range: true);
        Assert.Equal([1, 2, 3], organizer.Selected.Order());
        organizer.Select(5, extend: true);
        organizer.Select(2, extend: true);
        Assert.Equal([1, 3, 5], organizer.Selected.Order());

        Assert.True(organizer.Move([.. organizer.Selected], 0));
        Assert.Equal([0, 1, 2], organizer.Selected.Order());
        Assert.Equal([2, 4, 6, 1, 3, 5], Widths(session));
        organizer.ClearSelection();
        Assert.Empty(organizer.Selected);
        Assert.True(changes >= 5);
    }

    [Fact]
    public async Task Keys_move_the_selection_move_the_selected_pages_and_delete_them_as_in_every_shell()
    {
        await using DocumentSession session = Open(Numbered(6));
        var history = new EditHistory(session);
        using var organizer = new PageOrganizer(session, history);

        Assert.True(organizer.HandleKey(InputKey.ArrowRight, InputModifiers.None, columns: 3)); // nothing chosen yet: the first page
        Assert.Equal([0], organizer.Selected);
        Assert.True(organizer.HandleKey(InputKey.ArrowDown, InputModifiers.None, columns: 3));
        Assert.Equal([3], organizer.Selected);
        Assert.True(organizer.HandleKey(InputKey.ArrowRight, InputModifiers.Shift, columns: 3));
        Assert.Equal([3, 4], organizer.Selected.Order());
        Assert.Equal(4, organizer.FocusedPage);

        Assert.True(organizer.HandleKey(InputKey.ArrowLeft, InputModifiers.Control, columns: 3));
        Assert.Equal([1, 2, 4, 5, 3, 6], Widths(session));
        Assert.Equal([2, 3], organizer.Selected.Order());
        Assert.True(organizer.HandleKey(InputKey.ArrowUp, InputModifiers.Meta, columns: 3));
        Assert.Equal([4, 5, 1, 2, 3, 6], Widths(session));
        Assert.True(organizer.HandleKey(InputKey.Delete, InputModifiers.None));
        Assert.Equal([1, 2, 3, 6], Widths(session));
        Assert.True(organizer.HandleKey(InputKey.End, InputModifiers.None));
        Assert.Equal([3], organizer.Selected);
        Assert.False(organizer.HandleKey(InputKey.Space, InputModifiers.None));

        Assert.True(history.Undo());
        Assert.Equal([4, 5, 1, 2, 3, 6], Widths(session));
    }

    [Fact]
    public async Task A_file_s_pages_are_inserted_from_its_stream()
    {
        await using DocumentSession session = Open(Numbered(2));
        using var organizer = new PageOrganizer(session);
        using var file = new MemoryStream(Numbered(3, scale: 10));

        Assert.Equal(3, await organizer.InsertFileAsync(file, 2, Token));

        Assert.Equal([1, 2, 10, 20, 30], Widths(session));
        Assert.True(file.CanRead); // left open for the caller
    }

    [Fact]
    public async Task A_warning_before_deleting_from_a_tagged_document_can_refuse_the_change()
    {
        PdfDocument source = PdfDocument.Open(Numbered(3));
        source.CreateStructureTree();
        await using DocumentSession session = Open(Save(source));
        using var organizer = new PageOrganizer(session);
        var warnings = new List<PageOrganizerWarning>();
        bool refuse = true;
        organizer.Warning += (_, e) =>
        {
            warnings.Add(e.Kind);
            e.Cancel = refuse;
        };

        Assert.False(organizer.Delete([0]));
        Assert.Equal(3, session.PageCount);
        Assert.True(organizer.Move([0], 3)); // a move leaves the structure as it is: no warning
        refuse = false;
        Assert.True(organizer.Delete([0]));
        Assert.Equal([PageOrganizerWarning.OrphansStructure, PageOrganizerWarning.OrphansStructure], warnings);
    }

    [Fact]
    public async Task A_warning_carries_a_message_for_the_shells_to_show()
    {
        PdfDocument source = PdfDocument.Open(Numbered(2));
        source.CreateStructureTree();
        await using DocumentSession session = Open(Save(source));
        using var organizer = new PageOrganizer(session);
        string? message = null;
        organizer.Warning += (_, e) => message = e.Message;

        Assert.True(organizer.Delete([0]));

        Assert.StartsWith("This document is tagged", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_organizer_reads_the_page_labels_and_reads_them_again_after_a_change()
    {
        await using DocumentSession session = Open(Corpus.Bytes("page-labels.pdf"));
        using var organizer = new PageOrganizer(session);
        int changes = 0;
        organizer.LabelsChanged += (_, _) => changes++;

        await WaitAsync(() => organizer.Labels is not null);
        Assert.Equal(["i", "ii", "iii", "1", "2", "IV"], Enumerable.Range(0, 6).Select(organizer.GetPageLabel));
        Assert.Equal("Cover", organizer.GetPageLabel(11));
        Assert.Equal("13", organizer.GetPageLabel(12)); // past the table: a page number

        // Labels follow page indices: a page inserted before page 1 is "i", and the last page's label goes to the new last page.
        int seen = changes;
        Assert.Equal(0, organizer.InsertBlank(0));
        await WaitAsync(() => changes > seen);
        Assert.Equal(13, organizer.Labels!.Count);
        Assert.Equal("Cover", organizer.GetPageLabel(12));
        Assert.Equal("i", organizer.GetPageLabel(0));
    }

    [Fact]
    public async Task A_document_without_page_labels_is_labeled_by_page_numbers()
    {
        await using DocumentSession session = Open(Numbered(3));
        using var organizer = new PageOrganizer(session);
        Assert.Equal("2", organizer.GetPageLabel(1)); // before the read too

        await WaitAsync(() => organizer.Labels is not null);

        Assert.False(organizer.Labels!.HasLabels);
        Assert.Equal(["1", "2", "3"], Enumerable.Range(0, 3).Select(organizer.GetPageLabel));
    }

    [Theory]
    [InlineData(200, 400, 0)] // the middle stays
    [InlineData(48, 400, 0)] // the edge zone's inner border
    [InlineData(24, 400, -10)] // half way into the zone: half speed, up
    [InlineData(0, 400, -20)]
    [InlineData(-30, 400, -20)] // past the edge: full speed
    [InlineData(376, 400, 10)]
    [InlineData(450, 400, 20)]
    [InlineData(10, 80, -10)] // a short viewport's zones are a quarter of it each: 20 long
    [InlineData(10, 0, 0)] // no viewport
    [InlineData(double.NaN, 400, 0)]
    public void A_drag_near_an_edge_scrolls_toward_it_faster_the_nearer_it_is(double position, double length, double step) =>
        Assert.Equal(step, PageOrganizer.GetAutoScrollStep(position, length), 6);

    [Fact]
    public async Task An_annotation_edit_on_a_page_whose_deletion_is_undone_undoes_on_that_page()
    {
        await using DocumentSession session = Open(Numbered(3));
        var history = new EditHistory(session);
        var layer = new AnnotationLayer(session) { History = history };
        await layer.ReadPageAsync(1, Token);
        Assert.NotNull(layer.Add(1, page => page.AddSquareAnnotation(new PdfRectangle(20, 20, 60, 60))));
        using var organizer = new PageOrganizer(session, history);

        Assert.True(organizer.Delete([1]));
        Assert.True(history.Undo()); // the deletion: the page and its note come back
        Assert.Equal(3, session.PageCount);
        Assert.True(history.Undo()); // the note's step finds its page again
        Assert.Empty(session.Document.Pages[1].Annotations);
    }

    [Fact]
    public async Task An_annotation_edit_on_a_page_deleted_outside_the_history_is_dropped_with_every_older_step()
    {
        await using DocumentSession session = Open(Numbered(3));
        var history = new EditHistory(session);
        var layer = new AnnotationLayer(session) { History = history };
        await layer.ReadPageAsync(1, Token);
        Assert.NotNull(layer.Add(1, page => page.AddSquareAnnotation(new PdfRectangle(20, 20, 60, 60))));
        using var organizer = new PageOrganizer(session); // records nothing

        Assert.True(organizer.Delete([1]));

        Assert.False(history.Undo());
        Assert.False(history.CanUndo);
        Assert.Equal(2, session.PageCount);
    }

    [Fact]
    public async Task The_session_s_components_reset_their_per_page_state_when_the_pages_change()
    {
        await using DocumentSession session = Open(Numbered(4, text: true));
        var layout = await PageLayout.CreateAsync(session, cancellationToken: Token);
        using var surface = new HeadlessSurface();
        using var scheduler = new TileScheduler(session, layout, surface);
        var selection = new TextSelection(session);
        using var search = new DocumentSearch(session);
        var layer = new AnnotationLayer(session, scheduler);
        var bridge = new AccessibilityBridge(session);
        await selection.ReadPageAsync(3, Token);
        await layer.ReadPageAsync(3, Token);
        await bridge.ReadPageAsync(3, Token);
        search.Search("Page 4");
        await WaitAsync(() => search.IsSearchComplete);
        Assert.Equal(3, Assert.Single(search.Matches).PageIndex);
        scheduler.Update(new Viewport(0, 0, 400, 3000, 0.5));
        for (int frame = 0; frame < 2000 && !scheduler.IsIdle; frame++)
        {
            scheduler.RunFrame(TimeSpan.FromSeconds(1));
            await Task.Delay(1, Token);
        }

        Assert.NotEmpty(surface.Tiles);
        using var organizer = new PageOrganizer(session);
        selection.SelectAll();

        Assert.True(organizer.Move([3], 0));

        Assert.True(selection.IsEmpty);
        Assert.False(selection.TryGetPage(3, out _));
        Assert.Equal(0, layer.GetCount(3));
        Assert.False(bridge.IsPageLoaded(3));
        Assert.Equal(4, bridge.Root.Children.Count);
        Assert.Empty(surface.Tiles); // every page has another index now: no tile of the old order stays
        await WaitAsync(() => search.IsSearchComplete);
        Assert.Equal(0, Assert.Single(search.Matches).PageIndex); // searched again over the new order
        PageLayout moved = PageLayout.Create([.. Enumerable.Range(0, 4).Select(i => session.TryGetPageMetrics(i, out PageMetrics m) ? m : default)]);
        scheduler.SetLayout(moved);
        Viewport anchored = moved.Anchor(layout, new Viewport(0, layout.GetPageBounds(3).Y * 0.5, 400, 300, 0.5), [1, 2, 3, 0]);
        Assert.Equal(0, moved.GetCurrentPage(anchored));
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (int i = 0; i < 2000 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    private static DocumentSession Open(byte[] file) =>
        DocumentSession.Open(file, new ViewerOptions().WithDocumentOptions(new PdfOptions().UseTimeProvider(FixedTimeProvider.Instance)).WithThreading(ViewerThreading.Cooperative));

    /// <summary>A document of <paramref name="count"/> pages, page n being n × 100 (× scale) points wide, so a page's width names it.</summary>
    private static byte[] Numbered(int count, int scale = 1, bool text = false)
    {
        using PdfDocument document = PdfDocument.Create();
        for (int i = 1; i <= count; i++)
        {
            PdfPage page = document.Pages.Add(new PdfRectangle(0, 0, i * 100 * scale, 300));
            if (text)
            {
                PdfCanvasFont helvetica = document.GetStandard14Font(Standard14Font.Helvetica);
                using PdfCanvas canvas = page.CreateCanvas();
                canvas.BeginText();
                canvas.SetFont(helvetica, 12);
                canvas.MoveText(10, 100);
                canvas.ShowText($"Page {i}");
                canvas.EndText();
            }
        }

        document.Pages.RemoveAt(0); // the page a new document starts with
        return Save(document);
    }

    private static byte[] Save(PdfDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream);
        document.Dispose();
        return stream.ToArray();
    }

    private static int[] Widths(DocumentSession session) => [.. session.Document.Pages.Select(page => (int)Math.Round(page.MediaBox.Width / 100))];

    private static async Task LoadMetricsAsync(DocumentSession session)
    {
        for (int i = 0; i < session.PageCount; i++)
        {
            await session.GetPageMetricsAsync(i, Token);
        }
    }

    private static void AssertMetrics(DocumentSession session)
    {
        for (int i = 0; i < session.PageCount; i++)
        {
            Assert.True(session.TryGetPageMetrics(i, out PageMetrics metrics));
            Assert.Equal(i, metrics.Index);
            Assert.Equal(session.Document.Pages[i].CropBox, metrics.CropBox);
        }
    }

    private static void AssertSavedPages(DocumentSession session, int[] widths)
    {
        using var stream = new MemoryStream();
        session.Document.Save(stream);
        using PdfDocument saved = PdfDocument.Open(stream.ToArray());
        Assert.Equal(widths, saved.Pages.Select(page => (int)Math.Round(page.MediaBox.Width / 100)));
        Assert.DoesNotContain(saved.Diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
    }
}
