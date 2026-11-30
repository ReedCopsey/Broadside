using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Broadside.Annotations;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>The comments panel's thread view (#666) bound to a real <see cref="PdfView"/> on an STA thread: replies, review states and undo.</summary>
public sealed class CommentThreadViewTests
{
    [Fact]
    public void Selecting_a_note_opens_its_thread_where_a_state_a_reply_and_a_delete_go_through_the_layer() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Sample(), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        using var panel = new PdfAnnotationsPanel { Viewer = view, CommentAuthor = "Ann" };
        await panel.Sidebar!.Loading;
        for (int i = 0; i < 500 && panel.Sidebar.Annotations is not { IsComplete: true }; i++)
        {
            await PdfToolbarTests.SettleAsync(view);
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        // The reply is inside the note's thread, not listed of its own.
        Assert.Equal(1, panel.ThreadCount);
        Assert.Null(panel.OpenThread);
        Click(Find<Button>(panel, "annotation-item").Single());
        Assert.NotNull(panel.OpenThread);
        Assert.Equal(["Bob: Agreed"], Find<TextBlock>(panel, "comment-reply").Select(text => text.Text));

        Click(Find<Button>(panel, "comment-state-accepted").Single());
        Assert.Equal(PdfAnnotationStates.Accepted, panel.OpenThread!.ReviewState);

        Find<TextBox>(panel, "comment-reply-box").Single().Text = "Thanks";
        Click(Find<Button>(panel, "comment-reply-box-go").Single());
        Assert.Equal(["Ann: Thanks", "Bob: Agreed"], Find<TextBlock>(panel, "comment-reply").Select(text => text.Text).Order());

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

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static List<T> Find<T>(DependencyObject root, string automationId)
        where T : DependencyObject
    {
        var found = new List<T>();
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject element)
            {
                continue;
            }

            if (element is T match && AutomationProperties.GetAutomationId(element) == automationId)
            {
                found.Add(match);
            }

            found.AddRange(Find<T>(element, automationId));
        }

        return found;
    }
}
