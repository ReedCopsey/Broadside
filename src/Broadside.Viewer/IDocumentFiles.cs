namespace Broadside.Viewer;

/// <summary>
/// The file commands of a view (<see cref="ViewerCommandIds.FileOpen"/>, <see cref="ViewerCommandIds.FileSave"/> and
/// <see cref="ViewerCommandIds.FileDownload"/>): each shell's view implements it with its own platform's file picker, or a browser
/// download in Blazor.
/// </summary>
/// <remarks>
/// Not a spec feature (issue #664). Both methods run on the UI thread, report a failure through the view's <c>Error</c> event and
/// return <see langword="false"/> then; they never throw for a canceled picker.
/// </remarks>
public interface IDocumentFiles
{
    /// <summary>
    /// Raises the view's <c>Closing</c> event when a document is open (which may cancel), lets the user pick a PDF file and shows it.
    /// An encrypted file is prompted for (<see cref="ViewerOptions.PasswordPrompt"/>).
    /// </summary>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>Whether a file was picked and opened.</returns>
    Task<bool> OpenFileAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the open document (<see cref="DocumentSession.SaveAsync(Stream, PdfSaveOptions?, CancellationToken)"/>): to a file the user
    /// picks on a desktop or mobile shell, as a browser download in Blazor.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved.</returns>
    /// <remarks>ISO 32000-2 §7.5.6: an incremental update by default.</remarks>
    Task<bool> SaveAsAsync(CancellationToken cancellationToken = default);
}
