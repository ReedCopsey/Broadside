using Broadside.Annotations;

namespace Broadside.Viewer;

/// <summary>One block of the reading mode: a heading, paragraph, list item, figure, table, caption or note of a page, in reading order.</summary>
/// <param name="PageIndex">The zero-based page the block is on.</param>
/// <param name="Kind">What the block is.</param>
/// <param name="Level">A heading's level (1 to 6) or a list item's depth (from 1); 0 for other blocks.</param>
/// <param name="Text">
/// The block's text, words separated by single spaces: a table's rows separated by line feeds and its cells by tabs; empty for a figure
/// or a page image.
/// </param>
/// <param name="Spans">The runs of <paramref name="Text"/> that share their emphasis and link, in order; they cover the whole text.</param>
/// <param name="Bounds">Where the block lies on its page, in default user space; <see langword="null"/> when that is not known.</param>
/// <param name="AlternateText">A figure's alternate description, or <see langword="null"/>.</param>
/// <param name="TableCells">A table's rows of cell texts (a spanned cell's text in its first row and column, empty strings elsewhere), or <see langword="null"/>.</param>
/// <param name="Language">The natural language of the block's text (a BCP 47 tag), or <see langword="null"/> when none is given.</param>
/// <remarks>
/// ISO 32000-2 §14.8.2.5 (logical content order), §14.9.2 (<c>Lang</c>), §14.9.3 (alternate descriptions) and §14.8.4. Immutable.
/// Issue #693.
/// </remarks>
public sealed record ReflowBlock(
    int PageIndex,
    ReflowBlockKind Kind,
    int Level,
    string Text,
    IReadOnlyList<ReflowSpan> Spans,
    PdfRectangle? Bounds,
    string? AlternateText,
    IReadOnlyList<IReadOnlyList<string>>? TableCells,
    string? Language)
{
    /// <summary>
    /// Gets why a <see cref="ReflowBlockKind.PageImage"/> block stands for its page: <see langword="null"/> when the page has no text,
    /// else a note such as the error its layout extraction failed with.
    /// </summary>
    public string? Diagnostic { get; init; }

    /// <summary>Gets the block's index among its page's blocks.</summary>
    public int Index { get; init; }
}

/// <summary>A run of a <see cref="ReflowBlock"/>'s text with one emphasis and one link.</summary>
/// <param name="Start">The run's first UTF-16 unit in <see cref="ReflowBlock.Text"/>.</param>
/// <param name="Length">The run's length in UTF-16 units.</param>
/// <param name="IsBold">Whether the run's glyphs are bold.</param>
/// <param name="IsItalic">Whether the run's glyphs are italic.</param>
/// <param name="Link">The address the run links to (a URI action), or <see langword="null"/>.</param>
/// <param name="Target">The place in the document the run links to (a destination), or <see langword="null"/>.</param>
/// <remarks>
/// ISO 32000-2 §9.8.1 and §9.8.2 (font descriptors: <c>FontWeight</c>, <c>ItalicAngle</c>, the <c>Italic</c> and <c>ForceBold</c>
/// flags), §14.8.4.7.2 (<c>Link</c> elements), §12.5.6.5 (link annotations), §12.6.4.8 (URI actions) and §12.3.2 (destinations).
/// </remarks>
public sealed record ReflowSpan(int Start, int Length, bool IsBold, bool IsItalic, Uri? Link, ViewTarget? Target)
{
    /// <summary>
    /// Gets the link annotation the run's <see cref="Link"/> or <see cref="Target"/> comes from: the annotation of its <c>Link</c>
    /// structure element on a tagged page, or the one whose area holds the run's words on an untagged page; <see langword="null"/>
    /// when the run links nowhere.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.5 (link annotations, Table 176: <c>Rect</c> and <c>QuadPoints</c>) and §14.8.4.7.2 (<c>Link</c> elements).</remarks>
    public PdfLinkAnnotation? Annotation { get; init; }

    /// <summary>
    /// Gets the annotation's action the run leads through: the URI action of a <see cref="Link"/>, the go-to action of a
    /// <see cref="Target"/>, or <see langword="null"/> when the annotation gives a destination (<c>Dest</c>) and no action. A shell raises
    /// it as <see cref="ViewerActionEventArgs"/> so the app decides whether to open the address.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.6.4.2 (go-to actions) and §12.6.4.8 (URI actions).</remarks>
    public PdfAction? Action { get; init; }
}
