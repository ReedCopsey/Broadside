namespace Broadside.Viewer;

/// <summary>What a block of the reading mode is.</summary>
/// <remarks>
/// ISO 32000-2 §14.8.4 (standard structure types): a block stands for the layout node kind (<see cref="Layout.LayoutNodeKind"/>) it
/// was read from: <see cref="Heading"/> for <c>Hn</c>, <c>H</c> and <c>Title</c> (Table 366), <see cref="Paragraph"/> for <c>P</c> and
/// the text of other block-level elements, <see cref="ListItem"/> for <c>LI</c> (Table 370), <see cref="Table"/> for <c>Table</c>
/// (Table 371), <see cref="Caption"/> for <c>Caption</c> (Table 372), <see cref="Figure"/> for <c>Figure</c> and <c>Formula</c>
/// (Tables 373 and 374), and <see cref="Note"/> for <c>FENote</c> (Table 366).
/// </remarks>
public enum ReflowBlockKind
{
    /// <summary>A heading; <see cref="ReflowBlock.Level"/> is its level, 1 to 6.</summary>
    Heading = 0,

    /// <summary>A paragraph of text.</summary>
    Paragraph,

    /// <summary>An item of a list, its label (bullet or number) included in its text; <see cref="ReflowBlock.Level"/> is the list's depth, from 1.</summary>
    ListItem,

    /// <summary>A figure or formula: an area of the page shown as an image (<see cref="ReflowDocument.RenderFigureAsync"/>), with its alternate text.</summary>
    Figure,

    /// <summary>A table; <see cref="ReflowBlock.TableCells"/> holds its rows.</summary>
    Table,

    /// <summary>The caption of the figure or table next to it.</summary>
    Caption,

    /// <summary>A footnote or endnote.</summary>
    Note,

    /// <summary>
    /// A whole page shown as an image, because it has no text to reflow (a scan), its text is vertical, or its layout could not be read
    /// (<see cref="ReflowBlock.Diagnostic"/> says why).
    /// </summary>
    PageImage,
}
