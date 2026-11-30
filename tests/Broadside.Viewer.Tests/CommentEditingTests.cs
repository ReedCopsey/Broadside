using System.Text;
using Broadside.Annotations;
using Broadside.Objects;

namespace Broadside.Viewer.Tests;

/// <summary>Replying, setting review states, editing and deleting comments through the layer, with undo (#666).</summary>
public sealed class CommentEditingTests
{
    private static readonly PdfRectangle Note = new(100, 700, 120, 720);
    private static readonly AnnotationTarget Root = new(0, 0);

    [Fact]
    public async Task A_reply_is_written_with_the_author_and_undone_and_redone_as_one_step()
    {
        await using DocumentSession session = CommentThreadTests.Open(CommentThreadTests.Build(page => page.AddTextAnnotation(Note, "Root")));
        AnnotationLayer layer = await CommentThreadTests.LoadAsync(session);
        var editing = new CommentEditing(layer, author: "Ann");
        int changes = 0;
        layer.Changed += (_, _) => changes++;

        PdfTextAnnotation? reply = editing.Reply(Root, "Looks good");

        Assert.NotNull(reply);
        Assert.Equal("Ann", reply.Title);
        Assert.True(changes > 0);
        CommentThread thread = editing.Read(Root);
        Assert.Equal(["Root", "Looks good"], thread.Items.Select(item => item.Text));
        Assert.True(thread.Items[1].IsMine);
        Assert.Equal("Reply", layer.History!.UndoName);

        Assert.True(layer.History.Undo());
        Assert.Equal(["Root"], editing.Read(Root).Items.Select(item => item.Text));
        Assert.True(layer.History.Redo());
        Assert.Equal(["Root", "Looks good"], editing.Read(Root).Items.Select(item => item.Text));
    }

    [Fact]
    public async Task A_review_state_sets_the_threads_state_and_undo_clears_it()
    {
        await using DocumentSession session = CommentThreadTests.Open(CommentThreadTests.Build(page => page.AddTextAnnotation(Note, "Root")));
        AnnotationLayer layer = await CommentThreadTests.LoadAsync(session);
        var editing = new CommentEditing(layer, author: "Bob");

        PdfTextAnnotation? state = editing.SetReviewState(Root, PdfAnnotationStates.Accepted);

        Assert.NotNull(state);
        Assert.Equal(("Accepted", "Review", "Bob"), (state.State, state.StateModel, state.Title));
        CommentThread thread = editing.Read(Root);
        Assert.Equal(PdfAnnotationStates.Accepted, thread.ReviewState);
        Assert.Equal(PdfAnnotationStates.Accepted, thread.StatesByAuthor["Bob"]);
        Assert.Single(thread.Items);

        // A later state of the same author replaces it in the thread; a mark is of the other model.
        editing.SetReviewState(Root, PdfAnnotationStates.Completed);
        Assert.NotNull(editing.SetReviewState(Root, PdfAnnotationStates.Marked));
        Assert.Equal(PdfAnnotationStates.Completed, editing.Read(Root).ReviewState);

        Assert.True(layer.History!.Undo());
        Assert.True(layer.History.Undo());
        Assert.Equal(PdfAnnotationStates.Accepted, editing.Read(Root).ReviewState);
        Assert.True(layer.History.Undo());
        Assert.Null(editing.Read(Root).ReviewState);

        Assert.Throws<ArgumentException>(() => editing.SetReviewState(Root, "Approved"));
    }

    [Fact]
    public async Task Editing_text_sets_contents_and_the_date_and_drops_rich_text_and_undo_restores_them()
    {
        byte[] file = CommentThreadTests.Build(page =>
        {
            PdfTextAnnotation root = page.AddTextAnnotation(Note, "Root");
            PdfTextAnnotation reply = page.AddReply(root, "Old");
            reply.Dictionary[new CosName("RC")] = new CosString(Encoding.ASCII.GetBytes("<body><p>Old</p></body>"));
            reply.Dictionary[new CosName("M")] = new CosString(Encoding.ASCII.GetBytes("D:20200101000000Z"));
        });
        await using DocumentSession session = CommentThreadTests.Open(file);
        AnnotationLayer layer = await CommentThreadTests.LoadAsync(session);
        var editing = new CommentEditing(layer);
        CommentItem reply = editing.Read(Root).Items[1];

        Assert.True(editing.EditText(reply, "New"));

        var annotation = (PdfMarkupAnnotation)reply.Annotation;
        Assert.Equal("New", annotation.Contents);
        Assert.Null(annotation.RichText);
        Assert.True(annotation.Modified!.Value.Value > new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal("New", editing.Read(Root).Items[1].Text);
        Assert.Equal("Edit comment", layer.History!.UndoName);

        Assert.True(layer.History.Undo());
        Assert.Equal("Old", annotation.Contents);
        Assert.Equal("<body><p>Old</p></body>", annotation.RichText);
        Assert.Equal("D:20200101000000Z", annotation.ModifiedText);
    }

    [Fact]
    public async Task Deleting_a_reply_removes_it_and_its_replies_but_a_root_or_a_locked_comment_is_refused()
    {
        byte[] file = CommentThreadTests.Build(page =>
        {
            PdfTextAnnotation root = page.AddTextAnnotation(Note, "Root");
            PdfTextAnnotation reply = page.AddReply(root, "Reply");
            page.AddReply(reply, "Nested");
            PdfTextAnnotation locked = page.AddReply(root, "Locked");
            locked.Flags |= PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents;
        });
        await using DocumentSession session = CommentThreadTests.Open(file);
        AnnotationLayer layer = await CommentThreadTests.LoadAsync(session);
        var editing = new CommentEditing(layer);
        CommentThread thread = editing.Read(Root);
        Assert.Equal(["Root", "Reply", "Nested", "Locked"], thread.Items.Select(item => item.Text));

        Assert.False(editing.Delete(thread.Items[0]));
        Assert.False(editing.Delete(thread.Items[3]));
        Assert.False(editing.EditText(thread.Items[3], "Changed"));
        Assert.True(editing.Delete(thread.Items[1]));
        Assert.Equal(["Root", "Locked"], editing.Read(Root).Items.Select(item => item.Text));
        Assert.False(editing.Delete(thread.Items[1])); // already gone

        Assert.True(layer.History!.Undo());
        Assert.Equal(4, editing.Read(Root).Items.Count);

        // Deleting the root through the layer removes the whole thread.
        Assert.True(layer.Remove(Root));
        Assert.Empty(session.Document.Pages[0].Annotations);
    }

    [Fact]
    public async Task A_link_takes_no_reply_or_state()
    {
        await using DocumentSession session = CommentThreadTests.Open(CommentThreadTests.Build(page => page.AddLinkAnnotation(Note, new Uri("https://example.com/"))));
        AnnotationLayer layer = await CommentThreadTests.LoadAsync(session);
        var editing = new CommentEditing(layer, "Ann");

        Assert.Null(editing.Reply(Root, "Reply"));
        Assert.Null(editing.SetReviewState(Root, PdfAnnotationStates.Accepted));
        Assert.Single(editing.Read(Root).Items);
        Assert.False(layer.History!.CanUndo);
    }
}
