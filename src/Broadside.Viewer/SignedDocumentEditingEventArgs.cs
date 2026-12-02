using System.ComponentModel;

namespace Broadside.Viewer;

/// <summary>
/// The warning before the first change to a signed document's content (<see cref="ContentEditing.SignedDocumentEditing"/>): changing
/// the content invalidates the document's signatures. Set <see cref="CancelEventArgs.Cancel"/> to refuse the change, or answer later
/// with <see cref="PendingConfirmation"/>, such as from a dialog.
/// </summary>
/// <remarks>ISO 32000-2 §12.8.1.</remarks>
public sealed class SignedDocumentEditingEventArgs : CancelEventArgs
{
    /// <summary>Initializes a new instance of the <see cref="SignedDocumentEditingEventArgs"/> class.</summary>
    /// <param name="title">The warning's title, localized.</param>
    /// <param name="message">The warning, localized.</param>
    /// <param name="confirmText">The label of the button that makes the change anyway, localized.</param>
    public SignedDocumentEditingEventArgs(string title, string message, string confirmText)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(confirmText);
        Title = title;
        Message = message;
        ConfirmText = confirmText;
    }

    /// <summary>Gets the warning's title, localized, for a dialog.</summary>
    public string Title { get; }

    /// <summary>Gets the warning, localized: the document is signed, and changing its content invalidates the signatures.</summary>
    public string Message { get; }

    /// <summary>Gets the label of the button that makes the change anyway, localized.</summary>
    public string ConfirmText { get; }

    /// <summary>
    /// Gets or sets an answer that is not known yet, such as a dialog's: the change is held until it completes, and made then when it
    /// completes with <see langword="true"/>. <see cref="CancelEventArgs.Cancel"/> takes precedence over it.
    /// </summary>
    public Task<bool>? PendingConfirmation { get; set; }
}
