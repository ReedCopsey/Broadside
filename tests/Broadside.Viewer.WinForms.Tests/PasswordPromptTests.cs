using Broadside.Security;
using Broadside.TestSupport;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>The Windows Forms view's file flows (issue #664): the password prompt, open-file, save-as and the closing guard, on an STA thread.</summary>
public sealed class PasswordPromptTests
{
    // The corpus file's user password (tests/Corpus/README.md): a test value of the fixture.
    private const string LockedPassword = "pässwort";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void An_encrypted_file_opens_after_the_views_prompt_answers_and_a_canceled_prompt_reports_the_error() => Sta.Run(async () =>
    {
        var prompt = new ScriptedPrompt("not-it", LockedPassword);
        var view = new PdfView { Options = Shell.Options(), PasswordPrompt = prompt, OpenFilePicker = () => Shell.CorpusFile("encrypted-user-password.pdf") };
        var errors = new List<Exception>();
        view.Error += (_, e) => errors.Add(e.Exception);

        Assert.True(await view.OpenFileAsync(Token));
        Assert.Equal(1, view.CurrentSession!.PageCount);
        Assert.Equal([PdfPasswordFailure.Required, PdfPasswordFailure.Incorrect], prompt.Failures);
        Assert.Empty(errors);

        var canceled = new PdfView { Options = Shell.Options(), PasswordPrompt = new ScriptedPrompt(), OpenFilePicker = () => Shell.CorpusFile("encrypted-user-password.pdf") };
        canceled.Error += (_, e) => errors.Add(e.Exception);
        Assert.False(await canceled.OpenFileAsync(Token));
        Assert.Equal(PdfPasswordFailure.Required, Assert.IsType<PdfPasswordException>(Assert.Single(errors)).Failure);
        view.Dispose();
        canceled.Dispose();
    });

    [Fact]
    public void The_password_dialog_hands_over_the_typed_password_once_and_cancel_gives_none() => Sta.Run(() =>
    {
        using var view = new PdfView();
        using var dialog = new PasswordDialog("locked.pdf", PdfPasswordFailure.Required, 1, view);
        Assert.Contains("locked.pdf", dialog.Message.Text, StringComparison.Ordinal);
        Assert.True(dialog.Box.UseSystemPasswordChar);
        dialog.Box.Text = "generated-test-value";
        dialog.Finish(accept: true);
        Assert.Equal("generated-test-value", dialog.TakePassword());
        Assert.Equal(string.Empty, dialog.Box.Text); // cleared once read
        Assert.Null(dialog.TakePassword());

        using var retry = new PasswordDialog(null, PdfPasswordFailure.Incorrect, 2, view);
        Assert.Contains("incorrect", retry.Message.Text, StringComparison.Ordinal);
        retry.Box.Text = "ignored";
        retry.Finish(accept: false);
        Assert.Null(retry.TakePassword());
        return Task.CompletedTask;
    });

    [Fact]
    public void Save_as_writes_an_incremental_update_clears_the_modified_state_and_closing_reports_it() => Sta.Run(async () =>
    {
        string directory = Directory.CreateTempSubdirectory("broadside-676-winforms-").FullName;
        try
        {
            string source = Path.Combine(directory, "source.pdf");
            string target = Path.Combine(directory, "saved.pdf");
            await File.WriteAllBytesAsync(source, AnnotationSamples.Grid(1, 1), Token);
            var view = new PdfView { Options = Shell.Options(), OpenFilePicker = () => source, SaveFilePicker = _ => target };
            var closing = new List<bool>();
            view.Closing += (_, e) => closing.Add(e.IsModified);
            Assert.True(await view.OpenFileAsync(Token));
            DocumentSession session = view.CurrentSession!;
            using (session.BeginEdit())
            {
                session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(10, 10, 50, 50));
            }

            Assert.True(session.IsModified);
            Assert.True(await view.SaveAsAsync(Token));
            Assert.False(session.IsModified);
            using (PdfDocument saved = await new PdfEngine().OpenAsync(await File.ReadAllBytesAsync(target, Token), Token))
            {
                Assert.Equal(2, saved.Revisions.Count);
            }

            using (session.BeginEdit())
            {
                session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(60, 60, 90, 90));
            }

            view.Closing += (_, e) => e.Cancel = true;
            Assert.False(await view.OpenFileAsync(Token)); // the guard canceled before the picker
            Assert.Same(session, view.CurrentSession);
            view.Source = null;
            Assert.Equal([true, true], closing); // the canceled open, then the replacement
            view.Dispose();

            // The view closes the session it opened without waiting for its pending reads; wait for it to release the file before the
            // directory is deleted (Windows keeps an open file from being deleted).
            await session.DisposeAsync();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    private sealed class ScriptedPrompt(params string?[] answers) : IPasswordPrompt
    {
        private int _next;

        public List<PdfPasswordFailure> Failures { get; } = [];

        public ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            Failures.Add(failure);
            return ValueTask.FromResult(_next < answers.Length ? answers[_next++] : null);
        }
    }
}
