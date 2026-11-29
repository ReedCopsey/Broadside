using Broadside.Security;
using Microsoft.UI;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Broadside.Viewer.WinUI;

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
    /// Gets or sets what asks for the password of an encrypted <see cref="Source"/> when <see cref="Options"/> name no
    /// <see cref="ViewerOptions.PasswordPrompt"/> (the view sets it on them): a password content dialog in the view's XAML root by
    /// default; <see langword="null"/> asks nothing, and the open fails through <see cref="Error"/> with a <see cref="PdfPasswordException"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.1. A document encrypted for certificate recipients is never prompted for; its failure is raised as <see cref="Error"/>.</remarks>
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>
    /// Shows the file open picker for a PDF file, after <see cref="Closing"/> (which may cancel), and opens the chosen file as
    /// <see cref="Source"/>, prompting for its password if it has one.
    /// </summary>
    /// <param name="cancellationToken">Unused: the open follows <see cref="Source"/>.</param>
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
        InitializePicker(picker);
        StorageFile? file = await picker.PickSingleFileAsync();
        if (file?.Path is not { Length: > 0 } path)
        {
            _files.Reset();
            return false;
        }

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

    /// <summary>
    /// Shows the file save picker and saves the open document there (<see cref="DocumentSession.SaveAsync(string, PdfSaveOptions?, CancellationToken)"/>):
    /// an incremental update by default, after which <see cref="DocumentSession.IsModified"/> is <see langword="false"/>.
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

        var picker = new FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(FileFlows.SuggestedFileName(Source)) };
        picker.FileTypeChoices.Add("PDF document", [".pdf"]);
        InitializePicker(picker);
        StorageFile? file = await picker.PickSaveFileAsync();
        if (file?.Path is not { Length: > 0 } path)
        {
            return false;
        }

        try
        {
            await session.SaveAsync(path, null, cancellationToken).ConfigureAwait(true);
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

    // A desktop app's picker needs the window it belongs to (Windows App SDK).
    private void InitializePicker(object picker)
    {
        if (XamlRoot?.ContentIslandEnvironment?.AppWindowId is { } window)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, Win32Interop.GetWindowFromWindowId(window));
        }
    }

    /// <summary>The view's default password prompt: its password content dialog, or no answer while the view is not in a XAML root.</summary>
    private sealed class DialogPrompt(PdfView view) : IPasswordPrompt
    {
        public async ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            if (view.XamlRoot is not { } root)
            {
                return null;
            }

            var dialog = new PasswordDialog(documentName, failure, attempt) { XamlRoot = root };
            using CancellationTokenRegistration closing = cancellationToken.Register(() => dialog.Hide());
            await dialog.ShowAsync();
            return dialog.TakePassword();
        }
    }
}
