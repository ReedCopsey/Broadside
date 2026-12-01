namespace Broadside.Viewer;

/// <summary>
/// A viewer that has a reading mode (issue #693): it shows its document as pages or as reflowed text (<see cref="ReflowDocument"/>).
/// The toolbar's reading-mode command (<see cref="ViewerCommandIds.ReadingMode"/>) switches it.
/// </summary>
/// <remarks>
/// ISO 32000-2 §14.8.1. A shell keeps the reader's place across a switch: from the pages through
/// <see cref="ReflowDocument.FindBlock"/> with the part of the current page in view, back to the pages with the first block in view's
/// <see cref="ReflowBlock.Bounds"/> on its page. It raises <see cref="IDocumentViewer.ViewChanged"/> when the mode changes.
/// </remarks>
public interface IReflowViewer : IDocumentViewer
{
    /// <summary>Gets or sets how the document is shown: as pages (the default) or reflowed.</summary>
    ViewMode ViewMode { get; set; }

    /// <summary>
    /// Gets or sets the size of the reading mode's text relative to the platform's default text size, which already follows the
    /// system's text scale: 1 by default, 0.5 to 4.
    /// </summary>
    double ReflowTextScale { get; set; }
}
