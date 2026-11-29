using Broadside.Security;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <content>Saving, the modified state and the password prompt (issue #664).</content>
public sealed partial class DocumentSessionTests
{
    private const string Locked = "encrypted-user-password.pdf";

    // The corpus file's user password (tests/Corpus/README.md): a test value of the fixture.
    private const string LockedPassword = "pässwort";

    [Fact]
    public async Task The_prompt_is_asked_when_a_password_is_required_and_its_answer_opens_the_document()
    {
        var prompt = new ScriptedPrompt(LockedPassword);
        await using DocumentSession session = await DocumentSession.OpenAsync(Corpus.Path(Locked), new ViewerOptions().UsePasswordPrompt(prompt), Token);

        Assert.Equal(1, session.PageCount);
        Assert.Equal([(Locked, PdfPasswordFailure.Required, 1)], prompt.Calls);
    }

    [Fact]
    public async Task A_wrong_answer_is_asked_again_as_incorrect()
    {
        var prompt = new ScriptedPrompt("not-it", LockedPassword);
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes(Locked), new ViewerOptions().UsePasswordPrompt(prompt));

        Assert.Equal(1, session.PageCount);
        Assert.Equal([(null, PdfPasswordFailure.Required, 1), (null, PdfPasswordFailure.Incorrect, 2)], prompt.Calls);
    }

    [Fact]
    public async Task Canceling_the_prompt_fails_the_open_as_it_fails_without_one()
    {
        var prompt = new ScriptedPrompt([null]);
        using var stream = new MemoryStream(Corpus.Bytes(Locked));

        PdfPasswordException failure = await Assert.ThrowsAsync<PdfPasswordException>(() =>
            DocumentSession.OpenAsync(stream, new ViewerOptions().UsePasswordPrompt(prompt), Token));

        Assert.Equal(PdfPasswordFailure.Required, failure.Failure);
        Assert.Single(prompt.Calls);
    }

    [Fact]
    public async Task The_prompt_is_asked_at_most_the_attempt_limit()
    {
        var prompt = new ScriptedPrompt("one", "two", "three");
        var options = new ViewerOptions().UsePasswordPrompt(prompt).WithMaxPasswordAttempts(2);

        PdfPasswordException failure = await Assert.ThrowsAsync<PdfPasswordException>(() => DocumentSession.OpenAsync(Corpus.Path(Locked), options, Token));

        Assert.Equal(PdfPasswordFailure.Incorrect, failure.Failure);
        Assert.Equal([1, 2], prompt.Calls.Select(call => call.Attempt));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ViewerOptions().WithMaxPasswordAttempts(0));
        Assert.Equal(ViewerOptions.DefaultMaxPasswordAttempts, new ViewerOptions().MaxPasswordAttempts);
    }

    [Fact]
    public async Task Without_a_prompt_and_for_a_file_with_only_an_owner_password_nothing_is_asked()
    {
        await Assert.ThrowsAsync<PdfPasswordException>(() => DocumentSession.OpenAsync(Corpus.Path(Locked), null, Token));

        var prompt = new ScriptedPrompt(LockedPassword);
        await using DocumentSession session = DocumentSession.Open(
            Corpus.Path("encrypted-empty-owner-password.pdf"), new ViewerOptions().UsePasswordPrompt(prompt));

        Assert.Empty(prompt.Calls);
        Assert.Equal(1, session.PageCount);
    }

    [Fact]
    public async Task The_prompt_is_asked_on_the_context_the_open_started_on()
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        var context = new PostingContext();
        bool onContext = false;
        var prompt = new ScriptedPrompt(LockedPassword) { OnAsk = () => onContext = SynchronizationContext.Current == context };
        Task<DocumentSession> open;
        SynchronizationContext.SetSynchronizationContext(context); // the open captures it as it starts
        try
        {
            open = DocumentSession.OpenAsync(Corpus.Path(Locked), new ViewerOptions().UsePasswordPrompt(prompt), Token);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await using DocumentSession session = await open;

        Assert.True(onContext);
        Assert.True(context.Posts > 0);
    }

    [Fact]
    public async Task An_edit_marks_the_document_modified_and_a_save_clears_it()
    {
        await using DocumentSession session = DocumentSession.Open(AnnotationSamples.Grid(2, 1), new ViewerOptions().WithThreading(ViewerThreading.Cooperative));
        var history = new EditHistory(session);
        var layer = new AnnotationLayer(session) { History = history };
        await layer.ReadPageAsync(0, Token);
        int changes = 0;
        session.ModifiedChanged += (_, _) => changes++;
        Assert.False(session.IsModified);

        Assert.NotNull(layer.Add(0, page => page.AddSquareAnnotation(new PdfRectangle(300, 300, 360, 340))));
        Assert.True(session.IsModified);
        Assert.True(history.IsModified);
        Assert.Equal(1, changes);

        using var saved = new MemoryStream();
        await session.SaveAsync(saved, cancellationToken: Token);

        Assert.False(session.IsModified);
        Assert.False(history.IsModified);
        Assert.Equal(2, changes);
        Assert.True(history.Undo()); // an undo after the save is a change again
        Assert.True(session.IsModified);
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task The_default_save_is_an_incremental_update_that_reopens_with_the_edit()
    {
        byte[] original = AnnotationSamples.Grid(2, 1);
        await using DocumentSession session = DocumentSession.Open(original);
        int before = session.Document.Pages[0].Annotations.Count;
        using (session.BeginEdit())
        {
            session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(300, 300, 360, 340));
        }

        using var saved = new MemoryStream();
        await session.SaveAsync(saved, cancellationToken: Token);
        byte[] file = saved.ToArray();

        Assert.True(file.AsSpan().StartsWith(original)); // §7.5.6: the original bytes, then the update
        using PdfDocument reopened = await new PdfEngine().OpenAsync(file, Token);
        Assert.Equal(2, reopened.Revisions.Count);
        Assert.Equal(before + 1, reopened.Pages[0].Annotations.Count);
    }

    [Fact]
    public async Task A_save_to_a_file_replaces_another_file_but_never_the_one_the_session_reads()
    {
        string directory = Directory.CreateTempSubdirectory("broadside-664-").FullName;
        try
        {
            string source = Path.Combine(directory, "source.pdf");
            await File.WriteAllBytesAsync(source, AnnotationSamples.Grid(1, 1), Token);
            string copy = Path.Combine(directory, "copy.pdf");
            await using DocumentSession session = await DocumentSession.OpenAsync(source, null, Token);
            using (session.BeginEdit())
            {
                session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(10, 10, 50, 50));
            }

            await Assert.ThrowsAsync<ArgumentException>(() => session.SaveAsync(source, cancellationToken: Token));
            Assert.True(session.IsModified);

            await session.SaveAsync(copy, new PdfSaveOptions(), Token);
            Assert.False(session.IsModified);
            using PdfDocument reopened = await new PdfEngine().OpenAsync(await File.ReadAllBytesAsync(copy, Token), Token);
            Assert.Single(reopened.Revisions);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_failed_save_leaves_the_document_modified()
    {
        await using DocumentSession session = DocumentSession.Open(AnnotationSamples.Grid(1, 1));
        using (session.BeginEdit())
        {
            session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(10, 10, 50, 50));
        }

        await Assert.ThrowsAsync<IOException>(() => session.SaveAsync(new FailingStream(), cancellationToken: Token));

        Assert.True(session.IsModified);
    }

    /// <summary>Answers from a script and records what it was asked.</summary>
    private sealed class ScriptedPrompt(params string?[] answers) : IPasswordPrompt
    {
        private int _next;

        public List<(string? Name, PdfPasswordFailure Failure, int Attempt)> Calls { get; } = [];

        public Action? OnAsk { get; init; }

        public ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            OnAsk?.Invoke();
            Calls.Add((documentName, failure, attempt));
            return ValueTask.FromResult(_next < answers.Length ? answers[_next++] : null);
        }
    }

    /// <summary>A context that runs what is posted to it on the thread pool, as itself, and counts the posts.</summary>
    private sealed class PostingContext : SynchronizationContext
    {
        private int _posts;

        public int Posts => Volatile.Read(ref _posts);

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _posts);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                SetSynchronizationContext(this);
                d(state);
            });
        }
    }

    private sealed class FailingStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("The disk is full.");

        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("The disk is full.");

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw new IOException("The disk is full.");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("The disk is full.");
    }
}
