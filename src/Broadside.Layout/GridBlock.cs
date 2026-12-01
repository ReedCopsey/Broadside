namespace Broadside.Layout.Flow;

/// <summary>
/// One cell of a <see cref="GridBlock"/>: blocks placed at a row and column of the grid, spanning <see cref="RowSpan"/> rows and
/// <see cref="ColumnSpan"/> columns.
/// </summary>
/// <remarks>ISO 32000-2 §14.8.4.4: tagged as one grouping element (<c>Div</c> by default) holding its blocks.</remarks>
public sealed class GridCell
{
    /// <summary>Creates a cell at <paramref name="row"/> and <paramref name="column"/> holding <paramref name="blocks"/>.</summary>
    /// <param name="row">The row, from 0.</param>
    /// <param name="column">The column, from 0.</param>
    /// <param name="blocks">The blocks, in order.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is negative.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="blocks"/> or one of them is null.</exception>
    public GridCell(int row, int column, params IEnumerable<FlowBlock> blocks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        Row = row;
        Column = column;
        Blocks = BlockGroup.Copy(blocks, nameof(blocks));
    }

    /// <summary>The row the cell starts in, from 0.</summary>
    public int Row { get; }

    /// <summary>The column the cell starts in, from 0.</summary>
    public int Column { get; }

    /// <summary>The blocks, in order.</summary>
    public IReadOnlyList<FlowBlock> Blocks { get; }

    /// <summary>The number of rows the cell spans; 1 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int RowSpan
    {
        get;
        init => field = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A cell spans at least one row.");
    } = 1;

    /// <summary>The number of columns the cell spans; 1 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int ColumnSpan
    {
        get;
        init => field = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A cell spans at least one column.");
    } = 1;
}

/// <summary>
/// Blocks placed on a two-dimensional grid, such as the tiles of a dashboard or the fields of a form: columns sized like a table's
/// (<see cref="ColumnWidth"/>), each row as tall as its tallest cell, cells placed at a row and column and spanning rows and columns. The
/// grid breaks between rows across pages; a row taller than a page splits, and rows joined by a row span stay on one page when they fit
/// on one. It has the semantics of a layout, not of a table.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §14.8.4.4 (grouping structure types): tagged output makes each cell one element of <see cref="FlowBlock.StructureType"/>
/// (<c>Div</c> by default) holding its blocks, row by row and left to right, and never a <c>Table</c>, so assistive technology does not
/// announce a table. The grid itself adds no element, and no anchor (<see cref="FlowBlock.Id"/>) is recorded for it.
/// </para>
/// <para>
/// Widths: fixed and percentage columns take their points or their percentage of the content width (gaps included), content-sized
/// (<see cref="ColumnWidth.Auto"/>) columns their content's width, and proportional columns share what is left by weight, as a
/// <see cref="Table"/>'s columns do. Gaps are fixed.
/// </para>
/// </remarks>
public sealed class GridBlock : FlowBlock
{
    /// <summary>Creates a grid of <paramref name="columns"/> holding <paramref name="cells"/>, each cell tagged <c>Div</c>.</summary>
    /// <param name="columns">The column widths, left to right; at least one.</param>
    /// <param name="cells">The cells, in any order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/>, <paramref name="cells"/> or a cell is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty.</exception>
    public GridBlock(IEnumerable<ColumnWidth> columns, params IEnumerable<GridCell> cells)
        : base("Div")
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(cells);
        ColumnWidth[] widths = [.. columns];
        if (widths.Length == 0)
        {
            throw new ArgumentException("A grid has at least one column.", nameof(columns));
        }

        GridCell[] array = [.. cells];
        foreach (GridCell cell in array)
        {
            ArgumentNullException.ThrowIfNull(cell, nameof(cells));
        }

        Columns = widths;
        Cells = array;
    }

    /// <summary>The column widths, left to right.</summary>
    public IReadOnlyList<ColumnWidth> Columns { get; }

    /// <summary>The cells, in the order given.</summary>
    public IReadOnlyList<GridCell> Cells { get; }

    /// <summary>The space between two rows in points; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double RowGap
    {
        get;
        init => field = ImageBlock.NotNegative(value, nameof(value));
    }

    /// <summary>The space between two columns in points; 0 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double ColumnGap
    {
        get;
        init => field = ImageBlock.NotNegative(value, nameof(value));
    }

    /// <summary>The space above in points, dropped at the top of a page.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double SpaceBefore
    {
        get;
        init => field = ImageBlock.NotNegative(value, nameof(value));
    }

    /// <summary>The space below in points.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double SpaceAfter
    {
        get;
        init => field = ImageBlock.NotNegative(value, nameof(value));
    }

    /// <summary>The number of rows: below the lowest cell's last row.</summary>
    public int RowCount
    {
        get
        {
            int rows = 0;
            foreach (GridCell cell in Cells)
            {
                rows = Math.Max(rows, cell.Row + cell.RowSpan);
            }

            return rows;
        }
    }

    /// <summary>The table this grid lays out as, built on first use: gap columns and rows between the grid's, filler cells before cells that start further right.</summary>
    private Table AsTable => field ??= BuildTable();

    internal override void Validate(int index)
    {
        int rows = RowCount;
        var occupied = new bool[rows][];
        for (int row = 0; row < rows; row++)
        {
            occupied[row] = new bool[Columns.Count];
        }

        for (int position = 0; position < Cells.Count; position++)
        {
            GridCell cell = Cells[position];
            string where = $"Cell {position} (row {cell.Row}, column {cell.Column}) of the grid of block {index}";
            if (cell.Column + cell.ColumnSpan > Columns.Count)
            {
                throw new ArgumentException($"{where} spans past the grid's {Columns.Count} columns.");
            }

            for (int row = cell.Row; row < cell.Row + cell.RowSpan; row++)
            {
                for (int column = cell.Column; column < cell.Column + cell.ColumnSpan; column++)
                {
                    if (occupied[row][column])
                    {
                        throw new ArgumentException($"{where} overlaps another cell.");
                    }

                    occupied[row][column] = true;
                }
            }
        }

        foreach (GridCell cell in Cells)
        {
            foreach (FlowBlock block in cell.Blocks)
            {
                block.Validate(index);
            }
        }
    }

    internal override ContentWidths MeasureWidths(FlowServices services) => AsTable.MeasureWidths(services);

    internal override void LayOut(FlowContext context) => AsTable.LayOut(context);

    /// <summary>
    /// The table the grid lays out as: grid column <c>c</c> is table column <c>2c</c> with a fixed gap column between two, grid row <c>r</c>
    /// table row <c>2r</c> with an empty gap row of <see cref="RowGap"/> between two (both left out when the gap is 0). Each table row holds
    /// its cells left to right, an empty filler cell in every free slot before one, since a table places a row's cells one after the other.
    /// </summary>
    private Table BuildTable()
    {
        int columnStep = ColumnGap > 0 ? 2 : 1;
        int rowStep = RowGap > 0 ? 2 : 1;
        int rows = RowCount;
        int tableColumns = ((Columns.Count - 1) * columnStep) + 1;
        int tableRows = rows == 0 ? 0 : ((rows - 1) * rowStep) + 1;
        var widths = new ColumnWidth[tableColumns];
        for (int column = 0; column < tableColumns; column++)
        {
            widths[column] = column % columnStep == 0 ? Columns[column / columnStep] : ColumnWidth.Fixed(ColumnGap);
        }

        var starts = new GridCell?[tableRows][];
        var covered = new bool[tableRows][];
        for (int row = 0; row < tableRows; row++)
        {
            starts[row] = new GridCell?[tableColumns];
            covered[row] = new bool[tableColumns];
        }

        foreach (GridCell cell in Cells)
        {
            int row = cell.Row * rowStep;
            int column = cell.Column * columnStep;
            starts[row][column] = cell;
            int rowEnd = row + ((cell.RowSpan - 1) * rowStep) + 1;
            int columnEnd = column + ((cell.ColumnSpan - 1) * columnStep) + 1;
            for (int spanned = row; spanned < rowEnd; spanned++)
            {
                for (int across = column; across < columnEnd; across++)
                {
                    covered[spanned][across] = true;
                }
            }
        }

        var table = new Table(widths)
        {
            Style = TableStyle.Default.WithPadding(new CellPadding(0)).WithBorder(TableBorder.None).WithRepeatHeaderRows(false).WithKeepRowsTogether(true),
            SpaceBefore = SpaceBefore,
            SpaceAfter = SpaceAfter,
            GridCellType = StructureType,
        };
        for (int row = 0; row < tableRows; row++)
        {
            var cells = new List<TableCell>();
            int fillers = 0;
            for (int column = 0; column < tableColumns; column++)
            {
                if (starts[row][column] is { } cell)
                {
                    for (; fillers > 0; fillers--)
                    {
                        cells.Add(new TableCell());
                    }

                    cells.Add(new TableCell(cell.Blocks)
                    {
                        RowSpan = ((cell.RowSpan - 1) * rowStep) + 1,
                        ColumnSpan = ((cell.ColumnSpan - 1) * columnStep) + 1,
                    });
                    column += ((cell.ColumnSpan - 1) * columnStep) + 1 - 1;
                }
                else if (!covered[row][column])
                {
                    fillers++;
                }
            }

            table.Add(new TableRow(cells) { MinHeight = row % rowStep == 0 ? 0 : RowGap });
        }

        return table;
    }
}
