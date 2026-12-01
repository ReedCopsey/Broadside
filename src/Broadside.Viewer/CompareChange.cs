using Broadside.Diagnostics;

namespace Broadside.Viewer;

/// <summary>One difference between the two documents of a <see cref="DocumentComparison"/>.</summary>
/// <param name="Kind">What changed.</param>
/// <param name="OriginalPage">
/// The original's zero-based page the change is on, or, for a change only the revision shows (an insertion), the original's page
/// paired with the revision's; <see langword="null"/> when there is none.
/// </param>
/// <param name="RevisedPage">The revision's zero-based page, likewise.</param>
/// <param name="OldText">The original's words, for a text change that has some; otherwise <see langword="null"/>.</param>
/// <param name="NewText">The revision's words, for a text change that has some; otherwise <see langword="null"/>.</param>
/// <param name="OriginalArea">The bounds of the change on the original page, in its default user space, or <see langword="null"/>.</param>
/// <param name="RevisedArea">The bounds of the change on the revised page, in its default user space, or <see langword="null"/>.</param>
/// <remarks>
/// ISO 32000-2 §8.3.2.3 (default user space) and §9.10.1 (the text extracted). Issue #680. Compared by reference in
/// <see cref="DocumentComparison.Next"/> and <see cref="DocumentComparison.Previous"/>.
/// </remarks>
public sealed record CompareChange(
    CompareChangeKind Kind, int? OriginalPage, int? RevisedPage, string? OldText, string? NewText, PdfRectangle? OriginalArea, PdfRectangle? RevisedArea)
{
    /// <summary>
    /// Gets what the library reported about a page that could not be compared (<see cref="CompareChangeKind.Failed"/>): the diagnostics
    /// recorded while it was read, and the one a strict read stopped at. Empty for every other change.
    /// </summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; init; } = [];
}
