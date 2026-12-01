using System.Globalization;
using Broadside.Diagnostics;

namespace Broadside.Layout.Flow;

/// <summary>The side of the content area a <see cref="FloatBlock"/> sits on.</summary>
/// <remarks>ISO 32000-2 §14.8.4.4: the float is a grouping element wherever it sits.</remarks>
public enum FloatSide
{
    /// <summary>At the left edge; text flows to its right.</summary>
    Left,

    /// <summary>At the right edge; text flows to its left.</summary>
    Right,
}

/// <summary>
/// Blocks set at one side of the content area, such as an image or a call-out, with the text that follows flowing beside them: the float
/// is laid out at its width from the cursor, the paragraphs after it flow in the width it leaves (less <see cref="Gap"/>) until the cursor
/// passes its bottom, then return to the full width. The cursor does not move past the float itself.
/// </summary>
/// <remarks>
/// <para>
/// A float that does not fit below the cursor moves to the top of the next page, and the blocks after it fill the rest of this page
/// (<see cref="LayoutDiagnostics.FloatMovedToNextPage"/>); in a table cell or a column it starts the next page of its region instead. A
/// float wider than the content area is narrowed to it; one that leaves no room beside it, or is taller than a page, is laid out in the
/// flow like a group of its blocks, breaking across pages. A float declared while another on its side is still beside the text starts
/// below that one. A block other than a paragraph that starts beside a float keeps the narrowed width to its end. Floats do not nest.
/// </para>
/// <para>
/// ISO 32000-2 §14.8.4.4 (grouping structure types): tagged output makes the float one element of <see cref="FlowBlock.StructureType"/>
/// (<c>Div</c> by default; <c>Aside</c> suits a side note in the PDF 2.0 namespace) holding its blocks, where it was declared in reading
/// order, even when it is drawn on the next page.
/// </para>
/// </remarks>
public sealed class FloatBlock : FlowBlock
{
    private const double Tolerance = 1e-9;

    /// <summary>The height of a virtual page that never breaks.</summary>
    private const double Unbounded = 1e9;

    [ThreadStatic]
    private static int _depth;

    /// <summary>Creates a float of <paramref name="blocks"/>, <paramref name="width"/> points wide, at <paramref name="side"/>, tagged <c>Div</c>.</summary>
    /// <param name="side">The side of the content area.</param>
    /// <param name="width">The width in points.</param>
    /// <param name="blocks">The blocks, in order.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> is not defined, or <paramref name="width"/> is not positive and finite.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="blocks"/> or one of them is null.</exception>
    public FloatBlock(FloatSide side, double width, params IEnumerable<FlowBlock> blocks)
        : base("Div")
    {
        Side = Enum.IsDefined(side) ? side : throw new ArgumentOutOfRangeException(nameof(side), side, "Unknown float side.");
        Width = ImageBlock.Positive(width, nameof(width));
        Blocks = BlockGroup.Copy(blocks, nameof(blocks));
    }

    /// <summary>The side of the content area.</summary>
    public FloatSide Side { get; }

    /// <summary>The width in points before any narrowing to the content area.</summary>
    public double Width { get; }

    /// <summary>The blocks, in order.</summary>
    public IReadOnlyList<FlowBlock> Blocks { get; }

    /// <summary>The space between the float and the text beside it, in points; 12 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double Gap
    {
        get;
        init => field = ImageBlock.NotNegative(value, nameof(value));
    } = 12;

    internal override void ValidateVertical(int index) =>
        throw new ArgumentException($"Float {index} is in a vertical section; floats are not supported in vertical writing. Put it in a horizontal section.");

    internal override void Validate(int index)
    {
        _depth++;
        try
        {
            if (_depth > 1)
            {
                throw new ArgumentException($"Block {index} has a float inside a float; floats do not nest.");
            }

            foreach (FlowBlock block in Blocks)
            {
                block.Validate(index);
            }
        }
        finally
        {
            _depth--;
        }
    }

    internal override ContentWidths MeasureWidths(FlowServices services) => new(Width, Width);

    internal override void LayOut(FlowContext context)
    {
        // A page is open from here on, so the content area is known even for the first block of the flow.
        context.EnsureRoom(0);
        context.ClearFloats(Side);
        double width = Math.Min(Width, context.Width);
        if (width + Gap >= context.Width - Tolerance)
        {
            // Nothing could flow beside it.
            LayOutInFlow(context, width);
            return;
        }

        double height = Measure(context, width);
        double page = context.AtPageTop ? context.CursorY - context.Bottom : context.NextPageHeight;
        if (height > page + Tolerance)
        {
            LayOutInFlow(context, width);
            return;
        }

        if (context.CursorY - height < context.Bottom - Tolerance && !context.AtPageTop)
        {
            if (context.IsRegion)
            {
                context.BreakPage();
            }
            else
            {
                if (context.Drawing)
                {
                    context.Diagnostics.Add(new Diagnostic(
                        LayoutDiagnostics.FloatMovedToNextPage.Name,
                        LayoutDiagnostics.FloatMovedToNextPage.DefaultSeverity,
                        string.Create(CultureInfo.InvariantCulture, $"A float {height:0.##} points tall did not fit below the cursor on page {context.PageNumber}; it moved to the top of the next page and the text after it fills the rest of the page.")));
                }

                context.DeferFloat(this);
                return;
            }
        }

        Place(context, width, height);
    }

    /// <summary>Places the float at the top of a page it was moved to.</summary>
    internal void PlaceAtTop(FlowContext context)
    {
        double width = Math.Min(Width, context.Width);
        Place(context, width, Measure(context, width));
    }

    /// <summary>Draws the float at the cursor, or below a float placed at the top of the page on its side, and lets the text flow beside it.</summary>
    private void Place(FlowContext context, double width, double height)
    {
        double top = context.FloatBottom(Side);
        double x = Side == FloatSide.Left ? context.Left : context.Right - width;
        context.BeginBlock(this);
        using (var region = new FlowContext(context, x, x + width, top, [Unbounded], 0))
        {
            region.LayOutBlocks(Blocks);
        }

        context.EndBlock();
        context.AddFloat(Side, width + Gap, top, top - height);
    }

    /// <summary>The height of the float's blocks laid out <paramref name="width"/> wide.</summary>
    private double Measure(FlowContext context, double width)
    {
        using var region = new FlowContext(context, 0, width, 0, [Unbounded], -1);
        region.LayOutBlocks(Blocks);
        region.ClearFloats();
        return -region.ContentBottom;
    }

    /// <summary>Lays the float's blocks out in the flow, <paramref name="width"/> wide at its side, breaking across pages.</summary>
    private void LayOutInFlow(FlowContext context, double width)
    {
        double rest = Math.Max(0, context.Width - width);
        context.BeginBlock(this);
        context.PushIndent(Side == FloatSide.Right ? rest : 0);
        context.PushRightIndent(Side == FloatSide.Left ? rest : 0);
        context.LayOutBlocks(Blocks);
        context.PopRightIndent();
        context.PopIndent();
        context.EndBlock();
    }
}
