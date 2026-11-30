using Broadside.Annotations;
using Broadside.TestSupport;
using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>The annotations panel's thread view (#666) bound to a real <see cref="PdfView"/> without a platform: replies, review states and undo.</summary>
[Collection(HeavyTestCollection.Name)] // installs a process-wide dispatcher for its view: nothing runs beside it
public sealed class CommentThreadViewTests
{
    [Fact]
    public void Selecting_a_note_opens_its_thread_where_a_state_a_reply_and_a_delete_go_through_the_layer() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Sample(), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        var panel = new PdfAnnotationsPanel { Viewer = view, CommentAuthor = "Ann" };
        for (int i = 0; i < 500 && panel.ThreadCount == 0; i++)
        {
            await PdfToolbarTests.SettleAsync(view);
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        // The reply is inside the note's thread, not listed of its own.
        Assert.Equal(1, panel.ThreadCount);
        Assert.Null(panel.OpenThread);
        Click(Find<Button>(panel, "annotation-item").Single());
        Assert.NotNull(panel.OpenThread);
        Assert.Equal(["Bob: Agreed"], Find<Label>(panel, "comment-reply").Select(label => label.Text));

        Click(Find<Button>(panel, "comment-state-accepted").Single());
        Assert.Equal(PdfAnnotationStates.Accepted, panel.OpenThread!.ReviewState);
        Assert.EndsWith("[Accepted]", Find<Button>(panel, "annotation-item").Single().Text, StringComparison.Ordinal);

        Find<Entry>(panel, "comment-reply-box").Single().Text = "Thanks";
        Click(Find<Button>(panel, "comment-reply-box-go").Single());
        // The test clock dates Ann's reply; the order follows the creation dates.
        Assert.Equal(["Ann: Thanks", "Bob: Agreed"], Find<Label>(panel, "comment-reply").Select(label => label.Text).Order());

        Click(Find<Button>(panel, "comment-delete").Single());
        Assert.Equal(2, panel.OpenThread!.Items.Count);

        EditHistory history = view.Annotations!.History!;
        Assert.True(history.Undo());
        Assert.Equal(3, panel.OpenThread!.Items.Count);
        Assert.True(history.Undo());
        Assert.True(history.Undo());
        Assert.Null(panel.OpenThread!.ReviewState);
    });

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

    private static void Click(Button button) => ((IButtonController)button).SendClicked();

    private static List<T> Find<T>(Element root, string automationId)
        where T : Element =>
        [.. ((Microsoft.Maui.IVisualTreeElement)root).GetVisualTreeDescendants().OfType<T>().Where(element => element.AutomationId == automationId)];
}
