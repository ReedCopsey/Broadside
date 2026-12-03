using Broadside.Diagnostics;

namespace Broadside.Viewer;

/// <summary>
/// The repairs the reader made to a page, reported once when the content-editing mode starts on it (<see cref="ContentEditing.RepairsFound"/>):
/// an edit saves the repaired content, not the original.
/// </summary>
/// <remarks>ISO 32000-2 §7.5 and §7.8.2.</remarks>
public sealed class ContentRepairsEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="ContentRepairsEventArgs"/> class.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="diagnostics">The repairs.</param>
    public ContentRepairsEventArgs(int pageIndex, IReadOnlyList<Diagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        PageIndex = pageIndex;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets the zero-based page the mode started on.</summary>
    public int PageIndex { get; }

    /// <summary>
    /// Gets the repairs: the warnings and errors the reader recorded for the page's objects (its dictionary, content streams and
    /// resources), and, in the first report only, those that name no object (such as a rebuilt cross-reference table).
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
}
