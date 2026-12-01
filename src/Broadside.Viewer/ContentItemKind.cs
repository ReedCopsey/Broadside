namespace Broadside.Viewer;

/// <summary>What a <see cref="ContentItem"/> of a page's content is.</summary>
/// <remarks>ISO 32000-2 §8.2 (graphics objects): text objects (§9.4.1), image XObjects and inline images (§8.9.1), path objects (§8.5) and form XObjects (§8.10).</remarks>
public enum ContentItemKind
{
    /// <summary>A block of text: lines of the page's extracted text grouped into a paragraph (§9.4.1, §9.10).</summary>
    TextBlock,

    /// <summary>An image XObject painted with <c>Do</c>, or an inline image (<c>BI</c> … <c>EI</c>) (§8.9.1).</summary>
    Image,

    /// <summary>A path object: its construction operators and the operator that paints it (§8.5).</summary>
    Path,

    /// <summary>A form XObject painted with <c>Do</c> (§8.10): other pages may share it, so it is locked; flatten the page to edit inside it.</summary>
    Form,
}
