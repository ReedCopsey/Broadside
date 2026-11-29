using Broadside.Security;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace Broadside.Viewer.Maui;

/// <content>Opening, saving and the password prompt (issue #664).</content>
public sealed partial class PdfView : IDocumentFiles
{
    private readonly FileFlows _files = new();
    private Task _opening = Task.CompletedTask;

    /// <summary>
    /// Raised before the view closes or replaces its open document, with whether it has unsaved edits: when <see cref="Source"/> or
    /// <see cref="Session"/> changes (too late to cancel), and when <see cref="OpenFileAsync"/> is about to show its picker (cancelable).
    /// </summary>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    public event EventHandler<DocumentClosingEventArgs>? Closing;

    /// <summary>
    /// Gets or sets what asks for the password of an encrypted document when <see cref="Options"/> name no
    /// <see cref="ViewerOptions.PasswordPrompt"/>: a password sheet shown modally (a page sheet on iOS) by default; <see langword="null"/>
    /// asks nothing, and the open fails through <see cref="Error"/> with a <see cref="PdfPasswordException"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.1. A document encrypted for certificate recipients is never prompted for; its failure is raised as <see cref="Error"/>.</remarks>
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>
    /// Shows the platform's file picker for a PDF file (<see cref="FilePicker"/>), after <see cref="Closing"/> (which may cancel), and
    /// opens it as <see cref="Source"/> when the picker gives a readable path, otherwise from its bytes, which the view then owns. Its
    /// password is prompted for.
    /// </summary>
    /// <param name="cancellationToken">Cancels reading the picked file.</param>
    /// <returns>Whether a file was chosen and opened; a failed open is raised as <see cref="Error"/>.</returns>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    public async Task<bool> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        if (!AnnounceClosing(canCancel: true))
        {
            return false;
        }

        FileResult? file;
        try
        {
            file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open a PDF document", FileTypes = FilePickerFileType.Pdf }).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // a picker the platform refuses (no permission) is reported like a failed open
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _files.Reset();
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
            return false;
        }

        if (file is null)
        {
            _files.Reset();
            return false;
        }

        if (file.FullPath is { Length: > 0 } path && File.Exists(path))
        {
            if (string.Equals(Source, path, StringComparison.Ordinal))
            {
                Reopen();
            }
            else
            {
                Source = path;
            }

            await _opening.ConfigureAwait(true);
            return _controller.Session is not null && string.Equals(Source, path, StringComparison.Ordinal);
        }

        try
        {
            var bytes = new MemoryStream();
            using (Stream stream = await file.OpenReadAsync().ConfigureAwait(true))
            {
                await stream.CopyToAsync(bytes, cancellationToken).ConfigureAwait(true);
            }

            bytes.Position = 0;
            ++_openGeneration;
            ViewerOptions options = SkiaViewerOptions.For(Options);
            options.PasswordPrompt ??= PasswordPrompt;
            await _controller.OpenAsync(token => DocumentSession.OpenAsync(bytes, options, token), ownsSession: true, LayoutOptions).ConfigureAwait(true);
            DocumentChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
#pragma warning disable CA1031 // the host hears why the document did not open
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
            return false;
        }
    }

    /// <summary>
    /// Saves the open document (<see cref="DocumentSession.SaveAsync(string, PdfSaveOptions?, CancellationToken)"/>, an incremental update
    /// by default) to a file in the app's cache directory and offers it through the platform's share sheet, where the user saves it to
    /// Files, a drive or another app: MAUI has no save picker. <see cref="DocumentSession.IsModified"/> is <see langword="false"/> after.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved; a failed save is raised as <see cref="Error"/> and leaves the document modified.</returns>
    /// <remarks>ISO 32000-2 §7.5.6.</remarks>
    public async Task<bool> SaveAsAsync(CancellationToken cancellationToken = default)
    {
        if (_controller.Session is not { } session)
        {
            return false;
        }

        string name = FileFlows.SuggestedFileName(Source);
        try
        {
            string directory = Path.Combine(FileSystem.Current.CacheDirectory, "Broadside", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            await session.SaveAsync(path, null, cancellationToken).ConfigureAwait(true);
            await Share.Default.RequestAsync(new ShareFileRequest(name, new ShareFile(path, "application/pdf"))).ConfigureAwait(true);
            return true;
        }
#pragma warning disable CA1031 // the host hears why the document was not saved
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
            return false;
        }
    }

    private bool AnnounceClosing(bool canCancel) => _files.AnnounceClosing(_controller.Session, canCancel, args => Closing?.Invoke(this, args));

    /// <summary>The view's default password prompt: its password sheet, pushed modally on the view's navigation.</summary>
    private sealed class SheetPrompt(PdfView view) : IPasswordPrompt
    {
        public async ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            var sheet = new PasswordDialog(documentName, failure, attempt);
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            sheet.Completed += (_, _) => completed.TrySetResult();
            using CancellationTokenRegistration closing = cancellationToken.Register(() => sheet.Finish(accept: false));
            INavigation navigation = view.Navigation;
            await navigation.PushModalAsync(sheet).ConfigureAwait(true);
            await completed.Task.ConfigureAwait(true);
            await navigation.PopModalAsync().ConfigureAwait(true);
            return sheet.TakePassword();
        }
    }
}
