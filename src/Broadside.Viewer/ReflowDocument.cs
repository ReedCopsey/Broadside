using System.Diagnostics.CodeAnalysis;
using Broadside.Layout;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// The reading mode of a document (issue #693): each page's content as blocks of native text in reading order (headings, paragraphs,
/// list items, tables, figures, captions and notes), which a shell shows as one column of its own text controls that wrap to the
/// view. Figures are rendered on demand at the shell's width; a page with no text to reflow is one image of the page.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §14.8.1 (tagged PDF exists so that content can be reflowed), §14.8.2.5 (page content order and logical content order),
/// §14.7.2 and §14.7.3 (the structure hierarchy and its types: heading levels). The blocks come from each page's layout tree
/// (<see cref="PdfPage.ExtractLayout(LayoutOptions)"/>): the structure tree on a tagged page, the order detected from the geometry on
/// an untagged one. Artifacts (running headers, footers, page numbers) are not in the tree, so they are not in the reading mode.
/// </para>
/// <para>
/// The text is not drawn through display lists (ADR 0006 covers page renders): it is native text, which the platform wraps, zooms and
/// reads aloud. Figures are rendered through <see cref="DocumentSession.RenderTileAsync"/>.
/// </para>
/// <para>
/// Each page is read once, off the UI thread through the session's read gate (in slices between frames in cooperative mode), and its
/// blocks are kept for the <see cref="ReflowOptions.CachedPages"/> pages read last. A page whose layout cannot be read is one
/// <see cref="ReflowBlockKind.PageImage"/> block with a <see cref="ReflowBlock.Diagnostic"/>: the reading mode never stops at a bad
/// page. Blocks are immutable. An edit of the document or a change of its pages drops what was read and raises <see cref="Changed"/>.
/// </para>
/// </remarks>
public sealed class ReflowDocument : IDisposable
{
    private readonly ReflowOptions _options;
    private readonly LayoutOptions _layout;
    private readonly Lock _gate = new();
    private readonly LinkedList<int> _recent = [];
    private readonly Dictionary<int, (IReadOnlyList<ReflowBlock> Blocks, long Edits, LinkedListNode<int> Node)> _pages = [];
    private PageLoads<IReadOnlyList<ReflowBlock>> _loads = new();
    private bool _disposed;

    private ReflowDocument(DocumentSession session, ReflowOptions options)
    {
        Session = session;
        _options = new ReflowOptions
        {
            IncludeFigures = options.IncludeFigures,
            JoinHyphens = options.JoinHyphens,
            CachedPages = options.CachedPages,
        };
        LayoutOptions source = options.LayoutOptions ?? new LayoutOptions();
        _layout = new LayoutOptions
        {
            ContentOptions = source.ContentOptions,
            Detection = source.Detection,
            IncludeHiddenContent = source.IncludeHiddenContent,
        };
        session.PagesChanged += OnPagesChanged;
    }

    /// <summary>Raised when what was read is out of date: the document's pages changed. Read the pages shown again.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the session the reading mode reads.</summary>
    public DocumentSession Session { get; }

    /// <summary>Gets the number of pages.</summary>
    public int PageCount => Session.PageCount;

    /// <summary>Creates the reading mode of a session's document. No page is read until one is asked for.</summary>
    /// <param name="session">The session.</param>
    /// <param name="options">How pages are read, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Stops the creation.</param>
    /// <returns>The reading mode.</returns>
    /// <remarks>ISO 32000-2 §14.8.1.</remarks>
    public static ValueTask<ReflowDocument> CreateAsync(DocumentSession session, ReflowOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(session.IsClosed, session);
#pragma warning disable CA2000 // the caller owns the reading mode it asked for
        return ValueTask.FromResult(new ReflowDocument(session, options ?? new ReflowOptions()));
#pragma warning restore CA2000
    }

    /// <summary>Reads a page's blocks: from the cache, or from its layout tree, extracted off the UI thread.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="cancellationToken">Stops waiting; the read goes on for others that wait for the same page.</param>
    /// <returns>The blocks in reading order, never empty: a page with no text to reflow is one <see cref="ReflowBlockKind.PageImage"/> block.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page.</exception>
    /// <remarks>ISO 32000-2 §14.8.2.5 and §14.8.4.</remarks>
    public async ValueTask<IReadOnlyList<ReflowBlock>> ReadPageAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (TryGetPage(pageIndex, out IReadOnlyList<ReflowBlock>? cached))
        {
            return cached;
        }

        long edits = Session.EditCount;
        PageLoads<IReadOnlyList<ReflowBlock>> loads = _loads;
        IReadOnlyList<ReflowBlock> blocks = await loads.LoadAsync(pageIndex, () => LoadAsync(pageIndex), cancellationToken).ConfigureAwait(true);
        if (ReferenceEquals(loads, _loads) && edits == Session.EditCount)
        {
            Keep(pageIndex, blocks, edits);
        }

        return blocks;
    }

    /// <summary>Gets a page's blocks when they are read and still current.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="blocks">The blocks, when read.</param>
    /// <returns>Whether the page's blocks are read.</returns>
    public bool TryGetPage(int pageIndex, [NotNullWhen(true)] out IReadOnlyList<ReflowBlock>? blocks)
    {
        lock (_gate)
        {
            if (_pages.TryGetValue(pageIndex, out var entry) && entry.Edits == Session.EditCount)
            {
                _recent.Remove(entry.Node);
                _recent.AddFirst(entry.Node);
                blocks = entry.Blocks;
                return true;
            }
        }

        blocks = null;
        return false;
    }

    /// <summary>
    /// Maps a position on a page to the reading mode, for switching from the pages: the first block, in reading order, that overlaps
    /// <paramref name="area"/> (the part of the page in view), else the first block below its top.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The area, in the page's default user space.</param>
    /// <returns>The block's index among the page's blocks (<see cref="ReflowBlock.Index"/>), 0 when no block lies at or below the area,
    /// or -1 when the page is not read yet (<see cref="ReadPageAsync"/>).</returns>
    /// <remarks>Going the other way, a shell shows a block's <see cref="ReflowBlock.Bounds"/> on its page (<see cref="IDocumentViewer.Reveal"/>).</remarks>
    public int FindBlock(int pageIndex, PdfRectangle area)
    {
        if (!TryGetPage(pageIndex, out IReadOnlyList<ReflowBlock>? blocks))
        {
            return -1;
        }

        int below = -1;
        double belowTop = double.NegativeInfinity;
        for (int index = 0; index < blocks.Count; index++)
        {
            if (blocks[index].Bounds is not { } bounds)
            {
                continue;
            }

            if (bounds.Left <= area.Right && bounds.Right >= area.Left && bounds.Bottom <= area.Top && bounds.Top >= area.Bottom)
            {
                return index;
            }

            // Not in the area: the highest block that starts below its top is next in view.
            if (bounds.Top < area.Bottom && bounds.Top > belowTop)
            {
                below = index;
                belowTop = bounds.Top;
            }
        }

        return Math.Max(below, 0);
    }

    /// <summary>Returns the tile that shows a block's area of its page at a width: a figure, or a whole page image.</summary>
    /// <param name="block">A block with <see cref="ReflowBlock.Bounds"/>.</param>
    /// <param name="pixelWidth">The width to show it at, in device pixels.</param>
    /// <param name="cancellationToken">Stops loading the page.</param>
    /// <returns>The tile, for <see cref="DocumentSession.RenderTileAsync"/>.</returns>
    /// <exception cref="ArgumentException">The block has no bounds, or the width is not positive.</exception>
    /// <remarks>ISO 32000-2 §8.3.2.2 and §14.8.4.8.5.</remarks>
    public async ValueTask<Tile> GetFigureTileAsync(ReflowBlock block, double pixelWidth, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Bounds is not { Width: > 0, Height: > 0 } bounds)
        {
            throw new ArgumentException("The block has no area on its page.", nameof(block));
        }

        if (!(pixelWidth > 0) || double.IsInfinity(pixelWidth))
        {
            throw new ArgumentException("The width must be positive and finite.", nameof(pixelWidth));
        }

        PdfPage page = await Session.ReadPageAsync(block.PageIndex, cancellationToken).ConfigureAwait(true);

        // Never larger than 4 pixels per point: a figure of a few points is not blown up to the whole width.
        double scale = Math.Clamp(pixelWidth / (bounds.Width * page.UserUnit), 0.05, 4);
        PixelRectangle region = new RenderOptions().WithScale(scale).WithRegion(bounds).GetPixelRectangle(page);
        return new Tile(block.PageIndex, scale, region);
    }

    /// <summary>Renders a block's area of its page at a width: a figure, or a whole page image.</summary>
    /// <param name="block">A block with <see cref="ReflowBlock.Bounds"/>.</param>
    /// <param name="pixelWidth">The width to show it at, in device pixels.</param>
    /// <param name="cancellationToken">Stops the render.</param>
    /// <returns>The pixels (premultiplied BGRA, as tiles are); the caller disposes them.</returns>
    /// <exception cref="ArgumentException">The block has no bounds, or the width is not positive.</exception>
    /// <remarks>ISO 32000-2 §8.3.2.2 and §14.8.4.8.5. Through <see cref="DocumentSession.RenderTileAsync"/>, so the session's color filter applies.</remarks>
    public async Task<Bitmap> RenderFigureAsync(ReflowBlock block, double pixelWidth, CancellationToken cancellationToken = default)
    {
        Tile tile = await GetFigureTileAsync(block, pixelWidth, cancellationToken).ConfigureAwait(true);
        var surface = new CopySurface();
        await Session.RenderTileAsync(tile, surface, cancellationToken).ConfigureAwait(true);
        return surface.Pixels ?? throw new OperationCanceledException(cancellationToken);
    }

    /// <summary>Stops following the session's page changes and drops what was read.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Session.PagesChanged -= OnPagesChanged;
        Drop();
    }

    private async Task<IReadOnlyList<ReflowBlock>> LoadAsync(int pageIndex)
    {
        PdfPage page = await Session.ReadPageAsync(pageIndex, CancellationToken.None).ConfigureAwait(false);
        PdfRectangle box = page.CropBox;
        try
        {
            if (Session.IsRemote)
            {
                await Session.PrefetchClosureAsync(page, CancellationToken.None).ConfigureAwait(false);
            }

            LayoutTree tree = await Session.ReadInSlicesAsync(
                () => page.BeginLayoutExtraction(_layout),
                static (work, budget) => work.Continue(budget),
                static work => work.Result,
                CancellationToken.None).ConfigureAwait(false);
            if (Session.IsCooperative)
            {
                await Session.PauseAsync(CancellationToken.None).ConfigureAwait(false); // the blocks are built in a step of their own
            }

            return await Session.ReadAsync(_ => ReflowBuilder.Build(tree, pageIndex, box, _options), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not ObjectDisposedException)
        {
            // Lenient: a page whose layout cannot be read is shown as its image, and the reading mode goes on.
            return [ReflowBuilder.PageImage(pageIndex, box, exception.Message)];
        }
    }

    private void Keep(int pageIndex, IReadOnlyList<ReflowBlock> blocks, long edits)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_pages.Remove(pageIndex, out var old))
            {
                _recent.Remove(old.Node);
            }

            _pages[pageIndex] = (blocks, edits, _recent.AddFirst(pageIndex));
            while (_pages.Count > _options.CachedPages && _recent.Last is { } last)
            {
                _recent.RemoveLast();
                _pages.Remove(last.Value);
            }
        }
    }

    private void Drop()
    {
        lock (_gate)
        {
            _pages.Clear();
            _recent.Clear();
            _loads = new PageLoads<IReadOnlyList<ReflowBlock>>();
        }
    }

    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        Drop();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Keeps a copy of the one tile presented to it.</summary>
    private sealed class CopySurface : IRenderSurface
    {
        public Bitmap? Pixels { get; private set; }

        public void Present(Tile tile, Bitmap pixels)
        {
            var copy = new Bitmap(pixels.Width, pixels.Height);
            int rowBytes = pixels.Width * 4;
            for (int y = 0; y < pixels.Height; y++)
            {
                pixels.GetRow(y)[..rowBytes].CopyTo(copy.GetRow(y));
            }

            Pixels?.Dispose();
            Pixels = copy;
        }
    }
}
