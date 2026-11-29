namespace Broadside.Viewer;

/// <summary>
/// A page organizer control asks the app for a PDF file whose pages it inserts ("Insert from file"): the app shows its file picker and
/// sets <see cref="File"/>. The control reads the file (<see cref="PageOrganizer.InsertFileAsync"/>) and disposes the stream.
/// </summary>
/// <remarks>ISO 32000-2 §7.7.3. Issue #654.</remarks>
public sealed class PageOpenRequestedEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="PageOpenRequestedEventArgs"/> class.</summary>
    /// <param name="insertIndex">Where the file's pages go.</param>
    public PageOpenRequestedEventArgs(int insertIndex) => InsertIndex = insertIndex;

    /// <summary>Gets where the file's pages go: the index the first of them takes.</summary>
    public int InsertIndex { get; }

    /// <summary>
    /// Gets or sets the file the app chose: a task that completes with its stream, or with <see langword="null"/> when the user canceled.
    /// Left <see langword="null"/>, nothing is inserted.
    /// </summary>
    public Task<Stream?>? File { get; set; }
}
