namespace Broadside.Viewer;

/// <summary>
/// Two pages a <see cref="DocumentComparison"/> aligned: the same page in both versions, or a page one version has and the other does
/// not (the missing side is <see langword="null"/>).
/// </summary>
/// <param name="OriginalPage">The zero-based page of the original, or <see langword="null"/> for a page the revision inserted.</param>
/// <param name="RevisedPage">The zero-based page of the revision, or <see langword="null"/> for a page the revision deleted.</param>
/// <remarks>Not a spec feature. Issue #680.</remarks>
public sealed record PagePair(int? OriginalPage, int? RevisedPage);
