using Broadside.Annotations;
using static Broadside.Viewer.WinUI.Tests.PdfToolbarTests;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>
/// The comments panel's model (#666) over this shell's controller: selecting a note in the panel opens its thread, and a review state
/// and a reply go through the view's annotation layer and its undo history. The thread view itself is the shared panel code, which
/// needs the platform; this project compiles the shell's platform-free sources only.
/// </summary>
public sealed class CommentThreadViewTests
{
    [Fact]
    public void Selecting_a_note_opens_its_thread_and_a_state_and_a_reply_undo_through_the_views_history() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Sample());
        var viewer = new ControllerViewer(shell);
        using var sidebar = new ViewerSidebar(viewer, SidebarPanels.Annotations);
        await sidebar.Loading;
        AnnotationList list = Assert.IsType<AnnotationList>(sidebar.Annotations);
        for (int i = 0; i < 500 && !list.IsComplete; i++)
        {
            await SettleAsync(shell, viewer);
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        AnnotationLayer layer = list.Layer;
        AnnotationListItem note = Assert.Single(list.Items, item => CommentThread.IsRoot(layer.GetAnnotation(item.Target)));
        sidebar.Reveal(note);
        Assert.Equal(note.Target, CommentThread.FindRoot(layer, layer.Selected!.Value));

        var editing = new CommentEditing(layer, "Ann");
        Assert.NotNull(editing.SetReviewState(note.Target, PdfAnnotationStates.Accepted));
        Assert.NotNull(editing.Reply(note.Target, "Thanks"));
        CommentThread thread = editing.Read(note.Target);
        Assert.Equal(["Agreed", "Thanks"], thread.Items.Skip(1).Select(item => item.Text));
        Assert.Equal([false, true], thread.Items.Skip(1).Select(item => item.IsMine));
        Assert.Equal(PdfAnnotationStates.Accepted, thread.ReviewState);

        Assert.True(layer.History!.Undo());
        Assert.True(layer.History.Undo());
        thread = editing.Read(note.Target);
        Assert.Equal(2, thread.Items.Count);
        Assert.Null(thread.ReviewState);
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
}
