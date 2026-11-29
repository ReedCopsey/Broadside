using Broadside.Security;
using Broadside.TestSupport;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>
/// The MAUI shell's file flows (issue #664) apart from its framework: the options a source opens with carry the view's password
/// prompt, the prompt is asked on the UI thread, what it says, the suggested save name, the closing guard, and a save through the
/// view's session. The controls' pickers and dialogs run in the platform UI tests.
/// </summary>
public sealed class PasswordPromptTests
{
    // The corpus file's user password (tests/Corpus/README.md): a test value of the fixture.
    private const string LockedPassword = "pässwort";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_views_prompt_is_asked_on_the_ui_thread_and_its_answer_opens_the_locked_file() => UiThread.Run(async () =>
    {
        int uiThread = Environment.CurrentManagedThreadId;
        var prompt = new ScriptedPrompt("not-it", LockedPassword);
        ViewerOptions options = FileFlows.WithPasswordPrompt(Shell.Options(), prompt)!;
        Assert.Same(prompt, options.PasswordPrompt);

#pragma warning disable CA2000 // the shell owns the session (ownsSession: true) and disposes it
        DocumentSession session = await DocumentSession.OpenAsync(Shell.CorpusFile("encrypted-user-password.pdf"), options, Token);
#pragma warning restore CA2000
        using Shell shell = await Shell.OpenAsync(session, ownsSession: true);

        Assert.Equal(1, shell.Controller.Session!.PageCount);
        Assert.Equal([PdfPasswordFailure.Required, PdfPasswordFailure.Incorrect], prompt.Failures);
        Assert.All(prompt.Threads, thread => Assert.Equal(uiThread, thread));

        PdfPasswordException failure = await Assert.ThrowsAsync<PdfPasswordException>(() =>
            DocumentSession.OpenAsync(Shell.CorpusFile("encrypted-user-password.pdf"), FileFlows.WithPasswordPrompt(Shell.Options(), new ScriptedPrompt()), Token));
        Assert.Equal(PdfPasswordFailure.Required, failure.Failure); // canceled: what the view's Error event reports
    });

    [Fact]
    public void The_views_prompt_fills_only_options_without_one_and_says_why_it_asks()
    {
        var own = new ScriptedPrompt();
        var app = new ViewerOptions().UsePasswordPrompt(own);
        Assert.Same(own, FileFlows.WithPasswordPrompt(app, new ScriptedPrompt())!.PasswordPrompt);
        Assert.Null(FileFlows.WithPasswordPrompt(null, null));
        Assert.NotNull(FileFlows.WithPasswordPrompt(null, own));

        Assert.Contains("“locked.pdf” is protected", FileFlows.PasswordMessage("locked.pdf", PdfPasswordFailure.Required, 1), StringComparison.Ordinal);
        Assert.StartsWith("This document is protected", FileFlows.PasswordMessage(null, PdfPasswordFailure.Required, 1), StringComparison.Ordinal);
        Assert.Contains("incorrect", FileFlows.PasswordMessage(null, PdfPasswordFailure.Incorrect, 2), StringComparison.Ordinal);

        Assert.Equal("report.pdf", FileFlows.SuggestedFileName(Path.Combine("folder", "report.pdf")));
        Assert.Equal("remote file.pdf", FileFlows.SuggestedFileName("https://example.test/docs/remote%20file.pdf"));
        Assert.Equal("scan.pdf", FileFlows.SuggestedFileName("scan"));
        Assert.Equal("document.pdf", FileFlows.SuggestedFileName(null));
    }

    [Fact]
    public void Save_clears_the_modified_state_and_the_closing_guard_reports_it_once() => UiThread.Run(async () =>
    {
        string directory = Directory.CreateTempSubdirectory("broadside-664-").FullName;
        try
        {
            string source = Path.Combine(directory, "source.pdf");
            string target = Path.Combine(directory, "saved.pdf");
            await File.WriteAllBytesAsync(source, AnnotationSamples.Grid(1, 1), Token);
            using Shell shell = await Shell.OpenAsync(source);
            DocumentSession session = shell.Controller.Session!;
            using (session.BeginEdit())
            {
                session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(10, 10, 50, 50));
            }

            var guard = new FileFlows();
            var raised = new List<(bool Modified, bool CanCancel)>();
            Assert.False(guard.AnnounceClosing(session, canCancel: true, args =>
            {
                raised.Add((args.IsModified, args.CanCancel));
                args.Cancel = true;
            }));

            await session.SaveAsync(target, cancellationToken: Token);
            Assert.False(session.IsModified);
            using (PdfDocument saved = await new PdfEngine().OpenAsync(await File.ReadAllBytesAsync(target, Token), Token))
            {
                Assert.Equal(2, saved.Revisions.Count); // an incremental update
            }

            Assert.True(guard.AnnounceClosing(session, canCancel: false, args =>
            {
                raised.Add((args.IsModified, args.CanCancel));
                args.Cancel = true; // ignored: the app already replaced the document
            }));
            Assert.True(guard.AnnounceClosing(session, canCancel: false, args => raised.Add((args.IsModified, args.CanCancel))));
            Assert.Equal([(true, true), (false, false)], raised); // once per document
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Fact]
    public void The_password_sheet_hands_over_the_typed_password_once_and_cancel_gives_none()
    {
        var sheet = new PasswordDialog("locked.pdf", PdfPasswordFailure.Required, 1);
        int completed = 0;
        sheet.Completed += (_, _) => completed++;
        Assert.Contains("locked.pdf", sheet.Message.Text, StringComparison.Ordinal);
        Assert.True(sheet.Box.IsPassword);

        sheet.Box.Text = "generated-test-value";
        sheet.Finish(accept: true);
        sheet.Finish(accept: false); // ends once
        Assert.Equal(1, completed);
        Assert.Equal("generated-test-value", sheet.TakePassword());
        Assert.Equal(string.Empty, sheet.Box.Text); // cleared once read
        Assert.Null(sheet.TakePassword());

        var canceled = new PasswordDialog(null, PdfPasswordFailure.Incorrect, 2) { Box = { Text = "ignored" } };
        Assert.Contains("incorrect", canceled.Message.Text, StringComparison.Ordinal);
        canceled.Finish(accept: false);
        Assert.Null(canceled.TakePassword());
    }

    [Fact]
    public void The_skia_options_copy_keeps_the_apps_prompt_and_attempt_limit()
    {
        var prompt = new ScriptedPrompt();
        ViewerOptions copy = SkiaViewerOptions.For(new ViewerOptions().UsePasswordPrompt(prompt).WithMaxPasswordAttempts(5));
        Assert.Same(prompt, copy.PasswordPrompt);
        Assert.Equal(5, copy.MaxPasswordAttempts);
        Assert.Null(SkiaViewerOptions.For(null).PasswordPrompt);
    }

    private sealed class ScriptedPrompt(params string?[] answers) : IPasswordPrompt
    {
        private int _next;

        public List<PdfPasswordFailure> Failures { get; } = [];

        public List<int> Threads { get; } = [];

        public ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            Failures.Add(failure);
            Threads.Add(Environment.CurrentManagedThreadId);
            return ValueTask.FromResult(_next < answers.Length ? answers[_next++] : null);
        }
    }
}
