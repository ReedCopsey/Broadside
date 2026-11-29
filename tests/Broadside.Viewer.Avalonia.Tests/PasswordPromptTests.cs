using Broadside.Security;
using Broadside.TestSupport;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view's file flows (issue #664), headless: its password dialog, open-file, save-as and the closing guard.</summary>
public sealed class PasswordPromptTests
{
    // The corpus file's user password (tests/Corpus/README.md): a test value of the fixture.
    private const string LockedPassword = "pässwort";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_views_password_dialog_asks_again_after_a_wrong_password_and_opens_the_file() => Ui.RunAsync(async () =>
    {
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("text-standard14.pdf"));
        var messages = new List<string>();
        var closing = new List<bool>();
        viewer.Viewer.Closing += (_, e) => closing.Add(e.IsModified);
        viewer.Viewer.ShowPasswordDialog = dialog =>
        {
            messages.Add(dialog.Message.Text!);
            dialog.Box.Text = messages.Count == 1 ? "not-it" : LockedPassword;
            dialog.Finish(accept: true);
            return Task.CompletedTask;
        };
        viewer.Viewer.OpenFilePicker = () => Task.FromResult<string?>(ViewerHarness.CorpusFile("encrypted-user-password.pdf"));

        Assert.True(await viewer.Viewer.OpenFileAsync(Token));
        await viewer.SettleAsync();

        Assert.Equal(1, viewer.Viewer.CurrentSession!.PageCount);
        Assert.Equal(2, messages.Count);
        Assert.Contains("encrypted-user-password.pdf", messages[0], StringComparison.Ordinal);
        Assert.Contains("incorrect", messages[1], StringComparison.Ordinal);
        Assert.Equal([false], closing); // the replaced document had no edits
        Assert.Empty(viewer.Errors);
    });

    [Fact]
    public Task Canceling_the_password_dialog_reports_the_password_error_and_clears_the_field() => Ui.RunAsync(async () =>
    {
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("text-standard14.pdf"));
        PasswordDialog? shown = null;
        viewer.Viewer.ShowPasswordDialog = dialog =>
        {
            shown = dialog;
            dialog.Box.Text = "typed-then-canceled";
            dialog.Finish(accept: false);
            return Task.CompletedTask;
        };
        viewer.Viewer.OpenFilePicker = () => Task.FromResult<string?>(ViewerHarness.CorpusFile("encrypted-user-password.pdf"));

        Assert.False(await viewer.Viewer.OpenFileAsync(Token));

        Assert.Equal(string.Empty, shown!.Box.Text);
        Assert.Equal(PdfPasswordFailure.Required, Assert.IsType<PdfPasswordException>(Assert.Single(viewer.Errors)).Failure);
    });

    [Fact]
    public Task Save_as_writes_an_incremental_update_and_the_closing_guard_can_keep_an_edited_document() => Ui.RunAsync(async () =>
    {
        string directory = Directory.CreateTempSubdirectory("broadside-664-avalonia-").FullName;
        try
        {
            string source = Path.Combine(directory, "source.pdf");
            string target = Path.Combine(directory, "saved.pdf");
            await File.WriteAllBytesAsync(source, AnnotationSamples.Grid(1, 1), Token);
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(source);
            DocumentSession session = viewer.Viewer.CurrentSession!;
            using (session.BeginEdit())
            {
                session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(10, 10, 50, 50));
            }

            string? suggested = null;
            viewer.Viewer.SaveFilePicker = name =>
            {
                suggested = name;
                return Task.FromResult<string?>(target);
            };
            Assert.True(await viewer.Viewer.SaveAsAsync(Token));
            Assert.Equal("source.pdf", suggested);
            Assert.False(session.IsModified);
            using (PdfDocument saved = await new PdfEngine().OpenAsync(await File.ReadAllBytesAsync(target, Token), Token))
            {
                Assert.Equal(2, saved.Revisions.Count);
            }

            using (session.BeginEdit())
            {
                session.Document.Pages[0].AddSquareAnnotation(new PdfRectangle(60, 60, 90, 90));
            }

            bool? modified = null;
            viewer.Viewer.Closing += (_, e) =>
            {
                modified = e.IsModified;
                e.Cancel = true;
            };
            viewer.Viewer.OpenFilePicker = () => throw new InvalidOperationException("The picker must not show.");
            Assert.False(await viewer.Viewer.OpenFileAsync(Token));
            Assert.True(modified);
            Assert.Same(session, viewer.Viewer.CurrentSession);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });
}
