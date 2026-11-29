using System.Text;
using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Rendering;
using Broadside.Rendering.Tests;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>
/// The viewer's redaction mode (#653): marks made by area, selection and search as Redact annotations, undone and redone with the
/// layer's history, previewed as they will look, and applied so the text is gone from the extracted text and from every decoded stream
/// of the output (ISO 32000-2 §12.5.6.23, §7.5.6).
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class RedactionSessionTests
{
    private static readonly PdfRectangle SecretArea = new(70, 695, 108, 715);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_redact_tool_marks_a_rubber_band_that_undoes_redoes_and_survives_a_save()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        var changes = 0;
        f.Redaction.Changed += (_, _) => changes++;
        f.Tools.Active = AnnotationToolKind.Redact;
        Assert.True(f.Tools.PointerDown(new PagePoint(0, SecretArea.Left, SecretArea.Bottom), PointerKind.Mouse));
        f.Tools.PointerMove(new PagePoint(0, 100, 705));
        Assert.Equal(AnnotationToolKind.Redact, f.Tools.Preview!.Kind);
        AnnotationTarget target = Assert.NotNull(f.Tools.PointerUp(new PagePoint(0, SecretArea.Right, SecretArea.Top)));

        PdfRedactAnnotation redact = Assert.IsType<PdfRedactAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal(SecretArea, redact.Rect);
        Assert.Equal(new PdfDeviceColor(0), redact.InteriorColor);
        RedactionMark mark = Assert.Single(f.Redaction.Marks);
        Assert.Equal(target, mark.Target);
        Assert.Equal(0, mark.PageIndex);
        Assert.Empty(mark.Quads);
        Assert.True(changes > 0);
        Assert.Same(f.Redaction, f.Tools.Redaction);

        Assert.True(f.History.Undo());
        Assert.Empty(f.Redaction.Marks);
        Assert.True(f.History.Redo());
        Assert.Single(f.Redaction.Marks);

        // A mark is an ordinary annotation: it moves like any other, and a save keeps it for a later review.
        Assert.True(f.Layer.Move(target, 5, 0));
        Assert.Equal(SecretArea.Left + 5, Assert.Single(f.Redaction.Marks).Rectangle.Left);
        using var saved = new MemoryStream();
        await f.Session.Document.SaveAsync(saved, Token);
        await using Fixture reopened = await Fixture.OpenAsync(saved.ToArray());
        Assert.Single(reopened.Redaction.Marks);
    }

    [Fact]
    public async Task The_selection_and_search_results_are_marked_with_their_quadrilaterals_and_the_style()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        f.Redaction.Style = new RedactionStyle(new PdfDeviceColor(0.2, 0.2, 0.2), "REDACTED", RepeatOverlayText: true);

        // Choosing the tool with text selected marks the selection, one mark per page.
        f.Selection.SelectAll();
        f.Tools.Active = AnnotationToolKind.Redact;
        Assert.True(f.Selection.IsEmpty);
        Assert.Equal(2, f.Redaction.Marks.Count);
        Assert.All(f.Redaction.Marks, mark => Assert.NotEmpty(mark.Quads));
        PdfRedactAnnotation styled = Assert.IsType<PdfRedactAnnotation>(f.Layer.GetAnnotation(f.Redaction.Marks[0].Target));
        Assert.Equal("REDACTED", styled.OverlayText);
        Assert.True(styled.RepeatsOverlayText);
        Assert.Equal(new PdfDeviceColor(0.2, 0.2, 0.2), styled.InteriorColor);
        Assert.Equal("Mark for redaction", f.History.UndoName);
        Assert.True(f.History.Undo());
        Assert.Empty(f.Redaction.Marks);

        // Mark all results: one mark per match, one step.
        using var search = new DocumentSearch(f.Session);
        search.Search("Secret");
        await WaitUntilAsync(() => search.IsSearchComplete);
        Assert.Equal(3, search.MatchCount);
        IReadOnlyList<AnnotationTarget> marked = await f.Redaction.MarkMatchesAsync(search.Matches, Token);
        Assert.Equal(3, marked.Count);
        Assert.Equal([0, 0, 1], f.Redaction.Marks.Select(static mark => mark.PageIndex));
        Assert.All(f.Redaction.Marks, mark => Assert.Equal("REDACTED", mark.OverlayText));
        Assert.True(f.History.Undo());
        Assert.Empty(f.Redaction.Marks);
    }

    [Fact]
    public async Task A_preview_draws_the_marks_filled_and_leaves_the_document_unchanged()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        AnnotationTarget target = Assert.NotNull(f.Redaction.MarkArea(0, SecretArea));
        var invalidated = new List<int>();
        f.Layer.Invalidated += (_, e) => invalidated.Add(e.PageIndex);
        uint outlined = await CenterPixelAsync(f.Session);
        PdfFormXObject appearance = Assert.IsType<PdfFormXObject>(f.Layer.GetAnnotation(target).GetAppearance());

        f.Redaction.IsPreviewing = true;
        Assert.Equal([0, 1], invalidated);
        uint filled = await CenterPixelAsync(f.Session);
        Assert.Same(appearance.Stream, f.Layer.GetAnnotation(target).GetAppearance()!.Stream); // the document keeps the outline
        Assert.Single(f.Session.Document.Pages[0].Annotations);

        f.Redaction.IsPreviewing = false;
        Assert.Equal(outlined, await CenterPixelAsync(f.Session));
        Assert.Equal(0u, outlined >> 24); // the outline leaves the center of the mark clear
        Assert.Equal(0xFF000000u, filled); // the preview fills it black
    }

    [Fact]
    public async Task Applying_removes_the_text_from_the_extracted_text_and_from_every_decoded_stream()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        f.Redaction.MarkArea(0, SecretArea);
        using var search = new DocumentSearch(f.Session);
        search.Search("Secret");
        await WaitUntilAsync(() => search.IsSearchComplete);
        await f.Redaction.MarkMatchesAsync(search.Matches, Token);

        RedactionConfirmation confirmation = f.Redaction.GetConfirmation();
        Assert.Equal(4, confirmation.MarkCount);
        Assert.Equal([0, 1], confirmation.PageIndexes);
        Assert.False(confirmation.InvalidatesSignatures);
        Assert.Contains("cannot be undone", confirmation.Message, StringComparison.Ordinal);
        Assert.Contains("2 pages", confirmation.Message, StringComparison.Ordinal);

        using var output = new MemoryStream();
        RedactionResult result = await f.Redaction.ApplyAsync(output, Token);
        Assert.Equal("2 pages redacted", result.Summary);
        Assert.Equal(4, result.MarkCount);
        Assert.True(result.GlyphsRemoved >= 12);
        Assert.Empty(f.Redaction.Marks);
        Assert.False(f.History.CanUndo); // applying cannot be undone

        byte[] file = output.ToArray();
        using PdfDocument redacted = await PdfDocument.OpenAsync(file, Token);
        string first = redacted.Pages[0].ExtractText().Text, second = redacted.Pages[1].ExtractText().Text;
        Assert.DoesNotContain("Secret", first, StringComparison.Ordinal);
        Assert.Contains("Public", first, StringComparison.Ordinal);
        Assert.Contains("Other line", first, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", second, StringComparison.Ordinal);
        Assert.Contains("Keep", second, StringComparison.Ordinal);
        Assert.Empty(redacted.Pages[0].Annotations);
        AssertGoneFromStreams(file, "Secret");
        Assert.Contains("startxref", Encoding.Latin1.GetString(file), StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(Encoding.Latin1.GetString(file), "%%EOF")); // a full save: one revision
    }

    [Fact]
    public async Task A_remote_or_read_only_document_is_neither_applied_nor_marked()
    {
        await using Fixture f = await Fixture.OpenAsync(Corpus.Bytes("encrypted-rc4-128.pdf"));
        if (AnnotationTools.ForbidsAnnotations(f.Session.Document))
        {
            Assert.Null(f.Redaction.MarkArea(0, SecretArea));
            Assert.NotNull(f.Redaction.LastError);
        }

        // An unloaded page takes no mark.
        await using DocumentSession session = Fixture.OpenSession(Sample());
        var layer = new AnnotationLayer(session);
        var redaction = new RedactionSession(layer, new TextSelection(session));
        Assert.Null(redaction.MarkArea(0, SecretArea));
        Assert.Contains("not loaded", redaction.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_before_and_after_apply_matches_its_reviewed_snapshot()
    {
        await using Fixture f = await Fixture.OpenAsync(Sample());
        f.Redaction.Style = new RedactionStyle(new PdfDeviceColor(0), "X", RepeatOverlayText: false);
        f.Redaction.MarkArea(0, SecretArea);
        using var output = new MemoryStream();
        using var rasterizer = new SoftwareRasterizer();
        var region = new PdfRectangle(60, 590, 200, 720);
        using Bitmap before = rasterizer.Render(f.Session.Document.Pages[0], new RenderOptions().WithRegion(region));
        await f.Redaction.ApplyAsync(output, Token);
        using PdfDocument redacted = await new PdfEngine(Fixture.Fonts()).OpenAsync(output.ToArray(), Token);
        using Bitmap after = rasterizer.Render(redacted.Pages[0], new RenderOptions().WithRegion(region));
        using var both = new Bitmap(before.Width, before.Height * 2);
        before.Pixels.CopyTo(both.Pixels);
        after.Pixels.CopyTo(both.Pixels[before.Pixels.Length..]);
        using MemoryStream png = PngSnapshots.Encode(both);
        await Verify(png, "png");
    }

    /// <summary>Two pages: "Secret Public" and "Other line" on the first, "Keep Secret" on the second; Helvetica, compressed content.</summary>
    internal static byte[] Sample()
    {
        using var document = PdfDocument.Create();
        document.Pages.Add(new PdfRectangle(0, 0, 612, 792));
        Write(document, document.Pages[0], (72, 700, "Secret Public"), (72, 600, "Other line"), (72, 500, "Secret again"));
        Write(document, document.Pages[1], (72, 700, "Keep Secret"));
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static void Write(PdfDocument document, PdfPage page, params (double X, double Y, string Text)[] lines)
    {
        using PdfCanvas canvas = page.CreateCanvas();
        foreach ((double x, double y, string text) in lines)
        {
            canvas.BeginText();
            canvas.SetFont(document.GetStandard14Font(Standard14Font.Helvetica), 12);
            canvas.MoveText(x, y);
            canvas.ShowText(text);
            canvas.EndText();
        }
    }

    /// <summary>The pixel of the annotation layer at the mark's center, as premultiplied BGRA packed as ARGB.</summary>
    private static async Task<uint> CenterPixelAsync(DocumentSession session)
    {
        DisplayList list = await session.GetDisplayListAsync(0, DisplayLayers.Annotations, Token);
        using var target = new Bitmap(612, 792);
        using var rasterizer = new SoftwareRasterizer();
        PdfPage page = session.Document.Pages[0];
        rasterizer.Render(list, target, new RenderOptions().GetDeviceTransform(page));
        int x = (int)((SecretArea.Left + SecretArea.Right) / 2), y = 792 - (int)((SecretArea.Bottom + SecretArea.Top) / 2);
        ReadOnlySpan<byte> pixel = target.Pixels.Slice(((y * target.Width) + x) * 4, 4);
        return (uint)((pixel[3] << 24) | (pixel[2] << 16) | (pixel[1] << 8) | pixel[0]);
    }

    private static void AssertGoneFromStreams(byte[] file, string secret)
    {
        string hex = Convert.ToHexString(Encoding.Latin1.GetBytes(secret));
        Assert.DoesNotContain(secret, Encoding.Latin1.GetString(file), StringComparison.Ordinal);
        using PdfDocument document = PdfDocument.Open(file);
        var seen = new HashSet<CosObject>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<CosObject>();
        pending.Push(document.Trailer);
        int streams = 0;
        while (pending.TryPop(out CosObject? value))
        {
            CosObject resolved = document.Resolve(value);
            if (!seen.Add(resolved))
            {
                continue;
            }

            switch (resolved)
            {
                case CosStream stream:
                    string decoded = Encoding.Latin1.GetString(document.DecodeStream(stream).Span);
                    Assert.DoesNotContain(secret, decoded, StringComparison.Ordinal);
                    Assert.DoesNotContain(hex, decoded, StringComparison.OrdinalIgnoreCase);
                    streams++;
                    pending.Push(stream.Dictionary);
                    break;
                case CosDictionary dictionary:
                    foreach (KeyValuePair<CosName, CosObject> pair in dictionary)
                    {
                        pending.Push(pair.Value);
                    }

                    break;
                case CosArray array:
                    foreach (CosObject element in array)
                    {
                        pending.Push(element);
                    }

                    break;
            }
        }

        Assert.True(streams >= 2, "the content streams were read");
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out");
            await Task.Delay(5, Token);
        }
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private Fixture(DocumentSession session)
        {
            Session = session;
            Layer = new AnnotationLayer(session);
            Selection = new TextSelection(session);
            History = new EditHistory(session);
            Tools = new AnnotationTools(Layer, Selection, History);
            Redaction = new RedactionSession(Layer, Selection);
        }

        public DocumentSession Session { get; }

        public AnnotationLayer Layer { get; }

        public TextSelection Selection { get; }

        public EditHistory History { get; }

        public AnnotationTools Tools { get; }

        public RedactionSession Redaction { get; }

        public static DocumentSession OpenSession(byte[] file) =>
            DocumentSession.Open(file, new ViewerOptions().WithDocumentOptions(Fonts()).WithThreading(ViewerThreading.Cooperative));

        /// <summary>The bundled Standard 14 fonts and no system fonts, so a rendered page is the same on every platform.</summary>
        public static PdfOptions Fonts() => new PdfOptions().UseStandard14Fonts().UseSystemFontResolver(null);

        public static async Task<Fixture> OpenAsync(byte[] file)
        {
            var fixture = new Fixture(OpenSession(file));
            for (int i = 0; i < fixture.Session.PageCount; i++)
            {
                await fixture.Layer.ReadPageAsync(i, Token);
                await fixture.Selection.ReadPageAsync(i, Token);
            }

            return fixture;
        }

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }
}
