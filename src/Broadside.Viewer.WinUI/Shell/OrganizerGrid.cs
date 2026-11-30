namespace Broadside.Viewer.WinUI;

/// <summary>
/// The geometry of a <c>PdfPageOrganizer</c>'s thumbnail grid, free of Uno so the tests run it: how many columns fit, where each
/// thumbnail and each gap between thumbnails is, which page or gap a point is over, and which pages are on screen. Gap
/// <c>g</c> is the place before page <c>g</c> (<see cref="PageCount"/> is after the last page), as <see cref="PageOrganizer.Move"/>
/// and <see cref="PageOrganizer.InsertBlank"/> count them.
/// </summary>
/// <remarks>ISO 32000-2 §7.7.3 (the page tree the grid shows in order). Issue #654.</remarks>
internal sealed class OrganizerGrid(double cellWidth, double cellHeight, double gap, double padding)
{
    /// <summary>Gets a thumbnail cell's width.</summary>
    public double CellWidth { get; } = cellWidth;

    /// <summary>Gets a thumbnail cell's height (the image and its label).</summary>
    public double CellHeight { get; } = cellHeight;

    /// <summary>Gets the space between cells, where the insert buttons and the drop indicator sit.</summary>
    public double Gap { get; } = gap;

    /// <summary>Gets the space around the cells (at least <see cref="Gap"/>, so the gap before a row's first page has room).</summary>
    public double Padding { get; } = padding;

    /// <summary>Gets the number of columns.</summary>
    public int Columns { get; private set; } = 1;

    /// <summary>Gets the number of pages.</summary>
    public int PageCount { get; private set; }

    /// <summary>Gets the number of rows.</summary>
    public int Rows => (PageCount + Columns - 1) / Columns;

    /// <summary>Gets the width the cells take.</summary>
    public double ContentWidth => (Padding * 2) + (Columns * CellWidth) + ((Columns - 1) * Gap);

    /// <summary>Gets the height the cells take.</summary>
    public double ContentHeight => Rows == 0 ? 0 : (Padding * 2) + (Rows * CellHeight) + ((Rows - 1) * Gap);

    private double PitchX => CellWidth + Gap;

    private double PitchY => CellHeight + Gap;

    /// <summary>Fits the grid to a width and a page count: as many columns as fit, at least one.</summary>
    /// <param name="width">The width available.</param>
    /// <param name="pageCount">The number of pages.</param>
    /// <returns>Whether the columns or the page count changed.</returns>
    public bool Update(double width, int pageCount)
    {
        int columns = double.IsFinite(width) && width > 0 ? Math.Max(1, (int)Math.Floor((width - (Padding * 2) + Gap) / PitchX)) : Columns;
        pageCount = Math.Max(0, pageCount);
        bool changed = columns != Columns || pageCount != PageCount;
        Columns = columns;
        PageCount = pageCount;
        return changed;
    }

    /// <summary>Returns a page's cell.</summary>
    /// <param name="page">The zero-based page.</param>
    /// <returns>Its bounds, from the grid's top-left.</returns>
    public LayoutRectangle CellBounds(int page) =>
        new(Padding + (page % Columns * PitchX), Padding + (page / Columns * PitchY), CellWidth, CellHeight);

    /// <summary>Returns the page whose cell is under a point, or -1.</summary>
    /// <param name="x">The point's x, from the grid's left.</param>
    /// <param name="y">The point's y, from the grid's top.</param>
    /// <returns>The zero-based page, or -1 over a gap or past the last page.</returns>
    public int HitTest(double x, double y)
    {
        double cx = x - Padding;
        double cy = y - Padding;
        if (cx < 0 || cy < 0)
        {
            return -1;
        }

        int column = (int)(cx / PitchX);
        int row = (int)(cy / PitchY);
        if (column >= Columns || cx - (column * PitchX) > CellWidth || cy - (row * PitchY) > CellHeight)
        {
            return -1;
        }

        int page = (row * Columns) + column;
        return page < PageCount ? page : -1;
    }

    /// <summary>Returns the gap nearest a point: where pages dropped there go (the row under the point, the cell edge nearest it).</summary>
    /// <param name="x">The point's x, from the grid's left.</param>
    /// <param name="y">The point's y, from the grid's top.</param>
    /// <returns>A gap index from 0 to <see cref="PageCount"/>.</returns>
    public int GapAt(double x, double y)
    {
        if (PageCount == 0)
        {
            return 0;
        }

        int row = Math.Clamp((int)Math.Floor((y - Padding + (Gap / 2)) / PitchY), 0, Rows - 1);
        int column = Math.Clamp((int)Math.Floor(((x - Padding + (Gap / 2)) / PitchX) + 0.5), 0, Columns);
        return Math.Clamp((row * Columns) + column, 0, PageCount);
    }

    /// <summary>
    /// Returns where a gap is drawn (its insert button, the drop indicator): a strip as tall as a cell, centered in the space before
    /// page <paramref name="gapIndex"/>, or after the last page for <see cref="PageCount"/>.
    /// </summary>
    /// <param name="gapIndex">A gap index from 0 to <see cref="PageCount"/>.</param>
    /// <returns>The strip, <see cref="Gap"/> wide.</returns>
    public LayoutRectangle GapBounds(int gapIndex)
    {
        gapIndex = Math.Clamp(gapIndex, 0, PageCount);
        if (gapIndex == PageCount && PageCount > 0)
        {
            LayoutRectangle last = CellBounds(PageCount - 1);
            return new LayoutRectangle(last.Right, last.Y, Gap, CellHeight);
        }

        LayoutRectangle cell = CellBounds(gapIndex);
        return new LayoutRectangle(cell.X - Gap, cell.Y, Gap, CellHeight);
    }

    /// <summary>Returns the pages whose rows a vertical range shows, with a row of margin either side.</summary>
    /// <param name="offset">The scroll offset: the top of the range.</param>
    /// <param name="height">The range's height.</param>
    /// <returns>The first page and how many pages; zero pages for an empty grid.</returns>
    public (int First, int Count) VisiblePages(double offset, double height)
    {
        if (PageCount == 0)
        {
            return (0, 0);
        }

        int firstRow = Math.Clamp((int)Math.Floor((offset - Padding) / PitchY) - 1, 0, Rows - 1);
        int lastRow = Math.Clamp((int)Math.Floor((offset + Math.Max(height, 0) - Padding) / PitchY) + 1, firstRow, Rows - 1);
        int first = firstRow * Columns;
        int end = Math.Min(PageCount, (lastRow + 1) * Columns);
        return (first, end - first);
    }

    /// <summary>
    /// Returns the scroll offset after one step of the scrolling a drag near the top or bottom edge does
    /// (<see cref="PageOrganizer.GetAutoScrollStep"/>), kept between the top and the end of the content.
    /// </summary>
    /// <param name="offset">The scroll offset now.</param>
    /// <param name="pointer">The pointer's y in the viewport (it may be outside).</param>
    /// <param name="viewport">The viewport's height.</param>
    /// <param name="scrollable">The largest offset: the content's height less the viewport's.</param>
    /// <returns>The new offset; <paramref name="offset"/> when the pointer is not near an edge or the grid cannot scroll further.</returns>
    public static double AutoScroll(double offset, double pointer, double viewport, double scrollable) =>
        Math.Clamp(offset + PageOrganizer.GetAutoScrollStep(pointer, viewport), 0, Math.Max(0, scrollable));

    /// <summary>Returns a page's label (ISO 32000-2 §12.4.2) as the organizer read it, or the page's number without an organizer.</summary>
    /// <param name="organizer">The organizer, or <see langword="null"/>.</param>
    /// <param name="page">The zero-based page.</param>
    /// <returns>The label.</returns>
    public static string Label(PageOrganizer? organizer, int page) =>
        organizer?.GetPageLabel(page) ?? (page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Returns the accessible name of a gap's insert button, naming the page by its label.</summary>
    /// <param name="organizer">The organizer, or <see langword="null"/>.</param>
    /// <param name="gapIndex">A gap index from 0 to <paramref name="pageCount"/>.</param>
    /// <param name="pageCount">The number of pages.</param>
    /// <param name="viewer">The view whose strings table and culture name the gap (#665); <see langword="null"/> for English.</param>
    /// <returns>The name.</returns>
    public static string GapName(PageOrganizer? organizer, int gapIndex, int pageCount, IDocumentViewer? viewer = null) => gapIndex < pageCount
        ? ViewerStrings.Resolve(viewer?.Strings, "organizer.gap.before", viewer?.Culture, Label(organizer, gapIndex))
        : ViewerStrings.Resolve(viewer?.Strings, "organizer.gap.after", viewer?.Culture, Label(organizer, pageCount - 1));

    /// <summary>
    /// Returns the pages a drag that starts on <paramref name="pressed"/> moves: the selection when the page is in it, the page alone
    /// otherwise; in page order.
    /// </summary>
    /// <param name="selected">The selected pages.</param>
    /// <param name="pressed">The page the drag started on.</param>
    /// <returns>The pages to move.</returns>
    public static int[] PagesToMove(IReadOnlySet<int> selected, int pressed) =>
        selected.Contains(pressed) ? [.. selected.Order()] : [pressed];

    /// <summary>
    /// Carries the thumbnails drawn before a change of the page list over to the pages' new indices: a page that moved keeps its
    /// image, an inserted page has none. A change that keeps every page where it was (a rotation, or its undo) drops every image,
    /// since <see cref="PagesChangedEventArgs"/> does not say which page looks different.
    /// </summary>
    /// <typeparam name="T">The image type.</typeparam>
    /// <param name="images">The images by old page index (<see langword="null"/> where none was drawn).</param>
    /// <param name="change">The change.</param>
    /// <returns>The images by new page index.</returns>
    public static T?[] Remap<T>(IReadOnlyList<T?> images, PagesChangedEventArgs change)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(change);
        var remapped = new T?[change.PageCount];
        IReadOnlyList<int> map = change.OldToNew;
        bool same = map.Count == change.PageCount;
        for (int old = 0; old < map.Count && same; old++)
        {
            same = map[old] == old;
        }

        if (same)
        {
            return remapped;
        }

        for (int old = 0; old < images.Count && old < map.Count; old++)
        {
            if ((uint)map[old] < (uint)remapped.Length)
            {
                remapped[map[old]] = images[old];
            }
        }

        return remapped;
    }
}
