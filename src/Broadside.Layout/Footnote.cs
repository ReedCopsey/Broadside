using System.Globalization;
using Broadside.Graphics;

namespace Broadside.Layout.Flow;

/// <summary>
/// A footnote in a paragraph: a number raised above the baseline where it is cited (the marker), and the note's blocks set at the foot of
/// the page the marker lands on, above the footer, below a separator rule. The marker links to the note.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §9.3.7 (text rise): the marker is the number in the run's style at 70% of its size, raised a third of its size. The
/// numbering follows <see cref="FlowDocument.Footnotes"/>: 1, 2, 3 through the flow by default, or from 1 on each page.
/// </para>
/// <para>
/// Pagination: the room the notes of a line take is reserved before the line is placed, so a line whose notes do not fit on its page moves
/// to the next page with them. A note too long for the foot of its page (longer than half the content area) starts there and continues at
/// the foot of the next page, below a separator (<see cref="Diagnostics.LayoutDiagnostics.FootnoteSplit"/>). A footnote in a table cell, a
/// column or a float also goes to the foot of the page. Footnotes do not nest.
/// </para>
/// <para>
/// ISO 32000-2 §14.8.4.5 (<c>FENote</c>, PDF 2.0), §14.8.4.7.2 (<c>Link</c>, <c>Lbl</c>), §14.7.2 (Table 355, <c>Ref</c>) and §12.3.2.4
/// (named destinations); ISO 14289-2 §8.2.5.14. Tagged output makes the marker a <c>Link</c> whose link annotation goes to the note (with a
/// structure destination in the PDF 2.0 namespace), and the note an <c>FENote</c> element right after the citing paragraph, holding its
/// number as <c>Lbl</c> and its blocks, with a <c>NoteType</c> of <c>Footnote</c>; the marker's <c>Ref</c> names the note and the note's
/// <c>Ref</c> the marker. In the PDF 1.7 namespace the note is role-mapped to <c>Note</c> and carries an <c>ID</c> (ISO 14289-1 §7.9), and
/// <c>Ref</c>, a PDF 2.0 entry, is not written. The marker and the note
/// are anchors (<see cref="FlowLayoutResult.Anchors"/>): the note under <see cref="Id"/>, the marker under the same id followed by
/// <c>-ref</c>.
/// </para>
/// </remarks>
public sealed class Footnote : InlineElement
{
    /// <summary>Creates a footnote whose note is <paramref name="blocks"/>, its marker in the paragraph's text style.</summary>
    /// <param name="blocks">The note's blocks, in order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blocks"/> or one of them is null.</exception>
    public Footnote(params IEnumerable<FlowBlock> blocks)
    {
        Blocks = BlockGroup.Copy(blocks, nameof(blocks));
    }

    /// <summary>Creates a footnote whose note is one paragraph of <paramref name="text"/> in <paramref name="style"/>.</summary>
    /// <param name="text">The note's text.</param>
    /// <param name="style">The note paragraph's style.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public Footnote(string text, ParagraphStyle style)
        : this(new Paragraph(text, style))
    {
    }

    /// <summary>The note's blocks, in order.</summary>
    public IReadOnlyList<FlowBlock> Blocks { get; }

    /// <summary>The text style the marker is made from (sized down and raised), or null for the paragraph's.</summary>
    public TextStyle? Style { get; init; }

    /// <summary>
    /// Gets the note's anchor id, or null (the default) for <c>footnote-</c> followed by the footnote's position in the flow, from 1. The
    /// marker's anchor is the id followed by <c>-ref</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty.</exception>
    /// <remarks>ISO 32000-2 §12.3.2.4 (named destinations).</remarks>
    public string? Id
    {
        get;
        init => field = value is { Length: 0 } ? throw new ArgumentException("An anchor id shall not be empty.", nameof(value)) : value;
    }

    private protected override string DefaultStructureType => "Link";

    /// <summary>The style of the marker: <paramref name="text"/> at 70% of its size, raised a third of its size (ISO 32000-2 §9.3.7).</summary>
    internal static TextStyle MarkerStyle(TextStyle text) => text.WithFontSize(text.FontSize * 0.7).WithRise(text.FontSize / 3);
}

/// <summary>How the footnotes of a flow are numbered and separated from the text above them. Instances are immutable.</summary>
/// <remarks>ISO 32000-2 §14.8.4.5 (<c>FENote</c>).</remarks>
public sealed class FootnoteStyle
{
    private FootnoteStyle(ListNumbering numbering, bool restart, Length separator)
    {
        Numbering = numbering;
        RestartEachPage = restart;
        Separator = separator;
    }

    /// <summary>Gets the default: decimal numbers through the flow, and a separator rule 72 points wide.</summary>
    public static FootnoteStyle Default { get; } = new(ListNumbering.Decimal, false, Length.Points(72));

    /// <summary>Gets how the footnotes are numbered: <see cref="ListNumbering.Decimal"/> by default; <see cref="ListNumbering.Bullet"/>
    /// is not a numbering and is refused.</summary>
    public ListNumbering Numbering { get; }

    /// <summary>Gets whether the numbering starts again from 1 on each page; false (the default) numbers through the flow.</summary>
    /// <remarks>The numbers then depend on pagination, so the flow is laid out again until they settle, as for page references.</remarks>
    public bool RestartEachPage { get; }

    /// <summary>Gets the width of the rule drawn above the notes of a page, from the left margin; 0 draws none.</summary>
    public Length Separator { get; }

    /// <summary>Returns a copy numbering the footnotes with <paramref name="numbering"/>.</summary>
    /// <param name="numbering">The numbering.</param>
    /// <returns>The new style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="numbering"/> is not defined, or is <see cref="ListNumbering.Bullet"/>.</exception>
    public FootnoteStyle WithNumbering(ListNumbering numbering) =>
        Enum.IsDefined(numbering) && numbering != ListNumbering.Bullet
            ? new(numbering, RestartEachPage, Separator)
            : throw new ArgumentOutOfRangeException(nameof(numbering), numbering, "Footnotes are numbered: decimal, alphabetic or Roman.");

    /// <summary>Returns a copy that numbers from 1 on each page, or through the flow.</summary>
    /// <param name="restart">True to start again on each page.</param>
    /// <returns>The new style.</returns>
    public FootnoteStyle WithRestartEachPage(bool restart) => new(Numbering, restart, Separator);

    /// <summary>Returns a copy whose separator rule is <paramref name="width"/> wide.</summary>
    /// <param name="width">The width; 0 for no rule.</param>
    /// <returns>The new style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not finite.</exception>
    public FootnoteStyle WithSeparator(Length width) =>
        new(Numbering, RestartEachPage, Length.Points(ImageBlock.NotNegative(width.ToPoints(), nameof(width))));

    /// <summary>The label of the footnote numbered <paramref name="number"/>.</summary>
    internal string Format(int number) => Numbering switch
    {
        ListNumbering.LowerAlpha => ListStyle.Alphabetic(number, 'a'),
        ListNumbering.UpperAlpha => ListStyle.Alphabetic(number, 'A'),
        ListNumbering.LowerRoman => ListStyle.Roman(number).ToLowerInvariant(),
        ListNumbering.UpperRoman => ListStyle.Roman(number),
        _ => number.ToString(CultureInfo.InvariantCulture),
    };
}

/// <summary>
/// The note of one <see cref="Footnote"/> in one render: an <c>FENote</c> holding its number as a label and its blocks, laid out at the foot
/// of a page. It is the note's anchor and structure owner.
/// </summary>
internal sealed class FootnoteBody : FlowBlock
{
    /// <summary>The space between the right edge of the number and the note's text, in points.</summary>
    private const double LabelGap = 4;

    public FootnoteBody(Footnote footnote, TextStyle labelStyle, string id)
        : base("FENote")
    {
        Footnote = footnote;
        LabelStyle = labelStyle;
        Id = id;
        Language = footnote.Language;
    }

    public Footnote Footnote { get; }

    /// <summary>The style of the number before the note: the style of the note's first paragraph, or the citing run's.</summary>
    public TextStyle LabelStyle { get; }

    internal override void Validate(int index)
    {
    }

    internal override ContentWidths MeasureWidths(FlowServices services) => new(0, 0);

    internal override void LayOut(FlowContext context)
    {
        string label = context.References?.FootnoteNumber(Footnote) ?? "?";
        double indent = Math.Max(LabelStyle.FontSize * 1.5, context.Services.Shaper.Measure(label, LabelStyle) + LabelGap);
        context.BeginBlock(this);
        context.PushIndent(indent);
        context.AddMarker(new ListMarker(this, label, LabelStyle, context.Indent, LabelGap));
        context.LayOutBlocks(Footnote.Blocks);
        if (context.HasPendingMarkers)
        {
            // A note with no line (only images or drawings at the top): the number stands at the top.
            context.PlaceMarkersAtTop();
        }

        context.PopIndent();
        context.EndBlock();
    }
}

/// <summary>The anchor of a footnote's marker: where the citing line starts. It is never laid out.</summary>
internal sealed class FootnoteReference : FlowBlock
{
    public FootnoteReference(string id)
        : base("Link")
    {
        Id = id;
    }

    internal override void Validate(int index)
    {
    }

    internal override ContentWidths MeasureWidths(FlowServices services) => new(0, 0);

    internal override void LayOut(FlowContext context)
    {
    }
}

/// <summary>A note (or the part of one) at the foot of the current page: its region's virtual page heights, the one drawn here, and the height it takes.</summary>
internal sealed record PageNote(FootnoteBody Body, double[] Heights, int Fragment, double Height);

/// <summary>A note continued on the pages after: its region's virtual page heights, the height of each part, and the next part to place.</summary>
internal sealed class CarriedNote(FootnoteBody body, double[] heights, double[] parts)
{
    public FootnoteBody Body { get; } = body;

    public double[] Heights { get; } = heights;

    public double[] Parts { get; } = parts;

    public int Next { get; set; }
}
