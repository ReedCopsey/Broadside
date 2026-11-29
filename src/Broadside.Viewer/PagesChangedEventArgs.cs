namespace Broadside.Viewer;

/// <summary>
/// What a change of the document's page list did (<see cref="DocumentSession.PagesChanged"/>, <see cref="PageOrganizer.PagesChanged"/>):
/// where each page went, and how many pages there are now.
/// </summary>
/// <remarks>ISO 32000-2 §7.7.3 (the page tree). Issue #654.</remarks>
public sealed class PagesChangedEventArgs : EventArgs
{
    private readonly HashSet<int> _modified;
    private readonly int[] _newToOld;

    internal PagesChangedEventArgs(IReadOnlyList<int> oldToNew, int pageCount, IEnumerable<int> modified)
    {
        int[] map = [.. oldToNew];
        OldToNew = map;
        PageCount = pageCount;
        _modified = [.. modified];
        _newToOld = new int[pageCount];
        Array.Fill(_newToOld, -1);
        for (int old = 0; old < map.Length; old++)
        {
            if ((uint)map[old] < (uint)pageCount)
            {
                _newToOld[map[old]] = old;
            }
        }
    }

    /// <summary>Gets, for each page before the change (by its old index), its index after it, or -1 for a removed page.</summary>
    public IReadOnlyList<int> OldToNew { get; }

    /// <summary>Gets the number of pages after the change.</summary>
    public int PageCount { get; }

    /// <summary>Returns whether the page now at <paramref name="newIndex"/> is new (inserted) or looks different (rotated).</summary>
    internal bool IsModified(int newIndex) => _modified.Contains(newIndex);

    /// <summary>
    /// Returns whether what was cached for <paramref name="index"/> before the change is out of date after it: another page (or none)
    /// has that index now, or the same page was rotated. What a cache keyed by page index drops.
    /// </summary>
    internal bool IsChanged(int index) =>
        (uint)index >= (uint)_newToOld.Length || _newToOld[index] != index || _modified.Contains(index);

    /// <summary>Returns the index a page before the change has after it, or -1 when it was removed or never existed.</summary>
    internal int Map(int oldIndex) => oldIndex >= 0 && oldIndex < OldToNew.Count ? OldToNew[oldIndex] : -1;
}
