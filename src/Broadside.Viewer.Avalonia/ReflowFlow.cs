using System.Collections.ObjectModel;
using System.Globalization;
using Broadside.Graphics;

namespace Broadside.Viewer.Avalonia;

/// <summary>
/// One row of the reading mode's list: a page that is not read yet (a placeholder), the heading row of a read page, or one of its blocks.
/// </summary>
/// <param name="PageIndex">The page.</param>
/// <param name="Block">The block, or <see langword="null"/> for a placeholder or a page's heading row.</param>
/// <param name="IsRead">Whether the page is read: <see langword="false"/> for a placeholder.</param>
internal sealed record ReflowItem(int PageIndex, ReflowBlock? Block, bool IsRead);

/// <summary>
/// What the view's reading mode needs apart from its framework (issue #693): the open session's <see cref="ReflowDocument"/>, pages
/// read as the list scrolls to them (each once, its completion posted back to the UI thread), the list's rows (<see cref="Items"/>: a
/// placeholder per page until it is read, then its heading row and blocks), the reader's place across a mode switch, and the text,
/// sizes and notices the blocks are shown with.
/// </summary>
internal sealed class ReflowFlow : IDisposable
{
    /// <summary>The smallest text scale.</summary>
    public const double MinScale = 0.5;

    /// <summary>The largest text scale.</summary>
    public const double MaxScale = 4;

    /// <summary>Pages read ahead of and behind the first one in view.</summary>
    private const int Around = 2;

    private static readonly string[] SafeSchemes = ["http", "https", "mailto", "ftp", "tel"];

    private readonly Action<int> _pageRead;
    private readonly SynchronizationContext? _context;
    private readonly HashSet<int> _reading = [];
    private ReflowDocument? _document;

    /// <summary>Initializes a new instance of the <see cref="ReflowFlow"/> class.</summary>
    /// <param name="pageRead">Called on the UI thread with a page whose blocks were read, or -1 when everything read was dropped.</param>
    public ReflowFlow(Action<int> pageRead)
    {
        _pageRead = pageRead;
        _context = SynchronizationContext.Current;
    }

    /// <summary>Gets the reading mode of the open session, once <see cref="Attach"/> made it.</summary>
    public ReflowDocument? Document => _document;

    /// <summary>Gets the rows of a native list: a placeholder per page until it is read, then its heading row and its blocks.</summary>
    public ObservableCollection<ReflowItem> Items { get; } = [];

    /// <summary>Gets the number of pages, 0 while nothing is attached.</summary>
    public int PageCount => _document?.PageCount ?? 0;

    /// <summary>Clamps a text scale to what the reading mode shows.</summary>
    /// <param name="scale">The scale.</param>
    /// <returns>The scale in [<see cref="MinScale"/>, <see cref="MaxScale"/>]; 1 for a value that is not a number.</returns>
    public static double ClampScale(double scale) => double.IsNaN(scale) ? 1 : Math.Clamp(scale, MinScale, MaxScale);

    /// <summary>The size of a block's text relative to the body text: larger for headings by level, smaller for captions and notes.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The factor.</returns>
    public static double SizeFactor(ReflowBlock block) => block.Kind switch
    {
        ReflowBlockKind.Heading => block.Level switch
        {
            1 => 1.75,
            2 => 1.45,
            3 => 1.25,
            4 => 1.1,
            _ => 1,
        },
        ReflowBlockKind.Caption or ReflowBlockKind.Note => 0.875,
        _ => 1,
    };

    /// <summary>The note a page image is shown with: why its page is an image.</summary>
    /// <param name="block">A <see cref="ReflowBlockKind.PageImage"/> block.</param>
    /// <param name="strings">The view's text.</param>
    /// <param name="culture">The view's culture.</param>
    /// <returns>The note.</returns>
    public static string Notice(ReflowBlock block, IViewerStrings? strings, CultureInfo? culture) => block.Diagnostic switch
    {
        null => ViewerStrings.Resolve(strings, "reflow.noText", culture),
        "vertical" => ViewerStrings.Resolve(strings, "reflow.vertical", culture),
        { } reason => ViewerStrings.Resolve(strings, "reflow.error", culture, reason),
    };

    /// <summary>
    /// The event a run linking to an address raises when it is followed: its link annotation and URI action, as the annotation layer
    /// raises them in the page view (issue #808). The view opens nothing itself: the app decides, through <c>ActionRequested</c>.
    /// </summary>
    /// <param name="span">The run.</param>
    /// <returns>The event, or <see langword="null"/> when the run links to no address.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.5 (link annotations) and §12.6.4.8 (URI actions).</remarks>
    public static ViewerActionEventArgs? LinkAction(ReflowSpan span) =>
        span.Link is not null && span.Annotation is { } annotation ? new ViewerActionEventArgs(annotation, span.Action, null) : null;

    /// <summary>The tooltip of a run linking to an address: the address it opens.</summary>
    /// <param name="span">The run.</param>
    /// <param name="strings">The view's text.</param>
    /// <param name="culture">The view's culture.</param>
    /// <returns>The tooltip.</returns>
    public static string LinkTip(ReflowSpan span, IViewerStrings? strings, CultureInfo? culture) =>
        ViewerStrings.Resolve(strings, "reflow.link", culture, span.Link?.AbsoluteUri ?? string.Empty);

    /// <summary>A link's address when it is safe to follow from the view: http, https, mailto, ftp or tel; otherwise <see langword="null"/>.</summary>
    /// <param name="link">The link.</param>
    /// <returns>The address, or <see langword="null"/>.</returns>
    public static string? SafeLink(Uri? link) =>
        link is { IsAbsoluteUri: true } && SafeSchemes.Contains(link.Scheme, StringComparer.OrdinalIgnoreCase) ? link.AbsoluteUri : null;

    /// <summary>The part of the current page in view: the page, and its area in default user space.</summary>
    /// <param name="layout">The page layout.</param>
    /// <param name="viewport">The viewport.</param>
    /// <returns>The page and area; the whole page when the viewport cannot be mapped.</returns>
    public static (int PageIndex, PdfRectangle? Area) VisibleArea(PageLayout layout, in Viewport viewport)
    {
        int page = layout.GetCurrentPage(viewport);
        if (page < 0 || !layout.GetPageTransform(viewport, page).TryInvert(out Broadside.Graphics.Matrix toPage))
        {
            return (Math.Max(page, 0), null);
        }

        PathPoint a = toPage.Transform(0, 0);
        PathPoint b = toPage.Transform(viewport.Width, viewport.Height);
        return (page, new PdfRectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
    }

    /// <summary>Makes the reading mode of <paramref name="session"/>, or keeps the one it has.</summary>
    /// <param name="session">The open session.</param>
    /// <returns>The reading mode.</returns>
    public ReflowDocument Attach(DocumentSession session)
    {
        if (_document is { } current && ReferenceEquals(current.Session, session))
        {
            return current;
        }

        Detach();
        // CreateAsync completes at once: it reads nothing until a page is asked for.
        ReflowDocument document = ReflowDocument.CreateAsync(session).AsTask().GetAwaiter().GetResult();
        document.Changed += OnChanged;
        _document = document;
        ResetItems();
        return document;
    }

    /// <summary>Drops the reading mode (the document closed or changed).</summary>
    public void Detach()
    {
        if (_document is { } document)
        {
            document.Changed -= OnChanged;
            document.Dispose();
            _document = null;
        }

        _reading.Clear();
        Items.Clear();
    }

    /// <summary>The row of a block, or of its page's first row when the page is not read; -1 when there is none.</summary>
    /// <param name="pageIndex">The page.</param>
    /// <param name="block">The block's index on the page.</param>
    /// <returns>The row.</returns>
    public int IndexOf(int pageIndex, int block)
    {
        int first = FirstRow(pageIndex);
        if (first < 0)
        {
            return -1;
        }

        int row = first + 1 + Math.Max(block, 0);
        return Items[first].IsRead && row < Items.Count && Items[row].PageIndex == pageIndex ? row : first;
    }

    /// <summary>Gets the page a row is on, for the list's first row in view.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The page, or -1 for no row.</returns>
    public int PageOf(int row) => (uint)row < (uint)Items.Count ? Items[row].PageIndex : -1;

    /// <summary>Reads the page a mode switch starts at and finds the block in view there.</summary>
    /// <param name="session">The open session.</param>
    /// <param name="pageIndex">The current page.</param>
    /// <param name="area">The part of it in view, or <see langword="null"/> for its top.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The block's index on the page.</returns>
    public async Task<int> EnterAsync(DocumentSession session, int pageIndex, PdfRectangle? area, CancellationToken cancellationToken = default)
    {
        ReflowDocument document = Attach(session);
        if (document.PageCount == 0)
        {
            return 0;
        }

        pageIndex = Math.Clamp(pageIndex, 0, document.PageCount - 1);
        await document.ReadPageAsync(pageIndex, cancellationToken).ConfigureAwait(true);
        Fill(document, pageIndex);
        Request(pageIndex);
        return area is { } visible ? Math.Max(document.FindBlock(pageIndex, visible), 0) : 0;
    }

    /// <summary>Gets a page's blocks when they are read; otherwise starts reading it and returns <see langword="null"/>.</summary>
    /// <param name="pageIndex">The page.</param>
    /// <returns>The blocks, or <see langword="null"/> while the page is read.</returns>
    public IReadOnlyList<ReflowBlock>? Blocks(int pageIndex)
    {
        if (_document is not { } document || (uint)pageIndex >= (uint)document.PageCount)
        {
            return null;
        }

        if (document.TryGetPage(pageIndex, out IReadOnlyList<ReflowBlock>? blocks))
        {
            return blocks;
        }

        _ = ReadAsync(document, pageIndex);
        return null;
    }

    /// <summary>Reads the pages around the first one in view, so they are there before the list scrolls to them.</summary>
    /// <param name="firstVisible">The first page in view.</param>
    public void Request(int firstVisible)
    {
        if (_document is not { } document)
        {
            return;
        }

        int last = Math.Min(document.PageCount - 1, firstVisible + Around);
        for (int page = Math.Max(0, firstVisible - Around); page <= last; page++)
        {
            if (document.TryGetPage(page, out _))
            {
                Fill(document, page);
            }
            else
            {
                _ = ReadAsync(document, page);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        ReflowDocument? document = _document;
        Detach();
        document?.Dispose(); // Detach disposed it already; disposing twice does nothing
    }

    private async Task ReadAsync(ReflowDocument document, int pageIndex)
    {
        if (!_reading.Add(pageIndex))
        {
            return;
        }

        try
        {
            await document.ReadPageAsync(pageIndex).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // a page that cannot be read shows its placeholder; the reading mode goes on
        catch (Exception)
#pragma warning restore CA1031
        {
            return;
        }
        finally
        {
            Post(() => _reading.Remove(pageIndex));
        }

        Post(() =>
        {
            if (ReferenceEquals(document, _document))
            {
                Fill(document, pageIndex);
                _pageRead(pageIndex);
            }
        });
    }

    private void OnChanged(object? sender, EventArgs e) => Post(() =>
    {
        _reading.Clear();
        ResetItems();
        _pageRead(-1);
    });

    private void ResetItems()
    {
        Items.Clear();
        for (int page = 0; page < PageCount; page++)
        {
            Items.Add(new ReflowItem(page, null, false));
        }
    }

    /// <summary>Replaces a page's placeholder with its heading row and blocks.</summary>
    private void Fill(ReflowDocument document, int pageIndex)
    {
        int first = FirstRow(pageIndex);
        if (first < 0 || Items[first].IsRead || !document.TryGetPage(pageIndex, out IReadOnlyList<ReflowBlock>? blocks))
        {
            return;
        }

        Items[first] = new ReflowItem(pageIndex, null, true);
        for (int index = 0; index < blocks.Count; index++)
        {
            Items.Insert(first + 1 + index, new ReflowItem(pageIndex, blocks[index], true));
        }
    }

    // The rows are in page order: the first row of a page by binary search.
    private int FirstRow(int pageIndex)
    {
        int low = 0;
        int high = Items.Count - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            int page = Items[middle].PageIndex;
            if (page < pageIndex)
            {
                low = middle + 1;
            }
            else
            {
                if (page == pageIndex)
                {
                    found = middle;
                }

                high = middle - 1;
            }
        }

        return found;
    }

    private void Post(Action action)
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            action();
        }
        else
        {
            _context.Post(static state => ((Action)state!)(), action);
        }
    }
}
