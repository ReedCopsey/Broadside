using System.Text;
using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Images;
using Broadside.Objects;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>
/// The viewers' content-editing mode (#679): a page's text blocks, images, paths and forms read as items, moved, resized, deleted,
/// inserted and edited in place, each change one step of the edit history that puts back the page's previous content stream
/// (ISO 32000-2 §7.8.2, §8.3.4, §8.9.1, §9.4.1, §9.10.1).
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class ContentEditingTests
{
    private static readonly PdfRectangle ImageArea = new(300, 600, 400, 650);
    private static readonly PdfRectangle PathArea = new(72, 400, 122, 430);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_page_reads_as_text_blocks_images_paths_and_a_locked_form()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        IReadOnlyList<ContentItem> items = f.Items;

        ContentItem image = Assert.Single(items, item => item.Kind == ContentItemKind.Image);
        AssertNear(ImageArea, image.Bounds);
        Assert.True(image.CanMove);
        ContentItem path = Assert.Single(items, item => item.Kind == ContentItemKind.Path);
        AssertNear(PathArea, path.Bounds);
        ContentItem form = Assert.Single(items, item => item.Kind == ContentItemKind.Form);
        Assert.True(form.IsLocked);
        AssertNear(new PdfRectangle(300, 400, 400, 420), form.Bounds);

        // Two lines one below the other are one block; a line far below is another; the form's text is locked.
        ContentItem paragraph = Block(f, "Invoice total");
        Assert.Equal("Invoice total\ndue in thirty days", paragraph.Text);
        Assert.True(paragraph.CanEditText);
        Assert.True(paragraph.CanMove);
        Assert.Equal("Footer note", Block(f, "Footer").Text);
        ContentItem shared = Block(f, "Shared");
        Assert.True(shared.IsLocked);
        Assert.False(shared.CanEditText);
        Assert.Equal(-1, shared.FirstOperator);

        // Hit testing prefers text, then the topmost of the rest; nothing over the empty page.
        Assert.Same(paragraph, f.Editing.HitTest(new PagePoint(0, 80, 703)));
        Assert.Same(image, f.Editing.HitTest(new PagePoint(0, 350, 625)));
        Assert.Same(path, f.Editing.HitTest(new PagePoint(0, 90, 410)));
        Assert.Null(f.Editing.HitTest(new PagePoint(0, 500, 100)));
    }

    [Fact]
    public async Task Moving_an_image_rewrites_its_cm_and_undo_puts_back_the_content_stream()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        PdfPage page = f.Session.Document.Pages[0];
        CosObject contents = page.Dictionary[new CosName("Contents")];
        ContentItem image = Single(f, ContentItemKind.Image);
        int operators = OperatorCount(f);

        Assert.True(f.Editing.Move(image, 20, -30));
        ContentItem moved = Single(f, ContentItemKind.Image);
        AssertNear(new PdfRectangle(320, 570, 420, 620), moved.Bounds);
        Assert.Same(moved, f.Editing.Selected);
        Assert.Equal(operators, OperatorCount(f)); // the q cm … Q that wrapped it is rewritten, not nested
        Assert.Equal("Move content", f.History.UndoName);

        Assert.True(f.History.Undo());
        Assert.Same(contents, page.Dictionary[new CosName("Contents")]); // the stream object itself comes back (ADR 0004)
        AssertNear(ImageArea, Single(f, ContentItemKind.Image).Bounds);
        Assert.Null(f.Editing.Selected);
        Assert.True(f.History.Redo());
        AssertNear(new PdfRectangle(320, 570, 420, 620), Single(f, ContentItemKind.Image).Bounds);
    }

    [Fact]
    public async Task Resizing_and_deleting_an_image_and_moving_a_path_each_undo()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        var area = new PdfRectangle(100, 100, 300, 200);
        Assert.True(f.Editing.Resize(Single(f, ContentItemKind.Image), area));
        AssertNear(area, Single(f, ContentItemKind.Image).Bounds);
        Assert.Equal("Resize image", f.History.UndoName);
        Assert.True(f.History.Undo());
        AssertNear(ImageArea, Single(f, ContentItemKind.Image).Bounds);

        Assert.True(f.Editing.Delete(Single(f, ContentItemKind.Image)));
        Assert.DoesNotContain(f.Items, item => item.Kind == ContentItemKind.Image);
        Assert.Empty(f.Session.Document.Pages[0].ExtractImages());
        Assert.True(f.History.Undo());
        Assert.Single(f.Session.Document.Pages[0].ExtractImages());

        // A path drawn without a q cm … Q of its own gets one.
        Assert.True(f.Editing.Move(Single(f, ContentItemKind.Path), 10, 10));
        AssertNear(new PdfRectangle(82, 410, 132, 440), Single(f, ContentItemKind.Path).Bounds);
        Assert.True(f.History.Undo());
        AssertNear(PathArea, Single(f, ContentItemKind.Path).Bounds);

        // A text block whose text objects show nothing else moves as a whole: each BT … ET gets a q cm … Q.
        PdfRectangle before = Block(f, "Invoice total").Bounds;
        Assert.True(f.Editing.Move(Block(f, "Invoice total"), 0, -50));
        Assert.Equal(before.Bottom - 50, Block(f, "Invoice total").Bounds.Bottom, 3);
        Assert.Equal("Invoice total\ndue in thirty days", Block(f, "Invoice total").Text);
        Assert.True(f.History.Undo());
        Assert.Equal(before.Bottom, Block(f, "Invoice total").Bounds.Bottom, 3);

        // A form is locked.
        ContentItem form = Single(f, ContentItemKind.Form);
        Assert.False(f.Editing.Move(form, 5, 5));
        Assert.False(f.Editing.Delete(form));
    }

    [Fact]
    public async Task Inserting_an_image_and_text_adds_items_that_undo_removes()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        var area = new PdfRectangle(400, 100, 480, 140);
        ContentItem image = Assert.IsType<ContentItem>(f.Editing.InsertImage(0, area, PngSamples.Rgb(4, 2, alpha: false, interlaced: false)));
        AssertNear(area, image.Bounds);
        Assert.Equal(2, f.Session.Document.Pages[0].ExtractImages().Count);
        Assert.Equal("Add image", f.History.UndoName);

        ContentItem text = Assert.IsType<ContentItem>(f.Editing.InsertText(0, new PathPoint(72, 300), "Approved", new TextEditStyle(null, 14, new PdfDeviceColor(1, 0, 0))));
        Assert.Equal("Approved", text.Text);
        Assert.Contains("Approved", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);

        Assert.True(f.History.Undo());
        Assert.DoesNotContain("Approved", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);
        Assert.True(f.History.Undo());
        Assert.Single(f.Session.Document.Pages[0].ExtractImages());
    }

    [Fact]
    public async Task Replacing_a_blocks_text_changes_the_extracted_text_and_undoes()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        ContentEditResult result = f.Editing.ReplaceText(Block(f, "Footer"), "Signed copy");
        Assert.True(result.Applied);
        Assert.False(result.FontSubstituted);
        Assert.Null(f.Editing.Notice);
        string text = f.Session.Document.Pages[0].ExtractText().Text;
        Assert.Contains("Signed copy", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Footer note", text, StringComparison.Ordinal);
        Assert.Equal("Signed copy", Block(f, "Signed").Text);
        Assert.Equal("Edit text", f.History.UndoName);

        Assert.True(f.History.Undo());
        Assert.Contains("Footer note", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);

        // The same text is no change; a locked block is never edited.
        Assert.False(f.Editing.ReplaceText(Block(f, "Footer"), "Footer note").Applied);
        Assert.False(f.Editing.ReplaceText(Block(f, "Shared"), "Final").Applied);
    }

    [Fact]
    public async Task A_character_the_subset_font_lacks_is_shown_in_a_substitute_font_with_a_notice()
    {
        await using Fixture f = await Fixture.OpenAsync(Corpus.Bytes("text-replace.pdf"));
        ContentItem invoice = Block(f, "Invoice");
        Assert.True(invoice.CanEditText);
        ContentEditResult result = f.Editing.ReplaceText(invoice, "Receipt Wxyz");
        Assert.True(result.Applied);
        Assert.True(result.FontSubstituted);
        Assert.NotNull(f.Editing.Notice);
        Assert.Contains("Receipt Wxyz", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);
        Assert.True(f.History.Undo());
        Assert.Contains("Invoice", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);

        // The form XObject's text is shared with page 2: locked.
        ContentItem status = Block(f, "Status");
        Assert.True(status.IsLocked);
        Assert.False(f.Editing.ReplaceText(status, "Status: Final").Applied);
    }

    [Fact]
    public async Task Gestures_select_drag_and_edit_in_place()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        f.Editing.IsEditing = true;
        var changes = 0;
        var editing = 0;
        f.Editing.Changed += (_, _) => changes++;
        f.Editing.EditingChanged += (_, _) => editing++;

        // A drag moves the image; the overlay follows the drag before anything changes.
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 350, 625)));
        Assert.Equal(ContentItemKind.Image, f.Editing.Selected!.Kind);
        Assert.True(f.Editing.PointerMove(new PagePoint(0, 360, 635)));
        Assert.True(f.Editing.IsDragging);
        Assert.Equal(new PathPoint(10, 10), f.Editing.DragOffset);
        AssertNear(ImageArea, Single(f, ContentItemKind.Image).Bounds);
        Assert.True(f.Editing.PointerUp(new PagePoint(0, 370, 645)));
        AssertNear(new PdfRectangle(320, 620, 420, 670), Single(f, ContentItemKind.Image).Bounds);
        Assert.True(changes > 0);

        // Delete removes the selection; a press over nothing clears it.
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 90, 410)));
        Assert.True(f.Editing.DeleteSelected());
        Assert.DoesNotContain(f.Items, item => item.Kind == ContentItemKind.Path);
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 500, 100)));
        Assert.Null(f.Editing.Selected);

        // A double click on a text block edits it in place; committing replaces its text.
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 80, 503), clicks: 2));
        Assert.Equal("Footer note", f.Editing.EditText);
        Assert.Equal(1, editing);
        Assert.True(f.Editing.SetEditText("Paid in full"));
        ContentEditResult result = Assert.IsType<ContentEditResult>(f.Editing.CommitTextEdit());
        Assert.True(result.Applied);
        Assert.Null(f.Editing.Editing);
        Assert.Equal(2, editing);
        Assert.Contains("Paid in full", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);

        // Canceling keeps the text; leaving the mode clears the selection.
        Assert.True(f.Editing.BeginTextEdit(Block(f, "Paid")));
        Assert.True(f.Editing.CancelTextEdit());
        Assert.Contains("Paid in full", f.Session.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);
        f.Editing.IsEditing = false;
        Assert.Null(f.Editing.Selected);
        Assert.False(f.Editing.PointerDown(new PagePoint(0, 350, 625)));
    }

    [Fact]
    public async Task Hit_testing_allocates_nothing()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        ContentEditing editing = f.Editing;
        void HitTests()
        {
            _ = editing.HitTest(new PagePoint(0, 80, 703));
            _ = editing.HitTest(new PagePoint(0, 350, 625));
            _ = editing.HitTest(new PagePoint(0, 500, 100));
        }

        Assert.Equal(0, Allocations.Measure(HitTests));
    }

    [Fact]
    public async Task Edits_of_an_unread_or_stale_item_are_refused()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        ContentItem image = Single(f, ContentItemKind.Image);
        Assert.True(f.Editing.Move(image, 1, 1));
        Assert.False(f.Editing.Move(image, 1, 1)); // the item read before the move is stale
        Assert.False(f.Editing.Delete(image));
        Assert.Empty(f.Editing.GetItems(1));
    }

    [Fact]
    public async Task The_page_content_before_and_after_a_text_replace_and_an_image_move()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        var text = new StringBuilder();
        text.Append("before\n").Append(Content(f)).Append('\n');
        Assert.True(f.Editing.ReplaceText(Block(f, "Footer"), "Signed copy").Applied);
        text.Append("after replace\n").Append(Content(f)).Append('\n');
        Assert.True(f.Editing.Move(Single(f, ContentItemKind.Image), 20, -30));
        text.Append("after move\n").Append(Content(f)).Append('\n');
        await VerifyXunit.Verifier.Verify(text.ToString());
    }

    internal static byte[] Sample()
    {
        using var document = PdfDocument.Create();
        document.Pages.Add(new PdfRectangle(0, 0, 612, 792));
        document.Pages.Add(new PdfRectangle(0, 0, 612, 792));
        PdfCanvasFont helvetica = document.GetStandard14Font(Standard14Font.Helvetica);
        PdfFormXObject form = document.CreateFormXObject(new PdfRectangle(0, 0, 100, 20));
        using (PdfCanvas canvas = form.CreateCanvas())
        {
            Line(canvas, helvetica, 2, 5, "Shared");
        }

        PdfImage image = document.CreateImageFromPng(PngSamples.Rgb(4, 2, alpha: false, interlaced: false));
        using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            Line(canvas, helvetica, 72, 700, "Invoice total");
            Line(canvas, helvetica, 72, 686, "due in thirty days");
            Line(canvas, helvetica, 72, 500, "Footer note");
            canvas.DrawImage(image, ImageArea.Left, ImageArea.Bottom, ImageArea.Width, ImageArea.Height);
            canvas.SetFillColor(PdfColor.FromRgb(0, 0, 1));
            canvas.Rectangle(PathArea.Left, PathArea.Bottom, PathArea.Width, PathArea.Height);
            canvas.Fill();
            canvas.SaveState();
            canvas.Translate(300, 400);
            canvas.DrawForm(form);
            canvas.RestoreState();
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static void Line(PdfCanvas canvas, PdfCanvasFont font, double x, double y, string text)
    {
        canvas.BeginText();
        canvas.SetFont(font, 12);
        canvas.MoveText(x, y);
        canvas.ShowText(text);
        canvas.EndText();
    }

    private static ContentItem Block(Fixture f, string start) =>
        Assert.Single(f.Items, item => item.Kind == ContentItemKind.TextBlock && item.Text!.StartsWith(start, StringComparison.Ordinal));

    private static ContentItem Single(Fixture f, ContentItemKind kind) => Assert.Single(f.Items, item => item.Kind == kind);

    private static int OperatorCount(Fixture f)
    {
        var counter = new CountingEditor();
        f.Session.Document.Pages[0].RewriteContent(counter);
        return counter.Count;
    }

    private static string Content(Fixture f)
    {
        PdfDocument document = f.Session.Document;
        var bytes = new List<byte>();
        switch (document.Resolve(document.Pages[0].Dictionary[new CosName("Contents")]))
        {
            case CosStream stream:
                bytes.AddRange(document.DecodeStream(stream).ToArray());
                break;
            case CosArray array:
                foreach (CosObject part in array)
                {
                    bytes.AddRange(document.DecodeStream((CosStream)document.Resolve(part)).ToArray());
                    bytes.Add((byte)'\n');
                }

                break;
        }

        return Encoding.Latin1.GetString([.. bytes]).ReplaceLineEndings("\n").Trim();
    }

    private static void AssertNear(PdfRectangle expected, PdfRectangle actual)
    {
        Assert.Equal(expected.Left, actual.Left, 3);
        Assert.Equal(expected.Bottom, actual.Bottom, 3);
        Assert.Equal(expected.Right, actual.Right, 3);
        Assert.Equal(expected.Top, actual.Top, 3);
    }

    private sealed class CountingEditor : Broadside.Content.ContentEditor
    {
        public int Count { get; private set; }

        public override void EndRun(Broadside.Content.ContentContext context) => Count = Math.Max(Count, OperatorCount);
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private Fixture(DocumentSession session)
        {
            Session = session;
            Layer = new AnnotationLayer(session);
            History = new EditHistory(session);
            Editing = new ContentEditing(Layer, History);
        }

        public DocumentSession Session { get; }

        public AnnotationLayer Layer { get; }

        public EditHistory History { get; }

        public ContentEditing Editing { get; }

        public IReadOnlyList<ContentItem> Items => Editing.GetItems(0);

        public static async Task<Fixture> OpenAsync(byte[] file)
        {
            var fixture = new Fixture(RedactionSessionTests.Fixture.OpenSession(file));
            await fixture.Layer.ReadPageAsync(0, Token);
            await fixture.Editing.ReadPageAsync(0, Token);
            return fixture;
        }

        public async ValueTask DisposeAsync() => await Session.DisposeAsync();
    }
}
