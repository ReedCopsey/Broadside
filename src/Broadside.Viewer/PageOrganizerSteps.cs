using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>A page of a step: its index, its page object and the reference that names it.</summary>
/// <param name="Index">The page's index while it is in the document.</param>
/// <param name="Dictionary">The page object.</param>
/// <param name="Reference">The reference to it, or <see langword="null"/> while the page tree holds it directly.</param>
internal readonly record struct PageEntry(int Index, CosDictionary Dictionary, CosReference? Reference);

/// <summary>
/// A <see cref="PageOrganizer"/> step (issue #654): it changes the page list on undo and redo and then tells the session
/// (<see cref="DocumentSession.ReloadPages"/>), whose components and shells relayout and redraw; it returns nothing to invalidate.
/// Every step checks the pages are as it left them before it changes anything, so a page list changed outside the history fails the
/// step and leaves the document as it is.
/// </summary>
/// <remarks>ISO 32000-2 §7.7.3.</remarks>
internal abstract class PageStep(DocumentSession session, string name) : IEditStep
{
    private static readonly PageInvalidation[] Nothing = [];

    public string Name { get; } = name;

    protected DocumentSession Session { get; } = session;

    public IReadOnlyList<PageInvalidation> Undo(PdfDocument document)
    {
        Revert(document.Pages);
        return Nothing;
    }

    public IReadOnlyList<PageInvalidation> Redo(PdfDocument document)
    {
        Apply(document.Pages);
        return Nothing;
    }

    protected abstract void Apply(PdfPageCollection pages);

    protected abstract void Revert(PdfPageCollection pages);

    protected static void Expect(PdfPageCollection pages, int index, CosDictionary dictionary)
    {
        if ((uint)index >= (uint)pages.Count || !ReferenceEquals(pages[index].Dictionary, dictionary))
        {
            throw new InvalidOperationException("The document's pages were changed outside the edit history.");
        }
    }
}

/// <summary>Pages put in a new order (a drag and drop); undone by the inverse order.</summary>
internal sealed class MoveStep : PageStep
{
    private readonly CosDictionary[] _before;
    private readonly int[] _order; // _order[newIndex] = the index the page had before
    private readonly int[] _inverse;

    public MoveStep(DocumentSession session, string name, CosDictionary[] before, int[] order)
        : base(session, name)
    {
        _before = before;
        _order = order;
        _inverse = new int[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            _inverse[order[i]] = i;
        }
    }

    protected override void Apply(PdfPageCollection pages)
    {
        for (int i = 0; i < _before.Length; i++)
        {
            Expect(pages, i, _before[i]);
        }

        Reorder(pages, _order);
        Session.ReloadPages(_inverse, []);
    }

    protected override void Revert(PdfPageCollection pages)
    {
        for (int i = 0; i < _order.Length; i++)
        {
            Expect(pages, i, _before[_order[i]]);
        }

        Reorder(pages, _inverse);
        Session.ReloadPages(_order, []);
    }

    /// <summary>
    /// Puts the pages in <paramref name="order"/> (<c>order[newIndex]</c> is a page's current index) with the fewest moves: the pages of
    /// the longest run already in order stay, each other page is moved next to the page before it in the new order. A move rebuilds
    /// the page tree, so a drag of k pages costs k rebuilds however many pages there are. A move the tree refuses puts back the moves
    /// made so far and throws.
    /// </summary>
    internal static void Reorder(PdfPageCollection pages, int[] order)
    {
        int count = order.Length;
        bool[] stays = LongestIncreasing(order);
        var current = new List<int>(count); // the original index of the page at each position, as the moves go
        for (int i = 0; i < count; i++)
        {
            current.Add(i);
        }

        var done = new List<(int From, int To)>();
        try
        {
            for (int target = 0; target < count; target++)
            {
                if (stays[target])
                {
                    continue;
                }

                int page = order[target];
                int from = current.IndexOf(page);
                int to;
                if (target == 0)
                {
                    to = 0;
                }
                else
                {
                    int previous = current.IndexOf(order[target - 1]);
                    to = from < previous ? previous : previous + 1;
                }

                if (from == to)
                {
                    continue;
                }

                pages.Move(from, to);
                done.Add((from, to));
                current.RemoveAt(from);
                current.Insert(to, page);
            }
        }
        catch
        {
            for (int i = done.Count - 1; i >= 0; i--)
            {
                try
                {
                    pages.Move(done[i].To, done[i].From);
                }
#pragma warning disable CA1031 // best effort; the failure that started the roll back is the one thrown
                catch (Exception)
#pragma warning restore CA1031
                {
                    break;
                }
            }

            throw;
        }
    }

    /// <summary>Marks the positions of one longest increasing run of <paramref name="order"/> (patience sorting, O(n log n)).</summary>
    private static bool[] LongestIncreasing(int[] order)
    {
        int count = order.Length;
        var tails = new List<int>(); // positions in order
        int[] previous = new int[count];
        for (int i = 0; i < count; i++)
        {
            int lo = 0, hi = tails.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (order[tails[mid]] < order[i])
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            previous[i] = lo > 0 ? tails[lo - 1] : -1;
            if (lo == tails.Count)
            {
                tails.Add(i);
            }
            else
            {
                tails[lo] = i;
            }
        }

        bool[] stays = new bool[count];
        for (int i = tails.Count > 0 ? tails[^1] : -1; i >= 0; i = previous[i])
        {
            stays[i] = true;
        }

        return stays;
    }
}

/// <summary>Pages turned by quarter turns; undone by writing back their own <c>Rotate</c> entries as they were.</summary>
/// <remarks>ISO 32000-2 §7.7.3.3, Table 31.</remarks>
internal sealed class RotateStep : PageStep
{
    private static readonly CosName RotateKey = new("Rotate");

    private readonly int[] _indices;
    private readonly int _quarterTurns;
    private CosDictionary[]? _pages;
    private CosObject?[]? _before;
    private CosObject?[]? _after;

    public RotateStep(DocumentSession session, string name, int[] indices, int quarterTurns)
        : base(session, name)
    {
        _indices = indices;
        _quarterTurns = quarterTurns;
    }

    protected override void Apply(PdfPageCollection pages)
    {
        if (_pages is null)
        {
            // The first time: turn each page from its current rotation, inherited or its own.
            _pages = [.. _indices.Select(index => pages[index].Dictionary)];
            _before = [.. _pages.Select(Own)];
            foreach (int index in _indices)
            {
                PdfPage page = pages[index];
                page.Rotation += 90 * _quarterTurns;
            }

            _after = [.. _pages.Select(Own)];
        }
        else
        {
            Write(pages, _after!);
        }

        Session.ReloadPages(Identity(pages.Count), _indices);
    }

    protected override void Revert(PdfPageCollection pages)
    {
        Write(pages, _before!);
        Session.ReloadPages(Identity(pages.Count), _indices);
    }

    private static CosObject? Own(CosDictionary page) => page.TryGetValue(RotateKey, out CosObject? value) ? value : null;

    private static int[] Identity(int count)
    {
        int[] map = new int[count];
        for (int i = 0; i < count; i++)
        {
            map[i] = i;
        }

        return map;
    }

    private void Write(PdfPageCollection pages, CosObject?[] values)
    {
        for (int i = 0; i < _indices.Length; i++)
        {
            Expect(pages, _indices[i], _pages![i]);
        }

        for (int i = 0; i < _indices.Length; i++)
        {
            if (values[i] is { } value)
            {
                _pages![i][RotateKey] = value;
            }
            else
            {
                _pages![i].Remove(RotateKey);
            }
        }
    }
}

/// <summary>
/// Pages taken out of the document or put in (a deletion, or an insertion of blank or copied pages): undone by the other. A page put
/// back is the same page object under the same reference (<see cref="PdfPageCollection.Insert(int, CosReference)"/>).
/// </summary>
/// <remarks>ISO 32000-2 §7.7.3 and §7.3.10.</remarks>
internal sealed class PageSetStep : PageStep
{
    private readonly PageEntry[] _entries; // in index order: each page's index while the pages are in
    private readonly bool _removes; // whether Redo takes the pages out (a deletion) or puts them in (an insertion)

    /// <param name="session">The session.</param>
    /// <param name="name">The step's name.</param>
    /// <param name="entries">The pages, in index order.</param>
    /// <param name="present">Whether the pages are in the document now (a deletion to be made) or already inserted.</param>
    public PageSetStep(DocumentSession session, string name, PageEntry[] entries, bool present)
        : base(session, name)
    {
        _entries = entries;
        _removes = present;
    }

    /// <summary>Tells the session of the insertion the organizer just made (the first application of an insertion step).</summary>
    public void Announce(int countBefore)
    {
        Session.ReloadPages(InsertionMap(countBefore), [.. _entries.Select(static entry => entry.Index)]);
    }

    protected override void Apply(PdfPageCollection pages)
    {
        if (_removes)
        {
            Remove(pages);
        }
        else
        {
            Put(pages);
        }
    }

    protected override void Revert(PdfPageCollection pages)
    {
        if (_removes)
        {
            Put(pages);
        }
        else
        {
            Remove(pages);
        }
    }

    private void Remove(PdfPageCollection pages)
    {
        int before = pages.Count;
        foreach (PageEntry entry in _entries)
        {
            Expect(pages, entry.Index, entry.Dictionary);
        }

        for (int i = _entries.Length - 1; i >= 0; i--)
        {
            PageEntry entry = _entries[i];
            CosReference? reference = pages[entry.Index].Reference; // indirect once any page edit rebuilt the tree
            pages.RemoveAt(entry.Index);
            _entries[i] = entry with { Reference = reference ?? entry.Reference };
        }

        // Every page left moves down past the removed ones before it.
        int[] map = new int[before];
        int removed = 0, next = 0;
        for (int old = 0; old < before; old++)
        {
            if (next < _entries.Length && _entries[next].Index == old)
            {
                map[old] = -1;
                removed++;
                next++;
            }
            else
            {
                map[old] = old - removed;
            }
        }

        Session.ReloadPages(map, []);
    }

    private void Put(PdfPageCollection pages)
    {
        int before = pages.Count;
        if (_entries.Length > 0 && _entries[^1].Index > before + _entries.Length - 1)
        {
            throw new InvalidOperationException("The document's pages were changed outside the edit history.");
        }

        int done = 0;
        try
        {
            for (int i = 0; i < _entries.Length; i++)
            {
                PageEntry entry = _entries[i];
                CosReference reference = entry.Reference ?? Session.Document.AddObject(entry.Dictionary);
                PdfPage page = pages.Insert(entry.Index, reference);
                if (!ReferenceEquals(page.Dictionary, entry.Dictionary))
                {
                    pages.RemoveAt(entry.Index);
                    throw new InvalidOperationException("The page could not be put back as it was.");
                }

                _entries[i] = entry with { Reference = reference };
                done++;
            }
        }
        catch
        {
            for (int i = done - 1; i >= 0; i--)
            {
                pages.RemoveAt(_entries[i].Index);
            }

            throw;
        }

        Session.ReloadPages(InsertionMap(before), [.. _entries.Select(static entry => entry.Index)]);
    }

    /// <summary>Where the <paramref name="countBefore"/> pages that were there before the insertion went.</summary>
    private int[] InsertionMap(int countBefore)
    {
        int[] map = new int[countBefore];
        int inserted = 0;
        int position = 0;
        for (int old = 0; old < countBefore; old++)
        {
            while (inserted < _entries.Length && _entries[inserted].Index == position)
            {
                inserted++;
                position++;
            }

            map[old] = position++;
        }

        return map;
    }
}
