using Broadside.Security;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Broadside.Viewer.Uno;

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
    /// <see cref="ViewerOptions.PasswordPrompt"/> (the view sets it on them): a password content dialog in the view's XAML root by
    /// default; <see langword="null"/> asks nothing, and the open fails through <see cref="Error"/> with a <see cref="PdfPasswordException"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.1. A document encrypted for certificate recipients is never prompted for; its failure is raised as <see cref="Error"/>.</remarks>
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>
    /// Shows the file open picker for a PDF file, after <see cref="Closing"/> (which may cancel), and opens it: as <see cref="Source"/>
    /// when the file has a path, otherwise (a browser file) from its bytes, which the view then owns. Its password is prompted for.
    /// </summary>
    /// <param name="cancellationToken">Cancels reading a browser file.</param>
    /// <returns>Whether a file was chosen and opened; a failed open is raised as <see cref="Error"/>.</returns>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    public async Task<bool> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        if (!AnnounceClosing(canCancel: true))
        {
            return false;
        }

        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".pdf");
        StorageFile? file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            _files.Reset();
            return false;
        }

        if (file.Path is { Length: > 0 } path)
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
            using Stream stream = await file.OpenStreamForReadAsync().ConfigureAwait(true);
            var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, cancellationToken).ConfigureAwait(true);
            bytes.Position = 0;
            ++_openGeneration;
            ViewerOptions options = FileFlows.WithPasswordPrompt(Options, PasswordPrompt) ?? new ViewerOptions();
            await _controller.OpenAsync(token => DocumentSession.OpenAsync(bytes, options, token), ownsSession: true, LayoutOptions).ConfigureAwait(true);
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
    /// Shows the file save picker and saves the open document there (<see cref="DocumentSession.SaveAsync(string, CancellationToken)"/>,
    /// or through the file's stream when it has no path): an incremental update by default, after which
    /// <see cref="DocumentSession.IsModified"/> is <see langword="false"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved; a failed save is raised as <see cref="Error"/> and leaves the document modified.</returns>
    /// <remarks>ISO 32000-2 §7.5.6. The file the view reads from cannot be chosen; save to another file.</remarks>
    public async Task<bool> SaveAsAsync(CancellationToken cancellationToken = default)
    {
        if (_controller.Session is not { } session)
        {
            return false;
        }

        var picker = new FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(FileFlows.SuggestedFileName(Source)) };
        picker.FileTypeChoices.Add(ShellText.Get(this, "files.pdfDocument"), [".pdf"]);
        StorageFile? file = await picker.PickSaveFileAsync();
        if (file is null)
        {
            return false;
        }

        try
        {
            if (file.Path is { Length: > 0 } path)
            {
                await session.SaveAsync(path, cancellationToken).ConfigureAwait(true);
            }
            else
            {
                using Stream output = await file.OpenStreamForWriteAsync().ConfigureAwait(true);
                output.SetLength(0);
                await session.SaveAsync(output, cancellationToken).ConfigureAwait(true);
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

    private bool AnnounceClosing(bool canCancel) => _files.AnnounceClosing(_controller.Session, canCancel, args => Closing?.Invoke(this, args));

    /// <summary>The view's default password prompt: its password content dialog, or no answer while the view is not in a XAML root.</summary>
    private sealed class DialogPrompt(PdfView view) : IPasswordPrompt
    {
        public async ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            if (view.XamlRoot is not { } root)
            {
                return null;
            }

            var dialog = new PasswordDialog(documentName, failure, attempt, view) { XamlRoot = root };
            using CancellationTokenRegistration closing = cancellationToken.Register(() => dialog.Hide());
            await dialog.ShowAsync();
            return dialog.TakePassword();
        }
    }
}
