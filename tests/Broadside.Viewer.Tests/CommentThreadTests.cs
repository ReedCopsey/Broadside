using System.Text;
using Broadside.Annotations;
using Broadside.Objects;

namespace Broadside.Viewer.Tests;

/// <summary>Comment threads and review states over the annotation layer (#666). ISO 32000-2 §12.5.6.2 to §12.5.6.4.</summary>
public sealed class CommentThreadTests
{
    private static readonly PdfRectangle Note = new(100, 700, 120, 720);
    private static readonly CosName Irt = new("IRT");
    private static readonly CosName Rt = new("RT");
    private static readonly CosName CreationDate = new("CreationDate");
    private static readonly CosName M = new("M");
    private static readonly CosName State = new("State");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Items_are_the_root_then_every_reply_under_it_by_creation_date_with_hidden_replies_off_the_layer()
    {
        byte[] file = Build(page =>
        {
            PdfTextAnnotation root = page.AddTextAnnotation(Note, "Root", new PdfAnnotationOptions().WithTitle("Ann"));
            PdfTextAnnotation later = page.AddReply(root, "Second", new PdfAnnotationOptions().WithTitle("Bob"));
            Date(later, CreationDate, "D:20260102000000Z");
            PdfTextAnnotation earlier = page.AddReply(root, "First", new PdfAnnotationOptions().WithTitle("Cy"));
            Date(earlier, CreationDate, "D:20260101000000Z");
            PdfTextAnnotation nested = page.AddReply(later, "Third");
            Date(nested, CreationDate, "D:20260103000000Z");

            // A reply that is shown on the page, as some writers leave them.
            PdfTextAnnotation shown = page.AddTextAnnotation(new PdfRectangle(300, 300, 320, 320), "Fourth");
            shown.Dictionary[Irt] = root.Reference!;
            Date(shown, CreationDate, "D:20260104000000Z");
        });
        await using DocumentSession session = Open(file);
        AnnotationLayer layer = await LoadAsync(session);

        // The hidden replies are not on the layer: the root and the shown reply are.
        Assert.Equal(2, layer.GetCount(0));
        var root = new AnnotationTarget(0, 0);
        CommentThread thread = CommentThread.Read(layer, root, author: "Bob");

        Assert.Equal(root, thread.Root);
        Assert.Equal(["Root", "First", "Second", "Third", "Fourth"], thread.Items.Select(item => item.Text));
        Assert.Equal(["Ann", "Cy", "Bob", null, null], thread.Items.Select(item => item.Author));
        Assert.Equal([false, false, true, false, false], thread.Items.Select(item => item.IsMine));
        Assert.Equal(root, thread.Items[0].Target);
        Assert.Null(thread.Items[1].Target);
        Assert.Equal(new AnnotationTarget(0, 1), thread.Items[4].Target);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), thread.Items[1].Created!.Value.Value);
        Assert.Null(thread.ReviewState);
        Assert.Empty(thread.StatesByAuthor);

        Assert.True(CommentThread.IsRoot(layer.GetAnnotation(root)));
        Assert.False(CommentThread.IsRoot(layer.GetAnnotation(new AnnotationTarget(0, 1))));
        Assert.Equal(root, CommentThread.FindRoot(layer, new AnnotationTarget(0, 1)));
        Assert.Equal(root, CommentThread.FindRoot(layer, root));
    }

    [Fact]
    public async Task A_group_member_is_merged_into_its_parent_not_an_item()
    {
        byte[] file = Build(page =>
        {
            PdfTextAnnotation root = page.AddTextAnnotation(Note, "Root");
            PdfSquareAnnotation member = page.AddSquareAnnotation(new PdfRectangle(200, 200, 260, 260));
            member.Dictionary[Irt] = root.Reference!;
            member.Dictionary[Rt] = new CosName("Group");
            page.AddReply(root, "Reply");
        });
        await using DocumentSession session = Open(file);
        AnnotationLayer layer = await LoadAsync(session);

        CommentThread thread = CommentThread.Read(layer, new AnnotationTarget(0, 0));

        Assert.Equal(["Root", "Reply"], thread.Items.Select(item => item.Text));
        Assert.False(CommentThread.IsRoot(layer.GetAnnotation(new AnnotationTarget(0, 1))));
    }

    [Fact]
    public async Task States_are_split_out_and_the_latest_review_state_of_each_author_wins()
    {
        byte[] file = Build(page =>
        {
            PdfTextAnnotation root = page.AddTextAnnotation(Note, "Root");
            Date(page.AddState(root, PdfAnnotationStateModel.Review, PdfAnnotationStates.Accepted, new PdfAnnotationOptions().WithTitle("Ann")), M, "D:20260101000000Z");
            Date(page.AddState(root, PdfAnnotationStateModel.Review, PdfAnnotationStates.Rejected, new PdfAnnotationOptions().WithTitle("Bob")), M, "D:20260102000000Z");
            Date(page.AddState(root, PdfAnnotationStateModel.Review, PdfAnnotationStates.Completed, new PdfAnnotationOptions().WithTitle("Ann")), M, "D:20260103000000Z");
            Date(page.AddState(root, PdfAnnotationStateModel.Marked, PdfAnnotationStates.Marked, new PdfAnnotationOptions().WithTitle("Bob")), M, "D:20260104000000Z");

            // A State without its required StateModel reads as the Marked model: it is no review state, and no reply.
            PdfTextAnnotation bare = page.AddReply(root, "Rejected?");
            bare.Dictionary[State] = new CosString(Encoding.ASCII.GetBytes("Rejected"));
            Date(bare, M, "D:20260105000000Z");
        });
        await using DocumentSession session = Open(file);
        AnnotationLayer layer = await LoadAsync(session);

        CommentThread thread = CommentThread.Read(layer, new AnnotationTarget(0, 0));

        Assert.Equal(["Root"], thread.Items.Select(item => item.Text));
        Assert.Equal(PdfAnnotationStates.Completed, thread.ReviewState);
        Assert.Equal(2, thread.StatesByAuthor.Count);
        Assert.Equal(PdfAnnotationStates.Completed, thread.StatesByAuthor["Ann"]);
        Assert.Equal(PdfAnnotationStates.Rejected, thread.StatesByAuthor["Bob"]);
    }

    [Fact]
    public async Task An_IRT_cycle_and_a_reply_on_another_page_show_flat_with_the_readers_diagnostics()
    {
        byte[] file = Build(
            page =>
            {
                PdfTextAnnotation a = page.AddTextAnnotation(Note, "A");
                PdfTextAnnotation b = page.AddTextAnnotation(new PdfRectangle(200, 700, 220, 720), "B");
                a.Dictionary[Irt] = b.Reference!;
                b.Dictionary[Irt] = a.Reference!;
            },
            (first, second) =>
            {
                PdfTextAnnotation elsewhere = second.AddTextAnnotation(Note, "Elsewhere");
                elsewhere.Dictionary[Irt] = first.Annotations[0].Reference!;
            });
        await using DocumentSession session = Open(file);
        AnnotationLayer layer = await LoadAsync(session);

        Assert.True(CommentThread.IsRoot(layer.GetAnnotation(new AnnotationTarget(0, 0))));
        Assert.True(CommentThread.IsRoot(layer.GetAnnotation(new AnnotationTarget(0, 1))));
        Assert.Equal(["A"], CommentThread.Read(layer, new AnnotationTarget(0, 0)).Items.Select(item => item.Text));
        Assert.Equal(["B"], CommentThread.Read(layer, new AnnotationTarget(0, 1)).Items.Select(item => item.Text));

        Assert.True(CommentThread.IsRoot(layer.GetAnnotation(new AnnotationTarget(1, 0))));
        Assert.Equal(["Elsewhere"], CommentThread.Read(layer, new AnnotationTarget(1, 0)).Items.Select(item => item.Text));
        Assert.Contains(session.Document.Diagnostics, d => d.Code == "InReplyToOtherPage");
    }

    [Fact]
    public async Task Rich_text_without_contents_reads_as_plain_text()
    {
        byte[] file = Build(page =>
        {
            PdfTextAnnotation root = page.AddTextAnnotation(Note, "Root");
            PdfTextAnnotation reply = page.AddReply(root, "x");
            reply.Contents = null;
            reply.Dictionary[new CosName("RC")] = new CosString(Encoding.ASCII.GetBytes("<body xmlns=\"http://www.w3.org/1999/xhtml\"><p>Fish &amp; chips</p></body>"));
        });
        await using DocumentSession session = Open(file);
        AnnotationLayer layer = await LoadAsync(session);

        CommentItem reply = CommentThread.Read(layer, new AnnotationTarget(0, 0)).Items[1];

        Assert.Equal("Fish & chips", reply.Text);
        Assert.StartsWith("<body", reply.RichText, StringComparison.Ordinal);
    }

    private static void Date(PdfAnnotation annotation, CosName key, string date) =>
        annotation.Dictionary[key] = new CosString(Encoding.ASCII.GetBytes(date));

    internal static byte[] Build(Action<PdfPage> first, Action<PdfPage, PdfPage>? second = null)
    {
        using PdfDocument document = PdfDocument.Create();
        first(document.Pages[0]);
        if (second is not null)
        {
            second(document.Pages[0], document.Pages.Add(new PdfRectangle(0, 0, 612, 792)));
        }

        using var output = new MemoryStream();
        document.Save(output);
        return output.ToArray();
    }

    internal static DocumentSession Open(byte[] file) =>
        DocumentSession.Open(file, new ViewerOptions().WithThreading(ViewerThreading.Cooperative));

    internal static async Task<AnnotationLayer> LoadAsync(DocumentSession session)
    {
        var layer = new AnnotationLayer(session) { History = new EditHistory(session) };
        for (int page = 0; page < session.PageCount; page++)
        {
            await layer.ReadPageAsync(page, Token);
        }

        return layer;
    }
}
