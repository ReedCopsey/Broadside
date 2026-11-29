using System.ComponentModel;

namespace Broadside.Viewer;

/// <summary>
/// Raised by a view (<c>Closing</c>) before it closes or replaces its open document, with whether the document has edits that are not
/// saved, so an app can offer to save them first (<see cref="DocumentSession.SaveAsync(Stream, PdfSaveOptions?, CancellationToken)"/>).
/// </summary>
/// <remarks>
/// Not a spec feature (issue #664). <see cref="CancelEventArgs.Cancel"/> keeps the document open when the view itself is about to
/// replace it (<see cref="IDocumentFiles.OpenFileAsync"/>, before the file picker shows). When the app replaces it (a new
/// <c>Source</c> or <c>Session</c>), the app has already decided: the event tells it what is lost, and <c>Cancel</c> is ignored.
/// </remarks>
public sealed class DocumentClosingEventArgs : CancelEventArgs
{
    /// <summary>Initializes a new instance of the <see cref="DocumentClosingEventArgs"/> class.</summary>
    /// <param name="session">The session whose document is about to close.</param>
    /// <param name="canCancel">Whether <see cref="CancelEventArgs.Cancel"/> keeps the document open.</param>
    public DocumentClosingEventArgs(DocumentSession session, bool canCancel)
    {
        ArgumentNullException.ThrowIfNull(session);
        Session = session;
        IsModified = session.IsModified;
        CanCancel = canCancel;
    }

    /// <summary>Gets the session whose document is about to close; it is still open while the event is raised.</summary>
    public DocumentSession Session { get; }

    /// <summary>Gets a value indicating whether the document has edits since it was opened or last saved (<see cref="DocumentSession.IsModified"/>).</summary>
    public bool IsModified { get; }

    /// <summary>Gets a value indicating whether <see cref="CancelEventArgs.Cancel"/> keeps the document open.</summary>
    public bool CanCancel { get; }
}
