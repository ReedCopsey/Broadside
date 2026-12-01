namespace Broadside.Viewer;

/// <summary>What a <see cref="CompareChange"/> is.</summary>
/// <remarks>Not a spec feature. Issue #680. The text kinds come from <see cref="PdfDocument.CompareText"/>.</remarks>
public enum CompareChangeKind
{
    /// <summary>Words only the revision has.</summary>
    Inserted,

    /// <summary>Words only the original has.</summary>
    Deleted,

    /// <summary>Words of the original the revision replaced with others.</summary>
    Replaced,

    /// <summary>
    /// An area whose pixels changed where no text did (<see cref="Rendering.VisualComparison"/>): a moved image, a redrawn figure, or
    /// any change on a scanned page.
    /// </summary>
    VisualOnly,

    /// <summary>A page only the revision has.</summary>
    PageInserted,

    /// <summary>A page only the original has.</summary>
    PageDeleted,

    /// <summary>
    /// A page that could not be compared: its text could not be extracted or it could not be rendered. The change carries the
    /// library's diagnostics (<see cref="CompareChange.Diagnostics"/>), and the comparison goes on with the other pages.
    /// </summary>
    Failed,
}
