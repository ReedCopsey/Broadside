using Broadside.Forms;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>
/// Reorders, rotates, inserts, deletes and extracts the pages of a session's document, as a thumbnail grid's page organizer does: each
/// operation edits the live page tree inside <see cref="DocumentSession.BeginEdit"/>, records one undoable step in the
/// <see cref="EditHistory"/> when one is given, and raises <see cref="PagesChanged"/> (and <see cref="DocumentSession.PagesChanged"/>)
/// after it, as undoing and redoing it do.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.7.3 (the page tree): pages are moved with <see cref="PdfPageCollection.Move"/>, removed with
/// <see cref="PdfPageCollection.RemoveAt"/> and put back by their reference with <see cref="PdfPageCollection.Insert(int, CosReference)"/>,
/// so a page keeps its page object through every operation and its undo, and the attributes it inherits from intermediate page tree
/// nodes (§7.7.3.4: <c>Resources</c>, <c>MediaBox</c>, <c>CropBox</c>, <c>Rotate</c>) become its own. A rotation writes the page's own
/// <c>Rotate</c> (Table 31); its undo writes back the entry as it was. Pages inserted from another document are copied with one
/// <see cref="PdfObjectCopier"/> per insertion, so what they share is copied once.
/// </para>
/// <para>
/// Page labels (§12.4.2) are not renumbered: they follow page indices. Outline items, links and named destinations that show a deleted
/// page are left as they are and reported when the document is saved (<c>DestinationPageRemoved</c>); structure elements whose
/// <c>Pg</c> is a deleted page stay too. <see cref="Warning"/> is raised before a change that invalidates the document's signatures and
/// before a deletion in a tagged document. A remote document's pages are not edited (<see cref="CanEdit"/>).
/// </para>
/// <para>
/// Leniency: an operation the page tree refuses (a tree the reader repaired, a change made outside the organizer) returns
/// <see langword="false"/> and leaves the document as it was; the library's diagnostics stand. Like the document, the organizer is
/// single-threaded: use it on the UI thread. Issue #654.
/// </para>
/// </remarks>
public sealed class PageOrganizer : IDisposable
{
    private const double AutoScrollEdge = 48; // how near an edge a drag starts scrolling, in device-independent pixels
    private const double AutoScrollMaxStep = 20; // the step at the very edge (and past it)
    private readonly EditHistory? _history;
    private readonly HashSet<int> _selected = [];
    private int _anchor = -1; // where a range selection starts
    private int _focus = -1; // the page the keyboard moves from
    private int _labelsRead; // counts the reads of the page labels, so an older read never replaces a newer one
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="PageOrganizer"/> class.</summary>
    /// <param name="session">The session whose document's pages are organized.</param>
    /// <param name="history">The history each operation is recorded in, so it can be undone; <see langword="null"/> records nothing.</param>
    /// <exception cref="ArgumentException"><paramref name="history"/> belongs to another session.</exception>
    public PageOrganizer(DocumentSession session, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (history is not null && !ReferenceEquals(history.Session, session))
        {
            throw new ArgumentException("The edit history belongs to another session.", nameof(history));
        }

        Session = session;
        _history = history;
        session.PagesChanged += OnPagesChanged;
        _ = ReadLabelsAsync();
    }

    /// <summary>Raised after every change of the page list: an operation of the organizer, or the undo or redo of one.</summary>
    public event EventHandler<PagesChangedEventArgs>? PagesChanged;

    /// <summary>Raised when <see cref="Selected"/> changes.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>
    /// Raised before a change the user may not expect the consequences of: one that invalidates the document's signatures, or a
    /// deletion that leaves structure elements without their page. Set <see cref="PageOrganizerWarningEventArgs.Cancel"/> to refuse the
    /// change (the operation then returns <see langword="false"/>).
    /// </summary>
    public event EventHandler<PageOrganizerWarningEventArgs>? Warning;

    /// <summary>
    /// Raised when <see cref="Labels"/> has been read: once after the organizer is created, and again after each change of the page
    /// list (labels follow page indices, so the pages a change brought or took change the labels of the pages after them).
    /// </summary>
    public event EventHandler? LabelsChanged;

    /// <summary>Gets the session.</summary>
    public DocumentSession Session { get; }

    /// <summary>Gets the number of pages.</summary>
    public int PageCount => Session.PageCount;

    /// <summary>Gets the selected pages, by index; kept on the same pages as they move, and dropped as they are deleted.</summary>
    public IReadOnlySet<int> Selected => _selected;

    /// <summary>Gets the page the keyboard moves from (the last page chosen), or -1: a shell draws its focus ring there.</summary>
    public int FocusedPage => _focus;

    /// <summary>
    /// Gets a value indicating whether the pages can be edited: not for a remote document (whose pages are fetched as they are needed),
    /// nor once the session is closed.
    /// </summary>
    public bool CanEdit => !_disposed && !Session.IsRemote && !Session.IsClosed;

    /// <summary>
    /// Gets the page labels as last read (<see cref="LabelsChanged"/>), or <see langword="null"/> until they are: what
    /// <see cref="GetPageLabel"/> shows.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.4.2.</remarks>
    public PageLabelTable? Labels { get; private set; }

    /// <summary>
    /// Returns how far, and which way, a thumbnail grid scrolls at each step of a drag whose pointer is at <paramref name="position"/>
    /// along a viewport <paramref name="length"/> long, the same in every shell: nothing in the middle, then faster the nearer the
    /// pointer is to an edge (or the further past it), toward that edge.
    /// </summary>
    /// <param name="position">The pointer's position along the scrolling axis, from the viewport's start (it may be outside).</param>
    /// <param name="length">The viewport's length along that axis.</param>
    /// <returns>The step, in the viewport's units: negative toward the start, positive toward the end, 0 to stay.</returns>
    public static double GetAutoScrollStep(double position, double length)
    {
        if (!(length > 0) || !double.IsFinite(position))
        {
            return 0;
        }

        double edge = Math.Min(AutoScrollEdge, length / 4);
        if (position < edge)
        {
            return -AutoScrollMaxStep * Math.Min(1, (edge - position) / edge);
        }

        if (position > length - edge)
        {
            return AutoScrollMaxStep * Math.Min(1, (position - (length - edge)) / edge);
        }

        return 0;
    }

    /// <summary>Returns a page's label, or its one-based number while the labels are being read or when the document defines none.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <returns>The label, such as "iv" or "A-3"; "3" for the third page of a document without labels.</returns>
    /// <remarks>ISO 32000-2 §12.4.2, Table 161.</remarks>
    public string GetPageLabel(int pageIndex) =>
        Labels is { HasLabels: true } labels && (uint)pageIndex < (uint)labels.Count
            ? labels.GetLabel(pageIndex)
            : (pageIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Selects a page, as a click on its thumbnail does.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="extend">Adds the page to the selection, or takes it out when it is in (a Ctrl or Cmd click).</param>
    /// <param name="range">Selects every page from the last page selected to this one (a Shift click).</param>
    /// <exception cref="ArgumentOutOfRangeException">The page does not exist.</exception>
    public void Select(int pageIndex, bool extend = false, bool range = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        if (range && _anchor >= 0 && _anchor < PageCount)
        {
            if (!extend)
            {
                _selected.Clear();
            }

            for (int page = Math.Min(_anchor, pageIndex); page <= Math.Max(_anchor, pageIndex); page++)
            {
                _selected.Add(page);
            }

            _focus = pageIndex;
        }
        else if (extend)
        {
            if (!_selected.Remove(pageIndex))
            {
                _selected.Add(pageIndex);
            }

            _anchor = _focus = pageIndex;
        }
        else
        {
            _selected.Clear();
            _selected.Add(pageIndex);
            _anchor = _focus = pageIndex;
        }

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Clears the selection.</summary>
    public void ClearSelection()
    {
        _anchor = _focus = -1;
        if (_selected.Count > 0)
        {
            _selected.Clear();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Moves pages, as a drag and drop of their thumbnails does: they end up together, in page order, at the drop point.</summary>
    /// <param name="pages">The pages to move.</param>
    /// <param name="toIndex">
    /// Where they go, as a gap between the pages as they are now: before the page at <paramref name="toIndex"/>, or after the last page
    /// for <see cref="PageCount"/>.
    /// </param>
    /// <returns>Whether the pages moved: <see langword="false"/> when they were already there, or the page tree refused the change.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A page or the drop point does not exist.</exception>
    /// <remarks>ISO 32000-2 §7.7.3. Undone by the inverse move.</remarks>
    public bool Move(IReadOnlyList<int> pages, int toIndex)
    {
        int[] moved = Check(pages);
        ArgumentOutOfRangeException.ThrowIfNegative(toIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(toIndex, PageCount);
        int count = PageCount;
        var movedSet = new HashSet<int>(moved);
        var order = new List<int>(count);
        for (int page = 0; page < toIndex; page++)
        {
            if (!movedSet.Contains(page))
            {
                order.Add(page);
            }
        }

        order.AddRange(moved);
        for (int page = toIndex; page < count; page++)
        {
            if (!movedSet.Contains(page))
            {
                order.Add(page);
            }
        }

        bool same = true;
        for (int i = 0; i < count && same; i++)
        {
            same = order[i] == i;
        }

        if (same || !CanEdit || !Confirm(deleting: false))
        {
            return false;
        }

        return Run(new MoveStep(Session, Name("Move page", moved.Length), Dictionaries(), [.. order]));
    }

    /// <summary>Rotates pages by quarter turns, writing each page's own <c>Rotate</c>.</summary>
    /// <param name="pages">The pages to rotate.</param>
    /// <param name="quarterTurns">Quarter turns clockwise: 1 turns a page 90 degrees clockwise, -1 counterclockwise.</param>
    /// <returns>Whether the pages were rotated: <see langword="false"/> for no turn, or when the change was refused.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A page does not exist.</exception>
    /// <remarks>ISO 32000-2 §7.7.3.3, Table 31 (<c>Rotate</c>). Undone by writing back the entries as they were.</remarks>
    public bool Rotate(IReadOnlyList<int> pages, int quarterTurns)
    {
        int[] rotated = Check(pages);
        if (((quarterTurns % 4) + 4) % 4 == 0 || !CanEdit || !Confirm(deleting: false))
        {
            return false;
        }

        return Run(new RotateStep(Session, Name("Rotate page", rotated.Length), rotated, quarterTurns));
    }

    /// <summary>Deletes pages. Every page cannot be deleted: a document keeps at least one.</summary>
    /// <param name="pages">The pages to delete.</param>
    /// <returns>Whether the pages were deleted: <see langword="false"/> when they are every page, or when the change was refused.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A page does not exist.</exception>
    /// <remarks>
    /// ISO 32000-2 §7.7.3 and §7.3.10. Each page's reference and index are kept; undoing puts the page object back under the same
    /// reference (<see cref="PdfPageCollection.Insert(int, CosReference)"/>), so destinations that show it find it again.
    /// </remarks>
    public bool Delete(IReadOnlyList<int> pages)
    {
        int[] deleted = Check(pages);
        if (deleted.Length >= PageCount || !CanEdit || !Confirm(deleting: true))
        {
            return false;
        }

        return Run(new PageSetStep(Session, Name("Delete page", deleted.Length), Entries(deleted), present: true));
    }

    /// <summary>Inserts an empty page.</summary>
    /// <param name="atIndex">The new page's index: 0 before the first page, <see cref="PageCount"/> after the last.</param>
    /// <param name="mediaBox">The page's size, or <see langword="null"/> for the media box of the page before it (the first page's for index 0).</param>
    /// <returns>The new page's index, or -1 when the change was refused.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="atIndex"/> is negative or greater than <see cref="PageCount"/>.</exception>
    /// <remarks>ISO 32000-2 §7.7.3.3, Table 31. Undone by removing the page.</remarks>
    public int InsertBlank(int atIndex, PdfRectangle? mediaBox = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(atIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(atIndex, PageCount);
        if (!CanEdit || !Confirm(deleting: false))
        {
            return -1;
        }

        PdfPageCollection pages = Session.Document.Pages;
        PdfRectangle box = mediaBox
            ?? (pages.Count == 0 ? new PdfRectangle(0, 0, 612, 792) : pages[Math.Max(0, Math.Min(atIndex - 1, pages.Count - 1))].MediaBox);
        return Insert(atIndex, "Insert page", () => [pages.Insert(atIndex, box)]) > 0 ? atIndex : -1;
    }

    /// <summary>Inserts copies of another document's pages, as merging in a file does.</summary>
    /// <param name="source">The document to copy from; it is only read (a remote one's pages are fetched first).</param>
    /// <param name="pages">The source's pages to copy, such as <c>..</c> for all of them.</param>
    /// <param name="atIndex">Where the first copy goes: 0 before the first page, <see cref="PageCount"/> after the last.</param>
    /// <param name="cancellationToken">Cancels fetching the source's pages; the copy itself is not interrupted.</param>
    /// <returns>How many pages were inserted: 0 when the range is empty or the change was refused.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="atIndex"/> or <paramref name="pages"/> is out of range.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is the session's own document.</exception>
    /// <remarks>
    /// ISO 32000-2 §7.7.3.3 and §7.3.10. Copied through one <see cref="PdfObjectCopier"/> (<see cref="PdfObjectCopier.CopyPage"/>), so
    /// resources the pages share are copied once, and inherited attributes become each copy's own. Outline items, form fields and
    /// structure of the source are not copied (<see cref="PdfDocument.AppendPages(PdfDocument, Range)"/> copies them, after the last
    /// page). Undone by removing the copies.
    /// </remarks>
    public async Task<int> InsertFromAsync(PdfDocument source, Range pages, int atIndex, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, Session.Document))
        {
            throw new ArgumentException("The document's own pages are moved, not inserted.", nameof(source));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(atIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(atIndex, PageCount);
        (int first, int count) = pages.GetOffsetAndLength(source.Pages.Count);
        if (count == 0 || !CanEdit)
        {
            return 0;
        }

        var copies = new PdfPage[count];
        for (int i = 0; i < count; i++)
        {
            copies[i] = await source.Pages.PrefetchAsync(first + i, cancellationToken).ConfigureAwait(true);
            await copies[i].PrefetchAsync(cancellationToken).ConfigureAwait(true);
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(atIndex, PageCount); // the pages may have changed meanwhile
        if (!CanEdit || !Confirm(deleting: false))
        {
            return 0;
        }

        PdfDocument document = Session.Document;
        return Insert(atIndex, count == 1 ? "Insert page" : "Insert pages", () =>
        {
            var copier = new PdfObjectCopier(source, document);
            var inserted = new List<PdfPage>(count);
            for (int i = 0; i < count; i++)
            {
                inserted.Add(document.Pages.Insert(atIndex + i, copier.CopyPage(copies[i])));
            }

            return inserted;
        });
    }

    /// <summary>
    /// Inserts every page of a PDF file, as "Insert from file" does with the stream an app's file picker gives
    /// (<see cref="PageOpenRequestedEventArgs"/>); the file is read, its pages copied, and it is closed again. The stream is left open.
    /// </summary>
    /// <param name="file">The file's bytes: a readable stream.</param>
    /// <param name="atIndex">Where the first page goes: 0 before the first page, <see cref="PageCount"/> after the last.</param>
    /// <param name="cancellationToken">Cancels reading the file.</param>
    /// <returns>How many pages were inserted.</returns>
    /// <remarks>ISO 32000-2 §7.5 and §7.7.3. As <see cref="InsertFromAsync"/> with every page of the file.</remarks>
    public async Task<int> InsertFileAsync(Stream file, int atIndex, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegative(atIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(atIndex, PageCount);
        var copy = new MemoryStream();
        await file.CopyToAsync(copy, cancellationToken).ConfigureAwait(true);
        using PdfDocument source = await PdfDocument.OpenAsync(copy.GetBuffer().AsMemory(0, (int)copy.Length), cancellationToken).ConfigureAwait(true);
        return await InsertFromAsync(source, .., atIndex, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Writes a new document holding some of the pages, in the order given, as "Extract pages" does; the document is not changed.</summary>
    /// <param name="pages">The pages, at least one.</param>
    /// <param name="output">Where the new file is written.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes once the file is written.</returns>
    /// <exception cref="ArgumentException">No page is given.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A page does not exist.</exception>
    /// <exception cref="InvalidOperationException">The document is remote (<see cref="CanEdit"/>).</exception>
    /// <remarks>
    /// ISO 32000-2 §7.7.3, §12.3, §12.4.2 and §14.7: the pages are appended as <see cref="PdfDocument.AppendPages(PdfDocument, Range)"/>
    /// appends them, with the outline items, named destinations, form fields, page labels and structure that belong to them. Split a
    /// document by extracting each range in turn.
    /// </remarks>
    public async Task ExtractAsync(IReadOnlyList<int> pages, Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(output);
        if (pages.Count == 0)
        {
            throw new ArgumentException("At least one page is extracted.", nameof(pages));
        }

        int count = PageCount;
        foreach (int page in pages)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(page, nameof(pages));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(page, count, nameof(pages));
        }

        if (!CanEdit)
        {
            throw new InvalidOperationException("A remote document's pages cannot be extracted before they are fetched.");
        }

        using PdfDocument part = PdfDocument.Create();
        int blank = part.Pages.Count; // the page a new document starts with, removed once the others are in
        PdfDocument document = Session.Document;
        for (int i = 0; i < pages.Count;)
        {
            int start = pages[i];
            int end = start;
            while (++i < pages.Count && pages[i] == end + 1)
            {
                end++;
            }

            part.AppendPages(document, new Range(start, end + 1));
        }

        for (int i = blank - 1; i >= 0; i--)
        {
            part.Pages.RemoveAt(i);
        }

        await part.SaveAsync(output, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>
    /// Handles a key pressed in a thumbnail grid of <paramref name="columns"/> columns, the same in every shell: the arrow keys move the
    /// selection (with Shift they extend it), Ctrl (Cmd on Apple platforms) with an arrow key moves the selected pages one place (one
    /// row up or down), Delete and Backspace delete them, Home and End select the first and last page.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <param name="columns">How many thumbnails a row of the grid shows, for the up and down keys.</param>
    /// <returns>Whether the key was handled.</returns>
    public bool HandleKey(InputKey key, InputModifiers modifiers, int columns = 1)
    {
        int count = PageCount;
        if (count == 0 || _disposed)
        {
            return false;
        }

        columns = Math.Max(1, columns);
        bool command = (modifiers & (InputModifiers.Control | InputModifiers.Meta)) != 0;
        bool shift = (modifiers & InputModifiers.Shift) != 0;
        int step = key switch
        {
            InputKey.ArrowLeft => -1,
            InputKey.ArrowRight => 1,
            InputKey.ArrowUp => -columns,
            InputKey.ArrowDown => columns,
            _ => 0,
        };
        if (key is InputKey.Delete or InputKey.Backspace)
        {
            return _selected.Count > 0 && Delete([.. _selected]);
        }

        if (key is InputKey.Home or InputKey.End)
        {
            Select(key == InputKey.Home ? 0 : count - 1, range: shift);
            return true;
        }

        if (step == 0)
        {
            return false;
        }

        if (command)
        {
            if (_selected.Count == 0)
            {
                return false;
            }

            int[] pages = [.. _selected.Order()];
            int gap = step < 0 ? Math.Max(0, pages[0] + step) : Math.Min(count, pages[^1] + 1 + step);
            Move(pages, gap);
            return true;
        }

        int focus = _focus >= 0 && _focus < count ? _focus : _selected.Count > 0 ? _selected.Max() : -1;
        int next = focus < 0 ? 0 : Math.Clamp(focus + step, 0, count - 1);
        Select(next, range: shift && focus >= 0);

        return true;
    }

    /// <summary>Stops following the session's page changes; the document and the history are left as they are.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Session.PagesChanged -= OnPagesChanged;
        }
    }

    // The labels of the pages as they are now; an older read finishing late is dropped. Until a read ends, the previous labels stand:
    // labels follow page indices, so they are right for every page but those after an insertion or deletion.
    private async Task ReadLabelsAsync()
    {
        int read = ++_labelsRead;
        PageLabelTable labels;
        try
        {
            labels = await PageLabelTable.ReadAsync(Session).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // page numbers stand in for labels that cannot be read
        catch (Exception)
#pragma warning restore CA1031
        {
            return;
        }

        if (read == _labelsRead && !_disposed)
        {
            Labels = labels;
            LabelsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static string Name(string singular, int count) => count == 1 ? singular : singular + "s";

    private int[] Check(IReadOnlyList<int> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        int count = PageCount;
        var sorted = new SortedSet<int>();
        foreach (int page in pages)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(page, nameof(pages));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(page, count, nameof(pages));
            sorted.Add(page);
        }

        return [.. sorted];
    }

    private CosDictionary[] Dictionaries()
    {
        PdfPageCollection pages = Session.Document.Pages;
        var dictionaries = new CosDictionary[pages.Count];
        for (int i = 0; i < dictionaries.Length; i++)
        {
            dictionaries[i] = pages[i].Dictionary;
        }

        return dictionaries;
    }

    private PageEntry[] Entries(int[] indices)
    {
        PdfPageCollection pages = Session.Document.Pages;
        return [.. indices.Select(index => new PageEntry(index, pages[index].Dictionary, pages[index].Reference))];
    }

    private int Insert(int atIndex, string name, Func<IReadOnlyList<PdfPage>> insert)
    {
        IReadOnlyList<PdfPage> inserted;
        int before = PageCount;
        using (Session.BeginEdit())
        {
            try
            {
                inserted = insert();
            }
#pragma warning disable CA1031 // Leniency: a page tree that refuses the change leaves the operation undone, its diagnostics stand
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                Rollback(before, atIndex);
                return 0;
            }

            var entries = new PageEntry[inserted.Count];
            for (int i = 0; i < entries.Length; i++)
            {
                entries[i] = new PageEntry(atIndex + i, inserted[i].Dictionary, inserted[i].Reference);
            }

            var step = new PageSetStep(Session, name, entries, present: false);
            step.Announce(before);
            _history?.Record(step);
        }

        _selected.Clear();
        for (int i = 0; i < inserted.Count; i++)
        {
            _selected.Add(atIndex + i);
        }

        _anchor = _focus = atIndex;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        return inserted.Count;
    }

    /// <summary>Takes out what a failed insertion put in, so the document is as it was.</summary>
    private void Rollback(int before, int atIndex)
    {
        PdfPageCollection pages = Session.Document.Pages;
        try
        {
            for (int extra = pages.Count - before; extra > 0; extra--)
            {
                pages.RemoveAt(atIndex + extra - 1);
            }
        }
#pragma warning disable CA1031 // best effort; the failure that started the roll back stands
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private bool Run(PageStep step)
    {
        using (Session.BeginEdit())
        {
            try
            {
                step.Redo(Session.Document);
            }
#pragma warning disable CA1031 // Leniency: a page tree that refuses the change returns false; the library's diagnostics stand
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                return false;
            }

            _history?.Record(step);
        }

        return true;
    }

    private bool Confirm(bool deleting)
    {
        if (Warning is not { } warning)
        {
            return true;
        }

        PdfDocument document = Session.Document;
        if (document.AcroForm is { } form && form.TerminalFields.OfType<PdfSignatureField>().Any(static field => field.IsSigned))
        {
            var args = new PageOrganizerWarningEventArgs(PageOrganizerWarning.InvalidatesSignatures);
            warning(this, args);
            if (args.Cancel)
            {
                return false;
            }
        }

        if (deleting && document.StructureTree is not null)
        {
            var args = new PageOrganizerWarningEventArgs(PageOrganizerWarning.OrphansStructure);
            warning(this, args);
            if (args.Cancel)
            {
                return false;
            }
        }

        return true;
    }

    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        if (_selected.Count > 0 || _anchor >= 0 || _focus >= 0)
        {
            int[] selected = [.. _selected];
            _selected.Clear();
            foreach (int page in selected)
            {
                if (e.Map(page) is >= 0 and int moved)
                {
                    _selected.Add(moved);
                }
            }

            _anchor = e.Map(_anchor);
            _focus = e.Map(_focus);
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        PagesChanged?.Invoke(this, e);
        _ = ReadLabelsAsync();
    }
}

/// <summary>What a <see cref="PageOrganizer"/> warns of before a change.</summary>
/// <remarks>ISO 32000-2 §12.8 (signatures), §14.7.4 (structure elements and their pages). Issue #654.</remarks>
public enum PageOrganizerWarning
{
    /// <summary>The document is signed: any change of its pages invalidates the signatures (§12.8.1).</summary>
    InvalidatesSignatures,

    /// <summary>The document is tagged: structure elements whose <c>Pg</c> is a deleted page are left without it (§14.7.4).</summary>
    OrphansStructure,
}

/// <summary>A warning a <see cref="PageOrganizer"/> raises before a change (<see cref="PageOrganizer.Warning"/>).</summary>
/// <remarks>ISO 32000-2 §12.8 and §14.7.4. Issue #654.</remarks>
public sealed class PageOrganizerWarningEventArgs : EventArgs
{
    internal PageOrganizerWarningEventArgs(PageOrganizerWarning kind) => Kind = kind;

    /// <summary>Gets what the change would do.</summary>
    public PageOrganizerWarning Kind { get; }

    /// <summary>Gets a sentence that tells the user what the change would do, as a shell's page organizer shows it.</summary>
    public string Message => Kind switch
    {
        PageOrganizerWarning.InvalidatesSignatures => "This document is signed: changing its pages invalidates its signatures.",
        PageOrganizerWarning.OrphansStructure => "This document is tagged: deleting pages leaves parts of its structure, which assistive technology reads, without their page.",
        _ => Kind.ToString(),
    };

    /// <summary>Gets or sets a value indicating whether the change is refused.</summary>
    public bool Cancel { get; set; }
}
