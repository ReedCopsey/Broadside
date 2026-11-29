using System.Windows;
using Broadside.Security;
using Microsoft.Win32;

namespace Broadside.Viewer.Wpf;

/// <content>Opening, saving and the password prompt (issue #664).</content>
public sealed partial class PdfView : IDocumentFiles
{
    private const string PdfFilter = "PDF documents (*.pdf)|*.pdf|All files (*.*)|*.*";

    private Task _opening = Task.CompletedTask;
    private DocumentSession? _closingAnnounced;

    /// <summary>
    /// Raised before the view closes or replaces its open document, with whether it has unsaved edits: when <see cref="Source"/> or
    /// <see cref="Session"/> changes (too late to cancel), and when <see cref="OpenFileAsync"/> is about to show its picker (cancelable).
    /// </summary>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    public event EventHandler<DocumentClosingEventArgs>? Closing;

    /// <summary>
    /// Gets or sets what asks for the password of an encrypted <see cref="Source"/> when <see cref="Options"/> name no
    /// <see cref="ViewerOptions.PasswordPrompt"/> (the view sets it on them): a modal password box over the view's window by default;
    /// <see langword="null"/> asks nothing, and the open fails through <see cref="Error"/> with a <see cref="PdfPasswordException"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.1. A document encrypted for certificate recipients is never prompted for; its failure is raised as <see cref="Error"/>.</remarks>
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>Gets or sets the open-file picker (tests): returns the chosen path, or <see langword="null"/> when canceled.</summary>
    internal Func<string?>? OpenFilePicker { get; set; }

    /// <summary>Gets or sets the save-file picker (tests): takes the suggested name, returns the chosen path or <see langword="null"/>.</summary>
    internal Func<string, string?>? SaveFilePicker { get; set; }

    /// <summary>
    /// Shows the standard open-file dialog for a PDF file, after <see cref="Closing"/> (which may cancel), and opens the chosen file as
    /// <see cref="Source"/>, prompting for its password if it has one.
    /// </summary>
    /// <param name="cancellationToken">Unused: the open follows <see cref="Source"/>.</param>
    /// <returns>Whether a file was chosen and opened; a failed open is raised as <see cref="Error"/>.</returns>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    public async Task<bool> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        if (!AnnounceClosing(canCancel: true) || (OpenFilePicker ?? PickOpenFile)() is not { } path)
        {
            _closingAnnounced = null;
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
    /// Shows the standard save-file dialog and saves the open document there (<see cref="DocumentSession.SaveAsync(string, PdfSaveOptions?, CancellationToken)"/>):
    /// an incremental update by default, after which <see cref="DocumentSession.IsModified"/> is <see langword="false"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved; a failed save is raised as <see cref="Error"/> and leaves the document modified.</returns>
    /// <remarks>ISO 32000-2 §7.5.6. The file the view reads from cannot be chosen; save to another file.</remarks>
    public async Task<bool> SaveAsAsync(CancellationToken cancellationToken = default)
    {
        if (CurrentSession is not { } session || (SaveFilePicker ?? PickSaveFile)(SuggestedFileName()) is not { } path)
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

    /// <summary>Raises <see cref="Closing"/> for the open document once; returns <see langword="false"/> when a cancelable close was canceled.</summary>
    private bool AnnounceClosing(bool canCancel)
    {
        if (Controller.Session is not { } open || ReferenceEquals(open, _closingAnnounced))
        {
            return true;
        }

        var args = new DocumentClosingEventArgs(open, canCancel);
        Closing?.Invoke(this, args);
        if (canCancel && args.Cancel)
        {
            return false;
        }

        _closingAnnounced = open;
        return true;
    }

    private ViewerOptions? WithPasswordPrompt(ViewerOptions? options)
    {
        if (PasswordPrompt is not { } prompt || options?.PasswordPrompt is not null)
        {
            return options;
        }

        options ??= new ViewerOptions();
        options.PasswordPrompt = prompt;
        return options;
    }

    private string SuggestedFileName() =>
        Source is { } source && !source.Contains("://", StringComparison.Ordinal) && System.IO.Path.GetFileName(source) is { Length: > 0 } name ? name : "document.pdf";

    private string? PickOpenFile()
    {
        var dialog = new OpenFileDialog { Filter = PdfFilter, CheckFileExists = true };
        return (Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true ? dialog.FileName : null;
    }

    private string? PickSaveFile(string suggested)
    {
        var dialog = new SaveFileDialog { Filter = PdfFilter, FileName = suggested, DefaultExt = ".pdf", AddExtension = true, OverwritePrompt = true };
        return (Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true ? dialog.FileName : null;
    }

    /// <summary>The view's default password prompt: its modal password box.</summary>
    private sealed class DialogPrompt(PdfView view) : IPasswordPrompt
    {
        public ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
        {
            var dialog = new PasswordDialog(documentName, failure, attempt) { Owner = Window.GetWindow(view) };
            dialog.ShowDialog();
            return ValueTask.FromResult(dialog.TakePassword());
        }
    }
}
