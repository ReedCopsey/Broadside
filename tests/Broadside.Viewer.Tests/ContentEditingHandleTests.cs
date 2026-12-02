using System.Security.Cryptography.X509Certificates;
using System.Text;
using Broadside.Diagnostics;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Signatures;
using Broadside.TestSupport;
using Fixture = Broadside.Viewer.Tests.ContentEditingTests.Fixture;

namespace Broadside.Viewer.Tests;

/// <summary>
/// The content-editing mode's follow-ups (#807): resize handles on the selected image or path, the warning before the first change
/// to a signed document, the reader's repairs reported once per page, and a tagged image's structure removed with it
/// (ISO 32000-2 §7.5, §8.3.4, §12.8.1, §14.6, §14.7.5).
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class ContentEditingHandleTests
{
    private static readonly PdfRectangle ImageArea = ContentEditingSamples.ImageArea;
    private static readonly Viewport View = new(0, 0, 612, 792, 1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_selected_image_shows_eight_handles_and_dragging_one_resizes_it_in_one_undoable_step()
    {
        await using Fixture f = await Fixture.OpenAsync(ContentEditingSamples.Page());
        PageLayout layout = await PageLayout.CreateAsync(f.Session, cancellationToken: Token);
        f.Editing.IsEditing = true;
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 350, 625)));
        ContentItem image = f.Editing.Selected!;
        Assert.True(image.CanResize);

        // Eight squares centered on the corners and the middles of the sides, counterclockwise from the bottom-left corner.
        Span<LayoutRectangle> handles = stackalloc LayoutRectangle[ContentEditing.HandleCount];
        Assert.Equal(8, f.Editing.GetHandles(image, layout, View, handles));
        PathPoint bottomLeft = layout.PageToViewport(View, 0, ImageArea.Left, ImageArea.Bottom);
        Assert.Equal(bottomLeft.X - (ContentEditing.HandleSize / 2), handles[0].X, 6);
        Assert.Equal(bottomLeft.Y - (ContentEditing.HandleSize / 2), handles[0].Y, 6);
        Assert.Equal(ContentEditing.HandleSize, handles[0].Width);

        // The top-right handle dragged out by (50, 25): the overlay follows, and the release resizes the image.
        Assert.True(f.Editing.PointerDown(new PagePoint(0, ImageArea.Right, ImageArea.Top)));
        Assert.Same(image, f.Editing.Selected);
        Assert.True(f.Editing.PointerMove(new PagePoint(0, ImageArea.Right + 50, ImageArea.Top + 25)));
        Assert.True(f.Editing.IsResizing);
        Assert.False(f.Editing.IsDragging);
        LayoutRectangle preview = f.Editing.GetScreenRectangle(image, layout, View);
        Assert.Equal(layout.PageToViewport(View, 0, new PdfRectangle(300, 600, 450, 675)), preview);
        Assert.True(f.Editing.PointerUp(new PagePoint(0, ImageArea.Right + 50, ImageArea.Top + 25)));
        Assert.False(f.Editing.IsResizing);
        AssertNear(new PdfRectangle(300, 600, 450, 675), Single(f, ContentItemKind.Image).Bounds);
        Assert.Equal(ContentItemKind.Image, f.Editing.Selected!.Kind);
        Assert.Equal("Resize image", f.History.UndoName);
        Assert.True(f.History.Undo());
        AssertNear(ImageArea, Single(f, ContentItemKind.Image).Bounds);
    }

    [Fact]
    public async Task A_side_handle_moves_one_side_a_corner_keeps_the_aspect_ratio_while_constrained_and_a_side_never_crosses_the_other()
    {
        await using Fixture f = await Fixture.OpenAsync(ContentEditingSamples.Page());
        f.Editing.IsEditing = true;
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 350, 625)));

        // The left side's handle, dragged right past the right side, stops a point short of it.
        Assert.True(f.Editing.PointerDown(new PagePoint(0, ImageArea.Left, 625)));
        Assert.True(f.Editing.PointerUp(new PagePoint(0, 500, 640)));
        AssertNear(new PdfRectangle(399, 600, 400, 650), Single(f, ContentItemKind.Image).Bounds);
        Assert.True(f.History.Undo());

        // The bottom-left corner with Constrain: the larger of the two scales wins, the top-right corner stays.
        f.Editing.Constrain = true;
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 350, 625)));
        Assert.True(f.Editing.PointerDown(new PagePoint(0, ImageArea.Left, ImageArea.Bottom)));
        Assert.True(f.Editing.PointerUp(new PagePoint(0, 250, 590)));
        AssertNear(new PdfRectangle(250, 575, 400, 650), Single(f, ContentItemKind.Image).Bounds);
    }

    [Fact]
    public async Task Text_blocks_and_locked_forms_have_no_handles_and_a_press_off_the_handles_still_drags()
    {
        await using Fixture f = await Fixture.OpenAsync(ContentEditingSamples.Page());
        PageLayout layout = await PageLayout.CreateAsync(f.Session, cancellationToken: Token);
        f.Editing.IsEditing = true;
        Span<LayoutRectangle> handles = stackalloc LayoutRectangle[ContentEditing.HandleCount];
        ContentItem text = Assert.Single(f.Items, item => item.Kind == ContentItemKind.TextBlock && item.Text!.StartsWith("Footer", StringComparison.Ordinal));
        ContentItem form = Assert.Single(f.Items, item => item.Kind == ContentItemKind.Form);
        Assert.False(text.CanResize);
        Assert.False(form.CanResize);
        Assert.Equal(0, f.Editing.GetHandles(text, layout, View, handles));
        Assert.Equal(0, f.Editing.GetHandles(form, layout, View, handles));
        Assert.True(Single(f, ContentItemKind.Path).CanResize);

        // A handle's reach is HandleSize viewport pixels at the zoom: at zoom 4 a press 3 points off the corner is a drag.
        f.Editing.Zoom = 4;
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 350, 625)));
        Assert.True(f.Editing.PointerDown(new PagePoint(0, ImageArea.Right - 3, ImageArea.Top - 3)));
        Assert.True(f.Editing.PointerMove(new PagePoint(0, ImageArea.Right + 7, ImageArea.Top + 7)));
        Assert.True(f.Editing.IsDragging);
        Assert.False(f.Editing.IsResizing);
        f.Editing.PointerCancel();
    }

    [Fact]
    public async Task Handles_allocate_nothing()
    {
        await using Fixture f = await Fixture.OpenAsync(ContentEditingSamples.Page());
        PageLayout layout = await PageLayout.CreateAsync(f.Session, cancellationToken: Token);
        f.Editing.IsEditing = true;
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 350, 625)));
        ContentItem image = f.Editing.Selected!;
        Assert.True(f.Editing.PointerDown(new PagePoint(0, ImageArea.Right, ImageArea.Top)));
        var handles = new LayoutRectangle[ContentEditing.HandleCount];
        _ = f.Editing.PointerMove(new PagePoint(0, 410, 660));
        _ = f.Editing.GetHandles(image, layout, View, handles);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = f.Editing.PointerMove(new PagePoint(0, 410 + (i % 5), 660));
            _ = f.Editing.GetHandles(image, layout, View, handles);
            _ = f.Editing.GetScreenRectangle(image, layout, View);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public async Task The_first_change_to_a_signed_document_waits_for_the_warning_and_is_made_when_it_is_confirmed()
    {
        await using Fixture f = await Fixture.OpenAsync(SignedSample());
        f.Editing.IsEditing = true;
        Assert.True(f.Editing.IsSigned);
        var asked = new List<SignedDocumentEditingEventArgs>();
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Editing.SignedDocumentEditing += (_, e) =>
        {
            asked.Add(e);
            e.PendingConfirmation = answer.Task;
        };

        // The move is held while the warning is open; a second change is refused without asking again.
        ContentItem image = Single(f, ContentItemKind.Image);
        Assert.False(f.Editing.Move(image, 20, 0));
        SignedDocumentEditingEventArgs warning = Assert.Single(asked);
        Assert.Equal("Edit a signed document?", warning.Title);
        Assert.Contains("invalidates the signatures", warning.Message, StringComparison.Ordinal);
        Assert.Equal("Edit anyway", warning.ConfirmText);
        Assert.False(f.Editing.Delete(Single(f, ContentItemKind.Path)));
        Assert.Single(asked);
        AssertNear(ImageArea, Single(f, ContentItemKind.Image).Bounds);

        // Confirmed: the held move is made, and later changes do not ask.
        answer.SetResult(true);
        await WaitAsync(() => Single(f, ContentItemKind.Image).Bounds.Left > ImageArea.Left + 1);
        AssertNear(new PdfRectangle(ImageArea.Left + 20, ImageArea.Bottom, ImageArea.Right + 20, ImageArea.Top), Single(f, ContentItemKind.Image).Bounds);
        Assert.True(f.Editing.Delete(Single(f, ContentItemKind.Path)));
        Assert.Single(asked);
    }

    [Fact]
    public async Task A_canceled_or_declined_warning_leaves_a_signed_document_unchanged_and_asks_again()
    {
        await using Fixture f = await Fixture.OpenAsync(SignedSample());
        f.Editing.IsEditing = true;
        int asked = 0;
        bool cancel = true;
        f.Editing.SignedDocumentEditing += (_, e) =>
        {
            asked++;
            if (cancel)
            {
                e.Cancel = true;
            }
            else
            {
                e.PendingConfirmation = Task.FromResult(false);
            }
        };

        Assert.False(f.Editing.Move(Single(f, ContentItemKind.Image), 20, 0));
        cancel = false;
        Assert.False(f.Editing.Move(Single(f, ContentItemKind.Image), 20, 0));
        Assert.Equal(2, asked);
        AssertNear(ImageArea, Single(f, ContentItemKind.Image).Bounds);
    }

    [Fact]
    public async Task The_readers_repairs_of_a_page_are_reported_once_when_the_mode_starts_on_it()
    {
        await using Fixture f = await Fixture.OpenAsync(RepairedSample());
        var reports = new List<ContentRepairsEventArgs>();
        f.Editing.RepairsFound += (_, e) => reports.Add(e);
        Assert.Empty(reports); // read before the mode is on: nothing is reported yet

        f.Editing.IsEditing = true;
        ContentRepairsEventArgs report = Assert.Single(reports);
        Assert.Equal(0, report.PageIndex);
        Assert.Contains(report.Diagnostics, diagnostic => new CosReference(4, 0).Equals(diagnostic.ObjectReference));
        Assert.All(report.Diagnostics, diagnostic => Assert.NotEqual(DiagnosticSeverity.Information, diagnostic.Severity));
        Assert.Contains("repaired", f.Editing.Notice, StringComparison.Ordinal);

        // Once per page: pressing on it again, or leaving and entering the mode, reports nothing more; the sound page reports nothing.
        Assert.True(f.Editing.PointerDown(new PagePoint(0, 5, 5)));
        f.Editing.IsEditing = false;
        f.Editing.IsEditing = true;
        Assert.True(f.Editing.PointerDown(new PagePoint(1, 5, 5)));
        await f.Editing.ReadPageAsync(1, Token);
        Assert.Single(reports);
    }

    [Fact]
    public async Task Deleting_a_tagged_image_removes_its_marked_content_its_structure_reference_and_its_empty_Figure()
    {
        await using Fixture f = await Fixture.OpenAsync(TaggedSample());
        Assert.Equal(["Document", "Figure", "P"], ElementTypes(f));
        ContentItem image = Single(f, ContentItemKind.Image);

        Assert.True(f.Editing.Delete(image));

        string content = Content(f);
        Assert.DoesNotContain("Figure", content, StringComparison.Ordinal);
        Assert.DoesNotContain("Do", content, StringComparison.Ordinal);
        Assert.Contains("/P <</MCID 1>> BDC", content, StringComparison.Ordinal);
        Assert.Equal(["Document", "P"], ElementTypes(f));
        Assert.DoesNotContain(f.Items, item => item.Kind == ContentItemKind.Image);

        // One step: undo puts back the image and its Figure.
        Assert.True(f.History.Undo());
        Assert.Contains("/Im0 Do", Content(f), StringComparison.Ordinal);
        Assert.Equal(["Document", "Figure", "P"], ElementTypes(f));
    }

    /// <summary>The content-editing sample with a signature on its second page.</summary>
    private static byte[] SignedSample()
    {
        using X509Certificate2 certificate = SigningFlowTests.SelfSigned("CN=Broadside content editor");
        using PdfDocument document = PdfDocument.Open(ContentEditingSamples.Page());
        document.CreateAcroForm().AddSignatureField("approval", document.Pages[1], new PdfRectangle(72, 72, 272, 132));
        using var output = new MemoryStream();
        document.Sign(output, new PdfCertificateSigner(certificate), new PdfSignatureOptions().WithFieldName("approval"));
        return output.ToArray();
    }

    /// <summary>Two pages; the first page's content stream (object 4) declares a wrong <c>Length</c>, which the reader repairs.</summary>
    private static byte[] RepairedSample() => ContentSamples.File(
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R >>",
        "<< /Length 3 >>\nstream\n0 0 1 rg 72 400 50 30 re f\nendstream",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 6 0 R >>",
        ContentSamples.Stream("0 0 1 rg 72 400 50 30 re f"),
    ]);

    /// <summary>A tagged page: a <c>Figure</c> (MCID 0) holding only an image, then a <c>P</c> (MCID 1) holding a rectangle.</summary>
    private static byte[] TaggedSample() => ContentSamples.File(
    [
        "<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /StructTreeRoot 6 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R /StructParents 0 >>",
        ContentSamples.Stream("/Figure <</MCID 0>> BDC q 100 0 0 100 72 600 cm /Im0 Do Q EMC /P <</MCID 1>> BDC 0 0 10 10 re f EMC"),
        ContentSamples.Stream("QZX", "/Type /XObject /Subtype /Image /Width 3 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8"),
        "<< /Type /StructTreeRoot /K [7 0 R] /ParentTree << /Nums [0 [8 0 R 9 0 R]] >> >>",
        "<< /Type /StructElem /S /Document /P 6 0 R /K [8 0 R 9 0 R] >>",
        "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K 0 /Alt (A logo) >>",
        "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K 1 >>",
    ]);

    private static List<string> ElementTypes(Fixture f) =>
        [.. f.Session.Document.StructureTree!.Elements.Select(static element => element.StructureType?.Value ?? "?")];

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

        return Encoding.Latin1.GetString([.. bytes]);
    }

    private static ContentItem Single(Fixture f, ContentItemKind kind) => Assert.Single(f.Items, item => item.Kind == kind);

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(condition());
    }

    private static void AssertNear(PdfRectangle expected, PdfRectangle actual)
    {
        Assert.Equal(expected.Left, actual.Left, 3);
        Assert.Equal(expected.Bottom, actual.Bottom, 3);
        Assert.Equal(expected.Right, actual.Right, 3);
        Assert.Equal(expected.Top, actual.Top, 3);
    }
}
