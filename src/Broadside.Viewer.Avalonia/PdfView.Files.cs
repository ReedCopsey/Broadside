using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Broadside.Security;

namespace Broadside.Viewer.Avalonia;

/// <content>Opening, saving and the password prompt (issue #664).</content>
public sealed partial class PdfView : IDocumentFiles
{
    // The pickers' file type, named in the view's language (#665).
    private FilePickerFileType PdfFiles() => new(ShellText.Get(this, "files.pdfDocuments")) { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] };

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
    /// <see cref="ViewerOptions.PasswordPrompt"/> (the view sets it on them): a modal password box over the view's window by default;
    /// <see langword="null"/> asks nothing, and the open fails through <see cref="Error"/> with a <see cref="PdfPasswordException"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.1. A document encrypted for certificate recipients is never prompted for; its failure is raised as <see cref="Error"/>.</remarks>
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>Gets or sets the open-file picker (tests): returns the chosen path, or <see langword="null"/> when canceled.</summary>
    internal Func<Task<string?>>? OpenFilePicker { get; set; }

    /// <summary>Gets or sets the save-file picker (tests): takes the suggested name, returns the chosen path or <see langword="null"/>.</summary>
    internal Func<string, Task<string?>>? SaveFilePicker { get; set; }

    /// <summary>Gets or sets the dialog the default prompt shows modally (tests answer it): returns once the dialog has ended.</summary>
    internal Func<PasswordDialog, Task>? ShowPasswordDialog { get; set; }

    /// <summary>
    /// Shows the storage provider's open-file picker for a PDF file, after <see cref="Closing"/> (which may cancel), and opens it: as
    /// <see cref="Source"/> when it is a local file, otherwise from its bytes, which the view then owns. Its password is prompted for.
    /// </summary>
    /// <param name="cancellationToken">Cancels reading a file that is not local.</param>
    /// <returns>Whether a file was chosen and opened; a failed open is raised as <see cref="Error"/>.</returns>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    public async Task<bool> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        if (!AnnounceClosing(canCancel: true))
        {
            return false;
        }

        string? path;
        IStorageFile? file = null;
        if (OpenFilePicker is { } pick)
        {
            path = await pick().ConfigureAwait(true);
        }
        else
        {
            IReadOnlyList<IStorageFile> files = TopLevel.GetTopLevel(this)?.StorageProvider is { CanOpen: true } storage
                ? await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = ShellText.Get(this, "files.openTitle"), FileTypeFilter = [PdfFiles()] }).ConfigureAwait(true)
                : [];
            file = files.Count > 0 ? files[0] : null;
            path = file?.TryGetLocalPath();
        }

        if (path is { Length: > 0 })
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
            return CurrentSession is not null && string.Equals(Source, path, StringComparison.Ordinal);
        }

        if (file is null)
        {
            _files.Reset();
            return false;
        }

        try
        {
            var bytes = new MemoryStream();
            Stream stream = await file.OpenReadAsync().ConfigureAwait(true);
            await using (stream.ConfigureAwait(true))
            {
                await stream.CopyToAsync(bytes, cancellationToken).ConfigureAwait(true);
            }

            bytes.Position = 0;
            ++_openGeneration;
            ViewerOptions? options = FileFlows.WithPasswordPrompt(Options, PasswordPrompt);
            await Controller.OpenAsync(token => DocumentSession.OpenAsync(bytes, options, token), ownsSession: true, LayoutOptions).ConfigureAwait(true);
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
    /// Shows the storage provider's save-file picker and saves the open document there
    /// (<see cref="DocumentSession.SaveAsync(string, CancellationToken)"/>, or through the file's stream when it is not
    /// local): an incremental update by default, after which <see cref="DocumentSession.IsModified"/> is <see langword="false"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved; a failed save is raised as <see cref="Error"/> and leaves the document modified.</returns>
    /// <remarks>ISO 32000-2 §7.5.6. The file the view reads from cannot be chosen; save to another file.</remarks>
    public async Task<bool> SaveAsAsync(CancellationToken cancellationToken = default)
    {
        if (CurrentSession is not { } session)
        {
            return false;
        }

        string suggested = FileFlows.SuggestedFileName(Source);
        string? path;
        IStorageFile? file = null;
        if (SaveFilePicker is { } pick)
        {
            path = await pick(suggested).ConfigureAwait(true);
        }
        else
        {
            file = TopLevel.GetTopLevel(this)?.StorageProvider is { CanSave: true } storage
                ? await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = ShellText.Get(this, "files.saveTitle"), SuggestedFileName = suggested, DefaultExtension = "pdf", FileTypeChoices = [PdfFiles()], ShowOverwritePrompt = true }).ConfigureAwait(true)
                : null;
            path = file?.TryGetLocalPath();
        }

        if (path is null && file is null)
        {
            return false;
        }

        try
        {
            if (path is { Length: > 0 })
            {
                await session.SaveAsync(path, cancellationToken).ConfigureAwait(true);
            }
            else
            {
                Stream output = await file!.OpenWriteAsync().ConfigureAwait(true);
                await using (output.ConfigureAwait(true))
                {
                    await session.SaveAsync(output, cancellationToken).ConfigureAwait(true);
                }
            }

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

    private bool AnnounceClosing(bool canCancel) => _files.AnnounceClosing(Controller.Session, canCancel, args => Closing?.Invoke(this, args));

    /// <summary>The view's default password prompt: its modal password box, over the view's window when it has one.</summary>
    private sealed class DialogPrompt(PdfView view) : IPasswordPrompt
    {
        public async ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            var dialog = new PasswordDialog(documentName, failure, attempt, view);
            using CancellationTokenRegistration closing = cancellationToken.Register(() => dialog.Finish(accept: false));
            if (view.ShowPasswordDialog is { } show)
            {
                await show(dialog).ConfigureAwait(true);
            }
            else if (TopLevel.GetTopLevel(view) is Window owner)
            {
                await dialog.ShowDialog(owner).ConfigureAwait(true);
            }
            else
            {
                var closed = new TaskCompletionSource();
                dialog.Closed += (_, _) => closed.TrySetResult();
                dialog.Show();
                await closed.Task.ConfigureAwait(true);
            }

            return dialog.TakePassword();
        }
    }
}
