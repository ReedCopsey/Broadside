using System.Globalization;
using Broadside.Graphics;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// What the view's reading mode needs apart from its framework (issue #693): the open session's <see cref="ReflowDocument"/>, pages
/// read as the list scrolls to them (each once, its completion posted back to the UI thread), the reader's place across a mode switch,
/// and the text, sizes and notices the blocks are shown with.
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
        if (page < 0 || !layout.GetPageTransform(viewport, page).TryInvert(out Matrix toPage))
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
    }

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

        Read(document, pageIndex);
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
            if (!document.TryGetPage(page, out _))
            {
                Read(document, page);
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

    private async void Read(ReflowDocument document, int pageIndex)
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
                _pageRead(pageIndex);
            }
        });
    }

    private void OnChanged(object? sender, EventArgs e) => Post(() =>
    {
        _reading.Clear();
        _pageRead(-1);
    });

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
