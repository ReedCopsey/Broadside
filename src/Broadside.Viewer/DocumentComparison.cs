using Broadside.Content;
using Broadside.Diagnostics;
using Broadside.Graphics;
using Broadside.Rendering;
using Broadside.Text;

namespace Broadside.Viewer;

/// <summary>
/// Two open documents compared for a compare view: their pages aligned (<see cref="Pages"/>), then their words
/// (<see cref="PdfDocument.CompareText"/>) and, when asked, their pixels (<see cref="VisualComparison"/>) compared off the UI thread,
/// page by page. <see cref="Changes"/> grows while the comparison runs, <see cref="Next"/> and <see cref="Previous"/> step through it,
/// and <see cref="GetQuads(DocumentSide, int, Span{Quad})"/> gives one page's changed areas for a shell to draw over its tiles, the
/// way it draws search matches.
/// </summary>
/// <remarks>
/// <para>
/// Not a spec feature; text comes from ISO 32000-2 §9.10.1 through the library's extractor (§14.8.2.6.2 word breaks), and areas are
/// in each page's default user space (§8.3.2.3). Issue #680.
/// </para>
/// <para>
/// Pages are aligned by their words: two pages pair when at least half their distinct words are the same (two pages without words
/// pair too), and the alignment that leaves the fewest pages unpaired wins, so a page inserted in the middle of the revision pairs
/// with nothing (<see cref="CompareChangeKind.PageInserted"/>) and the pages after it still pair with theirs. Documents of the same
/// page count pair page by page. Text changes on a page that pairs with nothing are left out: the page change stands for them.
/// </para>
/// <para>
/// Both documents are only read, through their sessions' reads: on workers in <see cref="ViewerThreading.Background"/> mode, under each
/// session's read lease (an edit pauses the comparison, which reads again afterwards), and on the caller's thread with the session's
/// yield between pages in <see cref="ViewerThreading.Cooperative"/> mode. A page that cannot be read is listed as
/// <see cref="CompareChangeKind.Failed"/> with the library's diagnostics, and the comparison goes on. Closing either session, the
/// token given to <see cref="CreateAsync"/>, or <see cref="Dispose"/> stops it; both sessions stay open until it has stopped.
/// </para>
/// <para>
/// The properties, <see cref="GetQuads(DocumentSide, int, Span{Quad})"/>, <see cref="Next"/> and <see cref="Previous"/> may be called
/// from any thread, and <see cref="GetQuads(DocumentSide, int, Span{Quad})"/> allocates nothing. <see cref="Changed"/> is raised on the
/// thread that found the changes: a worker in background mode.
/// </para>
/// </remarks>
public sealed class DocumentComparison : IDisposable
{
    /// <summary>The largest product of the page counts aligned by words; past it, pages pair by index.</summary>
    private const long MaxAlignmentCells = 250_000;

    /// <summary>The share of distinct words two pages have in common, at least, to be the same page.</summary>
    private const double SamePage = 0.5;

    private readonly Lock _lock = new();
#pragma warning disable CA2213 // disposed by the run when it ends (RunAsync), or by CreateAsync when alignment fails; Dispose only cancels it
    private readonly CancellationTokenSource _stop;
#pragma warning restore CA2213
    private readonly CompareOptions _options;
    private readonly List<(int Pair, double Top, CompareChange Change)> _changes = [];
    private readonly Dictionary<(DocumentSide Side, int Page), List<(CompareChangeKind Kind, Quad Quad)>> _quads = [];
    private readonly List<(DocumentSide Side, int Page, IReadOnlyList<Diagnostic> Diagnostics)> _readFailures = [];
    private CompareChange[]? _snapshot;
    private PagePair[] _pages = [];
    private int[] _originalPair = [];
    private int[] _revisedPair = [];
    private bool _complete;
    private int _disposed;

    private DocumentComparison(DocumentSession original, DocumentSession revised, CompareOptions options, CancellationToken cancellationToken)
    {
        Original = original;
        Revised = revised;
        _options = options;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    }

    /// <summary>Raised as changes arrive and when the comparison completes, so a shell redraws its highlights and its list of changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the original, the older version.</summary>
    public DocumentSession Original { get; }

    /// <summary>Gets the revision, the newer version.</summary>
    public DocumentSession Revised { get; }

    /// <summary>Gets the aligned pages, in order: each page of both documents is in exactly one pair.</summary>
    public IReadOnlyList<PagePair> Pages => Volatile.Read(ref _pages);

    /// <summary>Gets the changes found so far, in page order (the order of <see cref="Pages"/>) and from top to bottom within a page.</summary>
    public IReadOnlyList<CompareChange> Changes
    {
        get
        {
            lock (_lock)
            {
                return _snapshot ??= [.. _changes.Select(entry => entry.Change)];
            }
        }
    }

    /// <summary>Gets a value indicating whether the comparison has finished: every page is compared and no more changes will arrive.</summary>
    public bool IsComplete
    {
        get
        {
            lock (_lock)
            {
                return _complete;
            }
        }
    }

    /// <summary>
    /// Gets a task that completes when the comparison has finished, or is canceled when it was stopped (a session closed, the token
    /// given to <see cref="CreateAsync"/> was canceled, or the comparison was disposed). It never faults: failures are changes.
    /// </summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Starts comparing two open documents: aligns their pages, then returns while their words and pixels are compared in the
    /// background (<see cref="Changes"/> grows, <see cref="IsComplete"/> tells when it is done).
    /// </summary>
    /// <param name="original">The original, the older version. An encrypted document must already be open (its password given).</param>
    /// <param name="revised">The revision, the newer version. It may be the same session as <paramref name="original"/>.</param>
    /// <param name="options">What to compare; <see langword="null"/> for the defaults (words, case and punctuation counting).</param>
    /// <param name="cancellationToken">Stops the comparison, also the part that runs after the returned task completed.</param>
    /// <returns>The comparison, with its pages aligned; dispose it to stop it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="original"/> or <paramref name="revised"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">A session is closed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled or a session closed before the pages were aligned.</exception>
    /// <remarks>ISO 32000-2 §9.10.1 and §14.8.2.6.2, as <see cref="DocumentComparison"/> describes.</remarks>
    public static async Task<DocumentComparison> CreateAsync(
        DocumentSession original, DocumentSession revised, CompareOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(revised);
        var comparison = new DocumentComparison(original, revised, options ?? new CompareOptions(), cancellationToken);

        // Both sessions count the comparison as pending work: closing either cancels it, and waits for it to stop before releasing.
        CancellationTokenSource? first = null, second = null;
        try
        {
            first = original.Enter(comparison._stop.Token);
            second = revised.Enter(first.Token);
            await comparison.AlignAsync(second.Token).ConfigureAwait(false);
        }
        catch
        {
            if (second is not null)
            {
                revised.Exit(second);
            }

            if (first is not null)
            {
                original.Exit(first);
            }

            comparison._stop.Dispose();
            throw;
        }

        comparison.Completion = comparison.RunAsync(first, second);
        return comparison;
    }

    /// <summary>Copies the changed areas on one page of one side into <paramref name="destination"/>, every kind of change.</summary>
    /// <param name="side">The document.</param>
    /// <param name="pageIndex">The zero-based page of that document.</param>
    /// <param name="destination">Where the quads go, in the page's default user space.</param>
    /// <returns>The number of quads the page has; when it exceeds <paramref name="destination"/>'s length, only that many were copied.</returns>
    /// <remarks>ISO 32000-2 §8.3.2.3. Allocates nothing.</remarks>
    public int GetQuads(DocumentSide side, int pageIndex, Span<Quad> destination) => CopyQuads(side, pageIndex, null, destination);

    /// <summary>Copies the areas of one kind of change on one page of one side into <paramref name="destination"/>, for a color per kind.</summary>
    /// <param name="side">The document.</param>
    /// <param name="pageIndex">The zero-based page of that document.</param>
    /// <param name="kind">The kind of change.</param>
    /// <param name="destination">Where the quads go, in the page's default user space.</param>
    /// <returns>The number of such quads; when it exceeds <paramref name="destination"/>'s length, only that many were copied.</returns>
    /// <remarks>ISO 32000-2 §8.3.2.3. Allocates nothing.</remarks>
    public int GetQuads(DocumentSide side, int pageIndex, CompareChangeKind kind, Span<Quad> destination) => CopyQuads(side, pageIndex, kind, destination);

    /// <summary>Returns the change after <paramref name="from"/> in <see cref="Changes"/>.</summary>
    /// <param name="from">A change of this comparison, or <see langword="null"/> for the first change.</param>
    /// <returns>The next change, or <see langword="null"/> when <paramref name="from"/> is the last (or there are none).</returns>
    public CompareChange? Next(CompareChange? from)
    {
        IReadOnlyList<CompareChange> changes = Changes;
        int index = from is null ? -1 : IndexOf(changes, from);
        return index + 1 < changes.Count ? changes[index + 1] : null;
    }

    /// <summary>Returns the change before <paramref name="from"/> in <see cref="Changes"/>.</summary>
    /// <param name="from">A change of this comparison, or <see langword="null"/> for the last change.</param>
    /// <returns>The previous change, or <see langword="null"/> when <paramref name="from"/> is the first (or there are none).</returns>
    public CompareChange? Previous(CompareChange? from)
    {
        IReadOnlyList<CompareChange> changes = Changes;
        int index = from is null ? changes.Count : IndexOf(changes, from);
        if (index < 0)
        {
            index = changes.Count;
        }

        return index > 0 ? changes[index - 1] : null;
    }

    /// <summary>
    /// Returns the page of the other document to show beside a page: its pair's other page, or, for a page that pairs with nothing,
    /// the other page of the nearest pair before it that has one (the first page when none does).
    /// </summary>
    /// <param name="side">The document <paramref name="pageIndex"/> belongs to.</param>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <returns>The other document's page, or <see langword="null"/> when that document has no pages or the pages are not known.</returns>
    public int? GetCounterpart(DocumentSide side, int pageIndex)
    {
        PagePair[] pages = Volatile.Read(ref _pages);
        int[] pairs = side == DocumentSide.Original ? Volatile.Read(ref _originalPair) : Volatile.Read(ref _revisedPair);
        if ((uint)pageIndex >= (uint)pairs.Length)
        {
            return null;
        }

        for (int pair = pairs[pageIndex]; pair >= 0; pair--)
        {
            int? other = side == DocumentSide.Original ? pages[pair].RevisedPage : pages[pair].OriginalPage;
            if (other is { } page)
            {
                return page;
            }
        }

        DocumentSession session = side == DocumentSide.Original ? Revised : Original;
        return session.PageCount > 0 ? 0 : null;
    }

    /// <summary>Returns the position in <see cref="Pages"/> of the pair a page belongs to.</summary>
    /// <param name="side">The document.</param>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <returns>The pair's index, or -1 when the page is out of range.</returns>
    public int GetPairIndex(DocumentSide side, int pageIndex)
    {
        int[] pairs = side == DocumentSide.Original ? Volatile.Read(ref _originalPair) : Volatile.Read(ref _revisedPair);
        return (uint)pageIndex < (uint)pairs.Length ? pairs[pageIndex] : -1;
    }

    /// <summary>Returns a change as one line of text for a list of changes, in the original session's language (<see cref="DocumentSession.Strings"/>).</summary>
    /// <param name="change">The change.</param>
    /// <returns>The text, such as <c>Page 2: "delivery" replaced by "acceptance"</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
    public string Describe(CompareChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        bool originalSide = change.Kind is CompareChangeKind.Deleted or CompareChangeKind.PageDeleted || change.RevisedPage is null;
        int page = ((originalSide ? change.OriginalPage : change.RevisedPage) ?? 0) + 1;
        return change.Kind switch
        {
            CompareChangeKind.Inserted => Original.Text("compare.change.inserted", page, Shorten(change.NewText)),
            CompareChangeKind.Deleted => Original.Text("compare.change.deleted", page, Shorten(change.OldText)),
            CompareChangeKind.Replaced => Original.Text("compare.change.replaced", page, Shorten(change.OldText), Shorten(change.NewText)),
            CompareChangeKind.VisualOnly => Original.Text("compare.change.visual", page),
            CompareChangeKind.PageInserted => Original.Text("compare.change.pageInserted", page),
            CompareChangeKind.PageDeleted => Original.Text("compare.change.pageDeleted", page),
            _ => Original.Text("compare.change.failed", page),
        };
    }

    /// <summary>Stops the comparison; what was found so far stays readable.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try
            {
                _stop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The comparison already finished and released its token.
            }
        }
    }

    private static int IndexOf(IReadOnlyList<CompareChange> changes, CompareChange change)
    {
        for (int i = 0; i < changes.Count; i++)
        {
            if (ReferenceEquals(changes[i], change))
            {
                return i;
            }
        }

        for (int i = 0; i < changes.Count; i++)
        {
            if (changes[i] == change)
            {
                return i;
            }
        }

        return -1;
    }

    private static string Shorten(string? text)
    {
        const int maxLength = 60;
        if (text is null)
        {
            return string.Empty;
        }

        return text.Length <= maxLength ? text : string.Concat(text.AsSpan(0, maxLength - 1), "…");
    }

    private int CopyQuads(DocumentSide side, int pageIndex, CompareChangeKind? kind, Span<Quad> destination)
    {
        lock (_lock)
        {
            if (!_quads.TryGetValue((side, pageIndex), out List<(CompareChangeKind Kind, Quad Quad)>? quads))
            {
                return 0;
            }

            int count = 0;
            foreach ((CompareChangeKind Kind, Quad Quad) entry in quads)
            {
                if (kind is { } only && entry.Kind != only)
                {
                    continue;
                }

                if (count < destination.Length)
                {
                    destination[count] = entry.Quad;
                }

                count++;
            }

            return count;
        }
    }

    // ---- Page alignment ----

    private async Task AlignAsync(CancellationToken token)
    {
        int[]?[] original = await ReadSignaturesAsync(Original, DocumentSide.Original, token).ConfigureAwait(false);
        int[]?[] revised = await ReadSignaturesAsync(Revised, DocumentSide.Revised, token).ConfigureAwait(false);
        PagePair[] pages = Align(original, revised);
        var originalPair = new int[original.Length];
        var revisedPair = new int[revised.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i].OriginalPage is { } o)
            {
                originalPair[o] = i;
            }

            if (pages[i].RevisedPage is { } r)
            {
                revisedPair[r] = i;
            }
        }

        lock (_lock)
        {
            _originalPair = originalPair;
            _revisedPair = revisedPair;
            _pages = pages;
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] is { OriginalPage: { } o, RevisedPage: null })
                {
                    PdfRectangle area = CropOf(Original, o);
                    AddLocked(i, new CompareChange(CompareChangeKind.PageDeleted, o, null, null, null, area, null), DocumentSide.Original, o, area);
                }
                else if (pages[i] is { OriginalPage: null, RevisedPage: { } r })
                {
                    PdfRectangle area = CropOf(Revised, r);
                    AddLocked(i, new CompareChange(CompareChangeKind.PageInserted, null, r, null, null, null, area), DocumentSide.Revised, r, area);
                }
            }
        }

        // The pages that could not be read are listed once the pairs are known.
        foreach ((DocumentSide side, int page, IReadOnlyList<Diagnostic> diagnostics) in _readFailures)
        {
            AddFailure(side, page, diagnostics);
        }

        _readFailures.Clear();
        Changed?.Invoke(this, EventArgs.Empty);

        static PdfRectangle CropOf(DocumentSession session, int page) =>
            session.TryGetPageMetrics(page, out PageMetrics metrics) ? metrics.CropBox : default;
    }

    /// <summary>Reads each page's distinct word hashes, sorted, page by page; <see langword="null"/> for a page that could not be read.</summary>
    private async Task<int[]?[]> ReadSignaturesAsync(DocumentSession session, DocumentSide side, CancellationToken token)
    {
        var signatures = new int[]?[session.PageCount];
        for (int i = 0; i < signatures.Length; i++)
        {
            if (session.IsCooperative)
            {
                await session.PauseAsync(token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            int before = DiagnosticCount(session);
            try
            {
                PdfPage page = await session.ReadPageAsync(i, token).ConfigureAwait(false);
                await session.GetPageMetricsAsync(i, token).ConfigureAwait(false);
                signatures[i] = await session.ReadAsync(t => Signature(page, t), token).ConfigureAwait(false);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                _readFailures.Add((side, i, Collect(session, before, exception)));
            }
        }

        return signatures;
    }

    private static int[] Signature(PdfPage page, CancellationToken token)
    {
        TextPage text = page.ExtractText(new TextExtractionOptions().WithContentOptions(new ContentOptions().WithCancellation(token)));
        var words = new HashSet<int>();
        foreach (TextWord word in text.Words)
        {
            words.Add(string.GetHashCode(text.GetWordText(word)));
        }

        int[] sorted = [.. words];
        Array.Sort(sorted);
        return sorted;
    }

    /// <summary>
    /// Pairs pages by an edit distance over the page sequences: two similar pages pair for free, two different ones for one, and a
    /// page left alone costs one, so a page inserted between similar pages stays alone and the rest still pair.
    /// </summary>
    internal static PagePair[] Align(int[]?[] original, int[]?[] revised)
    {
        int n = original.Length, m = revised.Length;
        if (n == m || (long)n * m > MaxAlignmentCells)
        {
            var byIndex = new PagePair[Math.Max(n, m)];
            for (int i = 0; i < byIndex.Length; i++)
            {
                byIndex[i] = new PagePair(i < n ? i : null, i < m ? i : null);
            }

            return byIndex;
        }

        // cost[(i * columns) + j], the cheapest alignment of the first i original pages with the first j revised pages.
        int columns = m + 1;
        var cost = new int[(n + 1) * columns];
        for (int i = 0; i <= n; i++)
        {
            cost[i * columns] = i;
        }

        for (int j = 0; j <= m; j++)
        {
            cost[j] = j;
        }

        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                int pair = cost[((i - 1) * columns) + j - 1] + (Similar(original[i - 1], revised[j - 1]) ? 0 : 1);
                int alone = Math.Min(cost[((i - 1) * columns) + j], cost[(i * columns) + j - 1]) + 1;
                cost[(i * columns) + j] = Math.Min(pair, alone);
            }
        }

        var pairs = new List<PagePair>(Math.Max(n, m));
        int a = n, b = m;
        while (a > 0 || b > 0)
        {
            if (a > 0 && b > 0 && cost[(a * columns) + b] == cost[((a - 1) * columns) + b - 1] + (Similar(original[a - 1], revised[b - 1]) ? 0 : 1))
            {
                pairs.Add(new PagePair(--a, --b));
            }
            else if (b > 0 && (a == 0 || cost[(a * columns) + b] == cost[(a * columns) + b - 1] + 1))
            {
                pairs.Add(new PagePair(null, --b));
            }
            else
            {
                pairs.Add(new PagePair(--a, null));
            }
        }

        pairs.Reverse();
        return [.. pairs];
    }

    /// <summary>Whether two pages share at least half their distinct words (Jaccard), or both have none.</summary>
    internal static bool Similar(int[]? first, int[]? second)
    {
        if (first is null || second is null)
        {
            return false;
        }

        if (first.Length == 0 || second.Length == 0)
        {
            return first.Length == second.Length;
        }

        int common = 0, i = 0, j = 0;
        while (i < first.Length && j < second.Length)
        {
            if (first[i] == second[j])
            {
                common++;
                i++;
                j++;
            }
            else if (first[i] < second[j])
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return common >= SamePage * (first.Length + second.Length - common);
    }

    // ---- Comparing ----

    private async Task RunAsync(CancellationTokenSource first, CancellationTokenSource second)
    {
        CancellationToken token = second.Token;
        try
        {
            if (_options.TextComparison)
            {
                await CompareTextAsync(token).ConfigureAwait(false);
            }

            if (_options.VisualComparison)
            {
                await CompareVisuallyAsync(token).ConfigureAwait(false);
            }

            lock (_lock)
            {
                _complete = true;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (ObjectDisposedException) when (token.IsCancellationRequested || Original.IsClosed || Revised.IsClosed)
        {
            // A session closed while a step was starting: closing cancels the comparison, so report it as canceled, whichever of
            // the session's checks (its token or its closed flag) the step met first.
            throw new OperationCanceledException(token);
        }
        finally
        {
            Revised.Exit(second);
            Original.Exit(first);
            _stop.Dispose();
        }
    }

    private async Task CompareTextAsync(CancellationToken token)
    {
        TextComparisonOptions options = new TextComparisonOptions()
            .WithMatchCase(!_options.IgnoreCase)
            .WithIgnorePunctuation(_options.IgnorePunctuation);
        int originalBefore = DiagnosticCount(Original), revisedBefore = DiagnosticCount(Revised);
        TextComparison comparison;
        try
        {
            comparison = await ReadBothAsync(t => Original.Document.CompareText(Revised.Document, options, t), token).ConfigureAwait(false);
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            // Text comparison is whole-document: list every page as not compared, with what the library reported.
            IReadOnlyList<Diagnostic> diagnostics = [.. Collect(Original, originalBefore, exception), .. Collect(Revised, revisedBefore, null)];
            foreach (PagePair pair in Pages)
            {
                if (pair.RevisedPage is { } page)
                {
                    AddFailure(DocumentSide.Revised, page, diagnostics);
                }
                else if (pair.OriginalPage is { } old)
                {
                    AddFailure(DocumentSide.Original, old, diagnostics);
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        lock (_lock)
        {
            foreach (TextChange change in comparison.Changes)
            {
                AddTextLocked(change);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void AddTextLocked(TextChange change)
    {
        // A text change on a page that pairs with nothing is part of that page's change.
        bool hasOld = change.OldPageIndex >= 0 && Paired(DocumentSide.Original, change.OldPageIndex);
        bool hasNew = change.NewPageIndex >= 0 && Paired(DocumentSide.Revised, change.NewPageIndex);
        if (!hasOld && !hasNew)
        {
            return;
        }

        CompareChangeKind kind = change.Kind switch
        {
            TextChangeKind.Inserted => CompareChangeKind.Inserted,
            TextChangeKind.Deleted => CompareChangeKind.Deleted,
            _ => hasOld && hasNew ? CompareChangeKind.Replaced : hasNew ? CompareChangeKind.Inserted : CompareChangeKind.Deleted,
        };
        PdfRectangle? oldArea = hasOld ? Bounds(change.OldQuads) : null;
        PdfRectangle? newArea = hasNew ? Bounds(change.NewQuads) : null;
        int? oldPage = hasOld ? change.OldPageIndex : null;
        int? newPage = hasNew ? change.NewPageIndex : null;
        oldPage ??= newPage is { } n ? GetCounterpart(DocumentSide.Revised, n) : null;
        newPage ??= oldPage is { } o ? GetCounterpart(DocumentSide.Original, o) : null;
        var compared = new CompareChange(kind, oldPage, newPage, hasOld ? change.OldText : null, hasNew ? change.NewText : null, oldArea, newArea);
        int pair = hasNew ? _revisedPair[change.NewPageIndex] : _originalPair[change.OldPageIndex];
        double top = (newArea ?? oldArea)?.Top ?? 0;
        Insert(pair, top, compared);
        if (hasOld)
        {
            AddQuadsLocked(DocumentSide.Original, change.OldPageIndex, kind, change.OldQuads);
        }

        if (hasNew)
        {
            AddQuadsLocked(DocumentSide.Revised, change.NewPageIndex, kind, change.NewQuads);
        }
    }

    private bool Paired(DocumentSide side, int page)
    {
        int[] pairs = side == DocumentSide.Original ? _originalPair : _revisedPair;
        if ((uint)page >= (uint)pairs.Length)
        {
            return false;
        }

        PagePair pair = _pages[pairs[page]];
        return pair.OriginalPage is not null && pair.RevisedPage is not null;
    }

    private async Task CompareVisuallyAsync(CancellationToken token)
    {
        PagePair[] pages = Volatile.Read(ref _pages);
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] is not { OriginalPage: { } o, RevisedPage: { } r })
            {
                continue;
            }

            if (Original.IsCooperative)
            {
                await Original.PauseAsync(token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            int originalBefore = DiagnosticCount(Original), revisedBefore = DiagnosticCount(Revised);
            try
            {
                PdfPage oldPage = await Original.ReadPageAsync(o, token).ConfigureAwait(false);
                PdfPage newPage = await Revised.ReadPageAsync(r, token).ConfigureAwait(false);
                (double fraction, PdfRectangle[] regions) = await ReadBothAsync(
                    _ =>
                    {
                        using VisualComparison visual = VisualComparison.Compare(oldPage, newPage);
                        return (visual.ChangedFraction, visual.ChangedRegions.ToArray());
                    },
                    token).ConfigureAwait(false);
                if (fraction < _options.VisualThreshold || regions.Length == 0)
                {
                    continue;
                }

                bool added = false;
                lock (_lock)
                {
                    PdfRectangle oldCrop = Original.TryGetPageMetrics(o, out PageMetrics oldMetrics) ? oldMetrics.CropBox : default;
                    PdfRectangle newCrop = Revised.TryGetPageMetrics(r, out PageMetrics newMetrics) ? newMetrics.CropBox : default;
                    bool sameTurn = oldMetrics.Rotation == newMetrics.Rotation;
                    foreach (PdfRectangle region in regions)
                    {
                        if (Explained(DocumentSide.Revised, r, region))
                        {
                            continue;
                        }

                        // The pages are aligned by their top-left corners (VisualAlignment.TopLeft): move the area by the corners' offset.
                        PdfRectangle? oldArea = sameTurn
                            ? new PdfRectangle(
                                region.Left + oldCrop.Left - newCrop.Left, region.Bottom + oldCrop.Top - newCrop.Top,
                                region.Right + oldCrop.Left - newCrop.Left, region.Top + oldCrop.Top - newCrop.Top)
                            : null;
                        if (oldArea is { } shifted && Explained(DocumentSide.Original, o, shifted))
                        {
                            continue;
                        }

                        Insert(i, region.Top, new CompareChange(CompareChangeKind.VisualOnly, o, r, null, null, oldArea, region));
                        AddQuadLocked(DocumentSide.Revised, r, CompareChangeKind.VisualOnly, region);
                        if (oldArea is { } area)
                        {
                            AddQuadLocked(DocumentSide.Original, o, CompareChangeKind.VisualOnly, area);
                        }

                        added = true;
                    }
                }

                if (added)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                AddFailure(DocumentSide.Revised, r, [.. Collect(Original, originalBefore, exception), .. Collect(Revised, revisedBefore, null)]);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Whether a changed area overlaps a text change already on the page: the text change explains it.</summary>
    private bool Explained(DocumentSide side, int page, PdfRectangle area)
    {
        if (!_quads.TryGetValue((side, page), out List<(CompareChangeKind Kind, Quad Quad)>? quads))
        {
            return false;
        }

        foreach ((CompareChangeKind kind, Quad quad) in quads)
        {
            PdfRectangle b = quad.Bounds;
            if (kind is CompareChangeKind.Inserted or CompareChangeKind.Deleted or CompareChangeKind.Replaced
                && b.Left < area.Right && area.Left < b.Right && b.Bottom < area.Top && area.Bottom < b.Top)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Runs work that reads both documents: under the original's read and, inside it, the revision's, so an edit of either pauses
    /// the work and it runs again afterwards.
    /// </summary>
    private async Task<T> ReadBothAsync<T>(Func<CancellationToken, T> work, CancellationToken token)
    {
        if (Original.IsCooperative)
        {
            await Original.PauseAsync(token).ConfigureAwait(false);
        }

        return await Original.ReadAsync(
            outer => Revised.ReadAsync(work, outer).AsTask().GetAwaiter().GetResult(),
            token).ConfigureAwait(false);
    }

    private void AddFailure(DocumentSide side, int page, IReadOnlyList<Diagnostic> diagnostics)
    {
        lock (_lock)
        {
            int[] pairs = side == DocumentSide.Original ? _originalPair : _revisedPair;
            int pair = (uint)page < (uint)pairs.Length ? pairs[page] : 0;
            PagePair pages = pair < _pages.Length ? _pages[pair] : new PagePair(null, null);
            foreach ((int Pair, double Top, CompareChange Change) entry in _changes)
            {
                if (entry.Pair == pair && entry.Change.Kind == CompareChangeKind.Failed)
                {
                    return; // listed once per page pair, with what was reported first
                }
            }

            Insert(pair, double.PositiveInfinity, new CompareChange(CompareChangeKind.Failed, pages.OriginalPage, pages.RevisedPage, null, null, null, null)
            {
                Diagnostics = diagnostics,
            });
        }
    }

    private static int DiagnosticCount(DocumentSession session) => session.Document.Diagnostics.Count;

    /// <summary>The diagnostics a session's document recorded since <paramref name="before"/>, and the one a strict read stopped at.</summary>
    private static List<Diagnostic> Collect(DocumentSession session, int before, Exception? exception)
    {
        IReadOnlyList<Diagnostic> all = session.Document.Diagnostics;
        var diagnostics = new List<Diagnostic>();
        for (int i = before; i < all.Count; i++)
        {
            diagnostics.Add(all[i]);
        }

        if (exception is DiagnosticException { Diagnostic: { } stopped } && !diagnostics.Contains(stopped))
        {
            diagnostics.Add(stopped);
        }

        return diagnostics;
    }

    private void AddLocked(int pair, CompareChange change, DocumentSide side, int page, PdfRectangle area)
    {
        Insert(pair, area.Top, change);
        AddQuadLocked(side, page, change.Kind, area);
    }

    /// <summary>Inserts a change in page order, top to bottom within a page (larger y first), after the changes at the same place.</summary>
    private void Insert(int pair, double top, CompareChange change)
    {
        int index = _changes.Count;
        while (index > 0 && (_changes[index - 1].Pair > pair || (_changes[index - 1].Pair == pair && _changes[index - 1].Top < top)))
        {
            index--;
        }

        _changes.Insert(index, (pair, top, change));
        _snapshot = null;
    }

    private void AddQuadsLocked(DocumentSide side, int page, CompareChangeKind kind, IReadOnlyList<Quad> quads)
    {
        List<(CompareChangeKind Kind, Quad Quad)> list = QuadList(side, page);
        foreach (Quad quad in quads)
        {
            list.Add((kind, quad));
        }
    }

    private void AddQuadLocked(DocumentSide side, int page, CompareChangeKind kind, PdfRectangle area) =>
        QuadList(side, page).Add((kind, Quad.FromRectangle(Matrix.Identity, area.Left, area.Bottom, area.Right, area.Top)));

    private List<(CompareChangeKind Kind, Quad Quad)> QuadList(DocumentSide side, int page)
    {
        if (!_quads.TryGetValue((side, page), out List<(CompareChangeKind Kind, Quad Quad)>? list))
        {
            list = [];
            _quads[(side, page)] = list;
        }

        return list;
    }

    private static PdfRectangle? Bounds(IReadOnlyList<Quad> quads)
    {
        if (quads.Count == 0)
        {
            return null;
        }

        double left = double.MaxValue, bottom = double.MaxValue, right = double.MinValue, top = double.MinValue;
        foreach (Quad quad in quads)
        {
            PdfRectangle b = quad.Bounds;
            left = Math.Min(left, b.Left);
            bottom = Math.Min(bottom, b.Bottom);
            right = Math.Max(right, b.Right);
            top = Math.Max(top, b.Top);
        }

        return new PdfRectangle(left, bottom, right, top);
    }
}
