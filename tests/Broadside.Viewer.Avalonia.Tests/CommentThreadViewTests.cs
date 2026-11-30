using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Broadside.Annotations;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The comments panel's thread view (#666) bound to a real <see cref="PdfView"/>: replies, review states and undo.</summary>
public sealed class CommentThreadViewTests
{
    [Fact]
    public Task Selecting_a_note_opens_its_thread_where_a_state_a_reply_and_a_delete_go_through_the_layer() => Ui.RunAsync(async () =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-comments-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, Sample(), TestContext.Current.CancellationToken);
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            using var panel = new PdfAnnotationsPanel { Viewer = viewer.Viewer, CommentAuthor = "Ann" };
            await panel.Sidebar!.Loading;
            for (int i = 0; i < 500 && panel.Sidebar.Annotations is not { IsComplete: true }; i++)
            {
                await viewer.SettleAsync();
                await Task.Delay(5, TestContext.Current.CancellationToken);
            }

            // The reply and the state are inside the note's thread, not listed of their own.
            Assert.Equal(1, panel.ThreadCount);
            Assert.Null(panel.OpenThread);
            Click(Find<Button>(panel, "annotation-item").Single());
            Assert.NotNull(panel.OpenThread);
            Assert.Equal(["Bob: Agreed"], Find<TextBlock>(panel, "comment-reply").Select(text => text.Text));
            Assert.Empty(Find<Button>(panel, "comment-delete")); // Bob's, not Ann's

            Click(Find<Button>(panel, "comment-state-accepted").Single());
            Assert.Equal(PdfAnnotationStates.Accepted, panel.OpenThread!.ReviewState);
            Assert.EndsWith("[Accepted]", AutomationProperties.GetName(Find<Button>(panel, "annotation-item").Single()), StringComparison.Ordinal);

            Find<TextBox>(panel, "comment-reply-box").Single().Text = "Thanks";
            Click(Find<Button>(panel, "comment-reply-box-go").Single());
            Assert.Equal(["Bob: Agreed", "Ann: Thanks"], Find<TextBlock>(panel, "comment-reply").Select(text => text.Text));

            Click(Find<Button>(panel, "comment-delete").Single());
            Assert.Equal(2, panel.OpenThread!.Items.Count);

            EditHistory history = viewer.Viewer.Annotations!.History!;
            Assert.True(history.Undo());
            Assert.Equal(3, panel.OpenThread!.Items.Count);
            Assert.True(history.Undo());
            Assert.True(history.Undo());
            Assert.Null(panel.OpenThread!.ReviewState);
        }
        finally
        {
            File.Delete(path);
        }
    });

    /// <summary>One page: a note by Carol with a hidden reply by Bob.</summary>
    internal static byte[] Sample()
    {
        using PdfDocument document = PdfDocument.Create();
        PdfPage page = document.Pages[0];
        PdfTextAnnotation note = page.AddTextAnnotation(new PdfRectangle(100, 700, 120, 720), "Check this clause", new PdfAnnotationOptions().WithTitle("Carol"));
        page.AddReply(note, "Agreed", new PdfAnnotationOptions().WithTitle("Bob"));
        using var output = new MemoryStream();
        document.Save(output);
        return output.ToArray();
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static List<T> Find<T>(ILogical root, string automationId)
        where T : Control =>
        root.GetLogicalDescendants().OfType<T>().Where(control => AutomationProperties.GetAutomationId(control) == automationId).ToList();
}
