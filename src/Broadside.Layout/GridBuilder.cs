namespace Broadside.Layout.Flow;

/// <summary>The columns and cells of a <see cref="ContainerBuilder.Grid"/> in the document builder.</summary>
/// <remarks>ISO 32000-2 §14.8.4.4: each cell is tagged as one <c>Div</c> holding its content.</remarks>
public readonly ref struct GridBuilder
{
    private readonly BuildContext? _context;
    private readonly GridNode? _grid;

    internal GridBuilder(BuildContext context, GridNode grid)
    {
        _context = context;
        _grid = grid;
    }

    private GridNode Node
    {
        get
        {
            _ = BuildContext.Check(_context);
            return _grid!;
        }
    }

    /// <summary>Sets the columns, left to right: fixed (a <see cref="Length"/> converts to one), a percentage of the width, a proportional share, or sized to their content.</summary>
    /// <param name="columns">The column widths; at least one.</param>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty.</exception>
    public void Columns(params ReadOnlySpan<ColumnWidth> columns)
    {
        if (columns.IsEmpty)
        {
            throw new ArgumentException("A grid has at least one column.", nameof(columns));
        }

        Node.Columns = columns.ToArray();
    }

    /// <summary>Adds a cell at <paramref name="row"/> and <paramref name="column"/>, spanning <paramref name="rowSpan"/> rows and <paramref name="columnSpan"/> columns.</summary>
    /// <param name="row">The row, from 0.</param>
    /// <param name="column">The column, from 0.</param>
    /// <param name="build">Describes the cell's content.</param>
    /// <param name="rowSpan">The rows it spans; 1 by default.</param>
    /// <param name="columnSpan">The columns it spans; 1 by default.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is negative, or a span is less than 1.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="build"/> is null.</exception>
    public void Cell(int row, int column, Action<ContainerBuilder> build, int rowSpan = 1, int columnSpan = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfLessThan(rowSpan, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columnSpan, 1);
        ArgumentNullException.ThrowIfNull(build);
        GridNode grid = Node;
        var cell = new GridCellNode(row, column, rowSpan, columnSpan);
        grid.Cells.Add(cell);
        build(new ContainerBuilder(_context!, cell.Content));
    }

    /// <summary>Sets the space between rows and between columns; none by default.</summary>
    /// <param name="rowGap">The space between two rows.</param>
    /// <param name="columnGap">The space between two columns.</param>
    /// <exception cref="ArgumentOutOfRangeException">A gap is negative or not finite.</exception>
    public void Gap(Length rowGap, Length columnGap)
    {
        GridNode grid = Node;
        grid.RowGap = Length.Points(ImageBlock.NotNegative(rowGap.ToPoints(), nameof(rowGap)));
        grid.ColumnGap = Length.Points(ImageBlock.NotNegative(columnGap.ToPoints(), nameof(columnGap)));
    }
}

/// <summary>A grid's modifiers in the document builder: its spacing and pagination.</summary>
/// <remarks>ISO 32000-2 §14.8.4.4: each cell is tagged <c>Div</c>.</remarks>
public readonly ref struct GridElement
{
    private readonly BuildContext? _context;
    private readonly GridNode? _grid;

    internal GridElement(BuildContext context, GridNode grid)
    {
        _context = context;
        _grid = grid;
    }

    private GridNode Node
    {
        get
        {
            _ = BuildContext.Check(_context);
            return _grid!;
        }
    }

    /// <summary>Sets the space above the grid.</summary>
    /// <param name="space">The space.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is negative.</exception>
    public GridElement SpaceBefore(Length space)
    {
        Node.Local = (Node.Local ?? Style.Empty) with { SpaceBefore = space };
        return this;
    }

    /// <summary>Sets the space below the grid.</summary>
    /// <param name="space">The space.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is negative.</exception>
    public GridElement SpaceAfter(Length space)
    {
        Node.Local = (Node.Local ?? Style.Empty) with { SpaceAfter = space };
        return this;
    }

    /// <summary>Keeps the grid on one page when it fits on one.</summary>
    /// <returns>This builder.</returns>
    public GridElement KeepTogether()
    {
        Node.KeepTogether = true;
        return this;
    }

    /// <summary>Keeps the grid on the same page as the element after it.</summary>
    /// <returns>This builder.</returns>
    public GridElement KeepWithNext()
    {
        Node.KeepWithNext = true;
        return this;
    }
}

/// <summary>A float's modifiers in the document builder: the gap beside it and its pagination.</summary>
/// <remarks>ISO 32000-2 §14.8.4.4: the float is tagged as one <c>Div</c> where it was declared.</remarks>
public readonly ref struct FloatElement
{
    private readonly BuildContext? _context;
    private readonly FloatNode? _float;

    internal FloatElement(BuildContext context, FloatNode node)
    {
        _context = context;
        _float = node;
    }

    private FloatNode Node
    {
        get
        {
            _ = BuildContext.Check(_context);
            return _float!;
        }
    }

    /// <summary>Sets the space between the float and the text beside it; 12 points by default.</summary>
    /// <param name="gap">The gap.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative.</exception>
    public FloatElement Gap(Length gap)
    {
        Node.Gap = gap.ToPoints() >= 0 ? gap : throw new ArgumentOutOfRangeException(nameof(gap), gap, "The gap shall not be negative.");
        return this;
    }

    /// <summary>Keeps the float on the same page as the element after it.</summary>
    /// <returns>This builder.</returns>
    public FloatElement KeepWithNext()
    {
        Node.KeepWithNext = true;
        return this;
    }
}
