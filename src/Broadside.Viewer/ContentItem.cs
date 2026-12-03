using Broadside.Graphics;

namespace Broadside.Viewer;

/// <summary>
/// One item of a page's content in a content-editing mode (<see cref="ContentEditing"/>): a text block, an image, a path or a form,
/// with its bounds and the top-level operators of the page's content that show it.
/// </summary>
/// <param name="PageIndex">The zero-based page.</param>
/// <param name="Kind">What the item is.</param>
/// <param name="Bounds">The item's bounds in default user space of its page.</param>
/// <param name="Text">A text block's text, its lines separated by line feeds; <see langword="null"/> for other items.</param>
/// <param name="FirstOperator">The index of the item's first operator among the top-level operators of the page's content (§7.8.2); -1 for a text block shown only inside a form.</param>
/// <param name="OperatorCount">How many top-level operators the item spans, from <paramref name="FirstOperator"/>.</param>
/// <remarks>
/// ISO 32000-2 §7.8.2 (content streams), §8.2, §8.9.1 and §9.4.1. An item belongs to the page's content as it was read; any edit of
/// the page makes it stale, and <see cref="ContentEditing"/> reads the page again. Items are compared by value.
/// </remarks>
public sealed record ContentItem(int PageIndex, ContentItemKind Kind, PdfRectangle Bounds, string? Text, int FirstOperator, int OperatorCount)
{
    /// <summary>
    /// Gets a value indicating whether the item is locked: content of a form XObject, which other pages may share (§8.10). It can be
    /// selected but not moved, resized, deleted or edited; flatten the page first.
    /// </summary>
    public bool IsLocked { get; init; }

    /// <summary>
    /// Gets a value indicating whether a text block's text can be edited (<see cref="ContentEditing.ReplaceText"/>): every glyph has a
    /// Unicode value (§9.10.2) and no glyph is in a Type 3 font. Text that cannot be edited can still be moved and deleted.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.6.4 (Type 3 fonts) and §9.10.</remarks>
    public bool CanEditText { get; init; }

    /// <summary>
    /// Gets a value indicating whether the item can be moved or resized: it is not locked, and for a text block, every text object
    /// (<c>BT</c> … <c>ET</c>) that shows it shows nothing else.
    /// </summary>
    public bool CanMove { get; init; }

    /// <summary>
    /// Gets a value indicating whether the item can be resized (<see cref="ContentEditing.Resize"/>): an image or a path that can be
    /// moved. A shell shows resize handles around such an item when it is selected (<see cref="ContentEditing.GetHandles"/>).
    /// </summary>
    /// <remarks>ISO 32000-2 §8.3.4 and §8.9.4.</remarks>
    public bool CanResize => CanMove && !IsLocked && Kind is (ContentItemKind.Image or ContentItemKind.Path);

    internal ContentSegment[] Segments { get; init; } = [];

    internal int TextStart { get; init; } = -1;

    internal int TextLength { get; init; }

    /// <summary>
    /// Gets a text block's font size on the page: the largest of its glyphs, in default user space units (the text rendering matrix's
    /// scale), which a shell's editor in place takes at the view's zoom; 0 for other items.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.4.4 (the text rendering matrix).</remarks>
    public double FontSize { get; init; }

    internal long Version { get; init; }
}

/// <summary>A run of top-level operators that one item spans, the CTM they run under, and the <c>q cm</c> … <c>Q</c> wrapping them when there is one.</summary>
internal readonly record struct ContentSegment(int First, int Last, Matrix Ctm, int Save, Matrix Outer, Matrix Concatenated)
{
    public bool IsWrapped => Save >= 0;
}
