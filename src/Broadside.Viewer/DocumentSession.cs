// RS0026: the open entry points follow the core's rule (every asynchronous overload ends in a defaulted cancellation token), so
// several overloads of OpenAsync carry an optional parameter. Options are overloads, never optional.
#pragma warning disable RS0026, RS0027
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using Broadside.Content;
using Broadside.Graphics;
using Broadside.Rendering;
using Broadside.Security;

namespace Broadside.Viewer;

/// <summary>
/// One open document in a viewer: owns the document, its engine and options and the tile backends (the backend choice), caches page
/// geometry, builds display lists off the UI thread with cancellation and renders tiles onto an <see cref="IRenderSurface"/>.
/// Framework-neutral: every UI shell (Blazor, WPF, MAUI, Avalonia) drives the same session.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.7.3.3 (pages), §14.11.2 (the crop box is displayed) and §10.7.1 (rendering through display lists).
/// Spec #33 story 54 and viewer capabilities 1, 2 and 5.
/// </para>
/// <para>
/// Every operation is asynchronous and never blocks its caller: in <see cref="ViewerThreading.Background"/> mode the work runs on
/// thread-pool workers; in <see cref="ViewerThreading.Cooperative"/> mode (the browser) it runs on the caller's thread in slices with
/// yields between them. Finished tiles are presented on the context that awaited the render. Display lists come from the document's
/// own cache (<see cref="PdfOptions.DisplayListCacheBudget"/>), so the tiles of one page at any zoom share one list. Pages of a
/// remote document (<see cref="OpenAsync(HttpClient, Uri, CancellationToken)"/>) are prefetched before use, which is
/// how a browser reaches them (<see cref="PdfPageCollection.PrefetchAsync"/>).
/// </para>
/// <para>
/// Closing (<see cref="Dispose"/> or <see cref="DisposeAsync"/>) cancels pending work; once it has stopped, the session disposes its
/// backends and the document, and every pooled tile buffer is back in its pool. <see cref="DisposeAsync"/> completes then.
/// Safe to use from several threads; the document must not be edited while the session reads it.
/// </para>
/// </remarks>
public sealed class DocumentSession : IDisposable, IAsyncDisposable
{
    /// <summary>The most paused list builds a cooperative session keeps (issue #365).</summary>
    private const int MaxSlicedBuilds = 4;

    /// <summary>The most display lists built under a non-default optional-content state the session keeps.</summary>
    private const int MaxStateLists = 16;

    private readonly bool _remote;
    private readonly string? _path; // the file the document reads from, which a save must not replace (issue #664)
    private readonly List<EditHistory> _histories = [];
    private readonly bool _cooperative;
    private readonly TimeSpan _sliceBudget;
    private readonly DisplayIntent _intent;
    private readonly bool _transientFieldAppearances;
    private readonly Func<ITileBackend>? _backendFactory;
    private readonly bool _scaledImageDecode;
    private readonly double _imageSamplesPerPixel;
    private readonly Func<CancellationToken, ValueTask> _yield;
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _closing = new();
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _slots;
    private readonly Stack<ITileBackend> _idleBackends = new();
    private PageMetrics?[] _metrics;
    private readonly Dictionary<(int Page, DisplayLayers Layers), PendingBuild> _builds = [];
    private readonly Dictionary<(int Page, DisplayLayers Layers), DisplayListBuild> _slicedBuilds = [];
    private readonly Queue<(int Page, DisplayLayers Layers)> _slicedOrder = new();
    private readonly DocumentGate? _reads;
    private int _pending;
    private bool _closed;
    private bool _cancelIssued;
    private bool _releasing;
    private long _pixelBytes;
    private long _presented;
    private long _cancelled;
    private long _edits;
    private long _savedEdits; // EditCount at open or at the last save: IsModified compares them (issue #664)
    private long _pageVersion; // advances when the page list changes (ReloadPages, issue #654)
    private int _liveBackends;
    private volatile ColorFilter _colorFilter;
    private volatile PdfOptionalContentState? _optionalContentState;
    private volatile bool _redactionPreview;
    private readonly Dictionary<(int Page, DisplayLayers Layers), (DisplayList List, long Edits, PdfOptionalContentState State)> _stateLists = [];
    private readonly Queue<(int Page, DisplayLayers Layers)> _stateListOrder = new();

    private DocumentSession(PdfDocument document, ViewerOptions options, bool remote, string? path = null)
    {
        Document = document;
        _remote = remote;
        _path = path is null ? null : Path.GetFullPath(path);
        _cooperative = options.IsCooperative;
        _sliceBudget = options.SliceBudget;
        _intent = options.Intent;
        _transientFieldAppearances = options.TransientFieldAppearances;
        _backendFactory = options.BackendFactory;
        _scaledImageDecode = options.ScaledImageDecode;
        _imageSamplesPerPixel = options.ImageSamplesPerPixel;
        _yield = options.Yield ?? YieldAsync;
        _slots = new SemaphoreSlim(options.MaxConcurrency, options.MaxConcurrency);
        MaxConcurrency = options.MaxConcurrency;
        _metrics = new PageMetrics?[document.Pages.Count];
        _reads = _cooperative ? null : new DocumentGate();
        RemoteRenderer = options.RemoteRenderer;
        _colorFilter = options.ColorFilter;
        Strings = options.Strings ?? ViewerStrings.Default;
        Culture = options.Culture;
    }

    /// <summary>Gets the table of the text the session's components show (the options' <see cref="ViewerOptions.Strings"/>, or the default).</summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    public IViewerStrings Strings { get; }

    /// <summary>Gets the culture the session's components show text in, or <see langword="null"/> to follow <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>.</summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    public System.Globalization.CultureInfo? Culture { get; }

    /// <summary>Gets the text for a key in the session's table and culture (see <see cref="ViewerStrings.Resolve"/>).</summary>
    internal string Text(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(Strings, key, Culture, arguments);

    /// <summary>Gets the document. The session owns it and disposes it when it closes.</summary>
    public PdfDocument Document { get; }

    /// <summary>Gets the renderer that draws the tiles it accepts outside the viewer's thread, if the options selected one.</summary>
    /// <remarks>Spec #33 viewer capability 1 (#357). A shell keeps overlays in tiles of their own when it is set.</remarks>
    public IRemoteTileRenderer? RemoteRenderer { get; }

    /// <summary>Gets whether the document is read through range requests (pages are prefetched before use).</summary>
    internal bool IsRemote => _remote;

    /// <summary>Gets whether the session works on its caller's thread in slices (the browser) instead of on thread-pool workers.</summary>
    internal bool IsCooperative => _cooperative;

    /// <summary>Gets how many edits have started (<see cref="BeginEdit"/>): work done in slices compares it to notice one between them.</summary>
    internal long EditCount => Interlocked.Read(ref _edits);

    /// <summary>Gets the longest piece of drawing work run between yields in cooperative mode.</summary>
    internal TimeSpan SliceBudget => _sliceBudget;

    /// <summary>Yields between cooperative slices of work (the options' yield): what background work in the browser waits on.</summary>
    internal ValueTask PauseAsync(CancellationToken cancellationToken) => _yield(cancellationToken);

    /// <summary>Gets the most tiles drawn at once.</summary>
    internal int MaxConcurrency { get; }

    /// <summary>
    /// Gets the backends the session has created and not yet disposed (rented, idle or drawing). Each holds pooled scratch buffers
    /// until it is disposed, so this is zero once a closed session has released everything it took from the pools.
    /// </summary>
    internal int LiveBackends => Volatile.Read(ref _liveBackends);

    /// <summary>Gets the number of pages.</summary>
    public int PageCount => Volatile.Read(ref _metrics).Length;

    /// <summary>
    /// Raised on the editing thread after the document's pages were moved, rotated, inserted or removed (a <see cref="PageOrganizer"/>
    /// edit, or its undo and redo): every cache keyed by page index is out of date. Lay the pages out again
    /// (<see cref="PageLayout.Anchor(PageLayout, in Viewport, IReadOnlyList{int})"/> keeps the page in view), and read the page labels
    /// and the outline again. The session's own components (the tile scheduler, the annotation layer, the search, the selection and
    /// the accessibility bridge) reset themselves first.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.7.3 (the page tree). Issue #654.</remarks>
    public event EventHandler<PagesChangedEventArgs>? PagesChanged;

    /// <summary>Raised before <see cref="PagesChanged"/>, for the session's own components, so they are reset before the app hears of it.</summary>
    internal event EventHandler<PagesChangedEventArgs>? PagesChanging;

    /// <summary>Gets a number that changes whenever the page list does: a render started before a change is dropped, not presented.</summary>
    internal long PageVersion => Interlocked.Read(ref _pageVersion);

    /// <summary>
    /// Gets or sets the color filter tiles are drawn with from now on, such as <see cref="Rendering.ColorFilter.DarkMode"/>; the
    /// options' <see cref="ViewerOptions.ColorFilter"/> at first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Spec #33 viewer capability 9 (smart dark mode). The filter runs over each finished tile, its paper included, and leaves the
    /// pixels images cover as they are (see <see cref="Rendering.ColorFilter.DarkMode"/>). It never changes a display list: changing it
    /// builds nothing again. Tiles already drawn keep their pixels, so redraw them after a change
    /// (<see cref="TileScheduler.Invalidate(int, DisplayLayers)"/> for every page; the old pixels stay on screen until the new ones
    /// replace them).
    /// </para>
    /// <para>
    /// The backend draws the filter itself when it can (<see cref="SoftwareTileBackend"/>) and otherwise through the software
    /// rasterizer (<see cref="ITileBackend.Begin(DisplayList, Bitmap, in Matrix, Rendering.ColorFilter, CancellationToken)"/>); a remote
    /// renderer that cannot draw it leaves the tiles to the session (<see cref="IRemoteTileRenderer.CanRender(in Tile, Rendering.ColorFilter)"/>).
    /// Safe to set from any thread; a tile takes the filter in force when its drawing starts.
    /// </para>
    /// </remarks>
    public ColorFilter ColorFilter
    {
        get => _colorFilter;
        set => _colorFilter = value;
    }

    /// <summary>
    /// Gets or sets the optional-content state display lists are built with from now on: which layers (optional content groups) show.
    /// <see langword="null"/>, the default, uses the default configuration's states (<see cref="PdfOptionalContentProperties.GetDefaultStates"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// ISO 32000-2 §8.11.2 (groups) and §8.11.4 (configurations). Layer toggles change only the content options of the display-list
    /// build: a change drops the lists built under the old state, paused builds included, and every
    /// <see cref="TileScheduler"/> of the session invalidates all its tiles, so they draw again under the new state; every
    /// <see cref="AnnotationLayer"/> reads its loaded pages again, so an annotation whose <c>OC</c> is now hidden stops taking part
    /// (<see cref="Broadside.Annotations.PdfAnnotation.IsVisible(PdfOptionalContentState)"/>). The document's own list cache keeps no
    /// list built with a state (<see cref="PdfPage.CreateDisplayList(Content.ContentOptions)"/>); the session keeps a few of them until
    /// the state or the document changes.
    /// </para>
    /// <para>The state must come from this session's document (<see cref="PdfDocument.OptionalContent"/>). Set it on the UI thread.</para>
    /// </remarks>
    public PdfOptionalContentState? OptionalContentState
    {
        get => _optionalContentState;
        set
        {
            if (ReferenceEquals(value, _optionalContentState))
            {
                return;
            }

            _optionalContentState = value;
            DropSlicedBuilds(-1);
            lock (_gate)
            {
                _stateLists.Clear();
                _stateListOrder.Clear();
                _builds.Clear(); // a build under way keeps its waiters; new requests build under the new state
            }

            OptionalContentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised on the setter's thread after <see cref="OptionalContentState"/> changed: the schedulers and layers of the session follow it.</summary>
    internal event EventHandler? OptionalContentChanged;

    /// <summary>Gets a value indicating whether the session has been closed.</summary>
    public bool IsClosed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>Gets what the session is doing and holding right now.</summary>
    public SessionStatistics Statistics
    {
        get
        {
            lock (_gate)
            {
                return new SessionStatistics(_pending, Interlocked.Read(ref _pixelBytes), Interlocked.Read(ref _presented), Interlocked.Read(ref _cancelled));
            }
        }
    }

    /// <summary>Opens the document at a path with default options.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static DocumentSession Open(string path) => Open(path, null);

    /// <summary>Opens a document from a stream with default options; the caller keeps the stream open for the session's lifetime.</summary>
    /// <param name="stream">The stream; readable and seekable.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static DocumentSession Open(Stream stream) => Open(stream, null);

    /// <summary>Opens a document held in memory with default options.</summary>
    /// <param name="bytes">The file's bytes, which must not change while the session is open.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static DocumentSession Open(ReadOnlyMemory<byte> bytes) => Open(bytes, null);

    /// <summary>Opens a document from a stream asynchronously with default options.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static Task<DocumentSession> OpenAsync(Stream stream, CancellationToken cancellationToken = default) =>
        OpenAsync(stream, null, cancellationToken);

    /// <summary>Opens a remote document over HTTP range requests with default options, first page first.</summary>
    /// <param name="httpClient">The client the requests go through.</param>
    /// <param name="uri">The document's address.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5 and Annex F. Spec #33 viewer capability 5.</remarks>
    public static Task<DocumentSession> OpenAsync(HttpClient httpClient, Uri uri, CancellationToken cancellationToken = default) =>
        OpenAsync(httpClient, uri, null, cancellationToken);

    /// <summary>Opens the document at a path.</summary>
    /// <param name="path">The file.</param>
    /// <param name="options">The session's options, or <see langword="null"/> for defaults.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static DocumentSession Open(string path, ViewerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(path);
        options ??= new ViewerOptions();
        PdfEngine engine = EngineOf(options);
        PdfDocument document = OpenWithPrompt(
            options,
            Path.GetFileName(path),
            options.Credentials,
            credentials => credentials is null ? engine.Open(path) : engine.Open(path, credentials));
        return new DocumentSession(document, options, remote: false, path);
    }

    /// <summary>Opens a document from a stream, which the caller keeps open for the session's lifetime and disposes after it.</summary>
    /// <param name="stream">The stream; readable and seekable.</param>
    /// <param name="options">The session's options, or <see langword="null"/> for defaults.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static DocumentSession Open(Stream stream, ViewerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new ViewerOptions();
        PdfEngine engine = EngineOf(options);
        string? name = NameOf(stream);
        if (options.PasswordPrompt is not null && !stream.CanSeek)
        {
            // A retry reads the file again: a stream that cannot seek is read once, into memory.
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            ReadOnlyMemory<byte> bytes = copy.GetBuffer().AsMemory(0, (int)copy.Length);
            return new DocumentSession(OpenWithPrompt(options, name, options.Credentials, credentials => OpenBytes(engine, bytes, credentials)), options, remote: false);
        }

        long start = stream.CanSeek ? stream.Position : -1;
        PdfDocument document = OpenWithPrompt(options, name, options.Credentials, credentials =>
        {
            if (start >= 0)
            {
                stream.Position = start;
            }

            return credentials is null ? engine.Open(stream) : engine.Open(stream, credentials);
        });
        return new DocumentSession(document, options, remote: false);
    }

    /// <summary>Opens a document held in memory.</summary>
    /// <param name="bytes">The file's bytes, which must not change while the session is open.</param>
    /// <param name="options">The session's options, or <see langword="null"/> for defaults.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static DocumentSession Open(ReadOnlyMemory<byte> bytes, ViewerOptions? options)
    {
        options ??= new ViewerOptions();
        PdfEngine engine = EngineOf(options);
        PdfDocument document = OpenWithPrompt(options, null, options.Credentials, credentials => OpenBytes(engine, bytes, credentials));
        return new DocumentSession(document, options, remote: false);
    }

    /// <summary>
    /// Opens a document from a stream asynchronously (a browser file or a network stream): a stream that cannot seek is read into memory
    /// without blocking.
    /// </summary>
    /// <param name="stream">The stream, which the caller keeps open for the session's lifetime when it can seek.</param>
    /// <param name="options">The session's options, or <see langword="null"/> for defaults.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5.</remarks>
    public static async Task<DocumentSession> OpenAsync(Stream stream, ViewerOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new ViewerOptions();
        PdfEngine engine = EngineOf(options);
        string? name = NameOf(stream);
        Func<PdfCredentials?, CancellationToken, Task<PdfDocument>> open;
        if (options.Credentials is not null || (options.PasswordPrompt is not null && !stream.CanSeek))
        {
            // Read once into memory: credentials open bytes, and a retry after a prompt reads the file again.
            var copy = new MemoryStream();
            await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
            ReadOnlyMemory<byte> bytes = copy.GetBuffer().AsMemory(0, (int)copy.Length);
            open = (credentials, _) => Task.FromResult(OpenBytes(engine, bytes, credentials));
        }
        else
        {
            long start = stream.CanSeek ? stream.Position : -1;
            open = (credentials, token) =>
            {
                if (start >= 0)
                {
                    stream.Position = start;
                }

                return credentials is null ? engine.OpenAsync(stream, token) : engine.OpenAsync(stream, credentials, token);
            };
        }

        PdfDocument document = await OpenWithPromptAsync(options, name, options.Credentials, canPrompt: true, open, cancellationToken).ConfigureAwait(false);
        return new DocumentSession(document, options, remote: false);
    }

    /// <summary>
    /// Opens the document at a path asynchronously: the file is opened on a worker, and an encrypted file the options' credentials do
    /// not open is prompted for (<see cref="ViewerOptions.PasswordPrompt"/>) on the calling thread, which is how a view opens its
    /// <c>Source</c>.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="options">The session's options, or <see langword="null"/> for defaults.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <exception cref="PdfPasswordException">
    /// The document has a user password and neither the credentials nor the prompt's answers opened it, or the prompt canceled.
    /// </exception>
    /// <remarks>ISO 32000-2 §7.5 and §7.6.4.1. Issue #664.</remarks>
    public static async Task<DocumentSession> OpenAsync(string path, ViewerOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        options ??= new ViewerOptions();
        PdfEngine engine = EngineOf(options);
        PdfDocument document = await OpenWithPromptAsync(
            options,
            Path.GetFileName(path),
            options.Credentials,
            canPrompt: true,
            (credentials, token) => Task.Run(() => credentials is null ? engine.Open(path) : engine.Open(path, credentials), token),
            cancellationToken).ConfigureAwait(false);
        return new DocumentSession(document, options, remote: false, path);
    }

    /// <summary>
    /// Opens a remote document over HTTP range requests, first page first: pages are fetched as they are needed, and before each use
    /// the session prefetches what the page needs, so this works where synchronous fetching is impossible (the browser).
    /// </summary>
    /// <param name="httpClient">The client the requests go through.</param>
    /// <param name="uri">The document's address.</param>
    /// <param name="options">The session's options, or <see langword="null"/> for defaults.</param>
    /// <param name="cancellationToken">Stops the open.</param>
    /// <returns>The session; the caller closes it.</returns>
    /// <remarks>ISO 32000-2 §7.5 and Annex F (linearized files). Spec #33 viewer capability 5.</remarks>
    public static async Task<DocumentSession> OpenAsync(HttpClient httpClient, Uri uri, ViewerOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(uri);
        options ??= new ViewerOptions();
        PdfEngine engine = EngineOf(options);
        string? name = uri.IsAbsoluteUri && uri.Segments is [.., var last] && last.Length > 1 ? Uri.UnescapeDataString(last.TrimEnd('/')) : null;
        PdfDocument document = await OpenWithPromptAsync(
            options,
            name,
            credentials: null,
            canPrompt: options.Engine is null, // a prompted password goes into an engine built from the document options
            (credentials, token) => (credentials is null ? engine : RemoteEngine(options, credentials)).OpenAsync(httpClient, uri, token),
            cancellationToken).ConfigureAwait(false);
        return new DocumentSession(document, options, remote: true);
    }

    /// <summary>Returns a page's cached geometry, if it has been loaded.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="metrics">The geometry, when known.</param>
    /// <returns><see langword="true"/> when the page's geometry is cached.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page does not exist.</exception>
    /// <remarks>ISO 32000-2 §14.11.2.</remarks>
    public bool TryGetPageMetrics(int pageIndex, out PageMetrics metrics)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        lock (_gate)
        {
            if ((uint)pageIndex < (uint)_metrics.Length && _metrics[pageIndex] is { } known)
            {
                metrics = known;
                return true;
            }
        }

        metrics = default;
        return false;
    }

    /// <summary>Returns a page's geometry, loading the page first if needed (a remote page is prefetched), and caches it.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="cancellationToken">Stops the load.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page does not exist.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <remarks>ISO 32000-2 §7.7.3.3 and §14.11.2.</remarks>
    public async ValueTask<PageMetrics> GetPageMetricsAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        if (TryGetPageMetrics(pageIndex, out PageMetrics metrics))
        {
            return metrics;
        }

        CancellationTokenSource operation = Enter(cancellationToken);
        try
        {
            await ReadPageAsync(pageIndex, operation.Token).ConfigureAwait(false);
            TryGetPageMetrics(pageIndex, out metrics);
            return metrics;
        }
        finally
        {
            Exit(operation);
        }
    }

    /// <summary>
    /// Returns a page's display list, built off the UI thread (or after a yield in cooperative mode) and kept in the document's cache,
    /// so every tile of the page at every zoom replays the same list.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="layers">The layers the list holds.</param>
    /// <param name="cancellationToken">Stops the build at its next check (every 1,024 operators and inside long image decodes).</param>
    /// <returns>The list.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled or the session closed.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <remarks>ISO 32000-2 §8.2 and §12.5 (layers).</remarks>
    public async ValueTask<DisplayList> GetDisplayListAsync(int pageIndex, DisplayLayers layers = DisplayLayers.All, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource operation = Enter(cancellationToken);
        try
        {
            PdfPage page = await ReadPageAsync(pageIndex, operation.Token).ConfigureAwait(false);
            return await BuildAsync(pageIndex, page, layers, operation.Token).ConfigureAwait(false);
        }
        finally
        {
            Exit(operation);
        }
    }

    /// <summary>Returns the tile that covers a whole page at a scale.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="scale">Pixels per point.</param>
    /// <param name="rotation">Rotation added to the page's own, a multiple of 90 degrees.</param>
    /// <param name="cancellationToken">Stops loading the page.</param>
    /// <returns>The tile, its region the whole page's pixels.</returns>
    /// <remarks>ISO 32000-2 §14.11.2.</remarks>
    public async ValueTask<Tile> GetPageTileAsync(int pageIndex, double scale, int rotation = 0, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource operation = Enter(cancellationToken);
        try
        {
            PdfPage page = await ReadPageAsync(pageIndex, operation.Token).ConfigureAwait(false);
            PixelRectangle region = new RenderOptions().WithScale(scale).WithRotation(rotation).GetPixelRectangle(page);
            return new Tile(pageIndex, scale, region) { Rotation = rotation };
        }
        finally
        {
            Exit(operation);
        }
    }

    /// <summary>
    /// Renders one tile from the page's cached display list and presents it to <paramref name="surface"/> on the awaiting context. A
    /// render cancelled by its token or by closing the session never reaches the surface.
    /// </summary>
    /// <param name="tile">The tile.</param>
    /// <param name="surface">Where the finished pixels go.</param>
    /// <param name="cancellationToken">Stops the render.</param>
    /// <returns>A task that completes once the tile has been presented.</returns>
    /// <exception cref="ArgumentException">The tile's region is empty or its scale is not positive.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled or the session closed.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <remarks>ISO 32000-2 §8.3.2.2 and §10.7.1. Spec #33 viewer capabilities 1 and 2.</remarks>
    public async Task RenderTileAsync(Tile tile, IRenderSurface surface, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (tile.Region.Width <= 0 || tile.Region.Height <= 0 || !(tile.Scale > 0) || double.IsInfinity(tile.Scale))
        {
            throw new ArgumentException("A tile needs a non-empty region and a positive, finite scale.", nameof(tile));
        }

        CancellationTokenSource operation = Enter(cancellationToken);
        CancellationToken token = operation.Token;
        long version = PageVersion;
        bool slot = false;
        ITileBackend? backend = null;
        try
        {
            PdfPage page = await ReadPageAsync(tile.PageIndex, token).ConfigureAwait(true);
            DisplayList list = await BuildAsync(tile.PageIndex, page, tile.Layers, token).ConfigureAwait(true);
            Matrix transform = await GetTileTransformAsync(page, tile, token).ConfigureAwait(true);
            if (list.OperationCount == 0 && (tile.Layers & DisplayLayers.Content) == 0 && surface is IEmptyTileSink empty)
            {
                // An overlay with nothing on it: the scheduler keeps it without pixels (#357).
                token.ThrowIfCancellationRequested();
                ThrowIfPagesChanged(version, token);
                empty.PresentEmpty(tile);
                Interlocked.Increment(ref _presented);
                return;
            }

            await _slots.WaitAsync(token).ConfigureAwait(true);
            slot = true;
            backend = RentBackend();
            await DrawAndPresentAsync(tile, surface, backend, list, transform, version, token).ConfigureAwait(true);
            Interlocked.Increment(ref _presented);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Interlocked.Increment(ref _cancelled);
            throw;
        }
        finally
        {
            if (backend is not null)
            {
                ReturnBackend(backend);
            }

            if (slot)
            {
                _slots.Release();
            }

            Exit(operation);
        }
    }

    /// <summary>Renders a whole page at a scale as one tile and presents it to <paramref name="surface"/>.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="scale">Pixels per point.</param>
    /// <param name="surface">Where the finished pixels go.</param>
    /// <param name="cancellationToken">Stops the render.</param>
    /// <returns>The tile presented.</returns>
    /// <remarks>ISO 32000-2 §10.7.1 and §14.11.2.</remarks>
    public async Task<Tile> RenderPageAsync(int pageIndex, double scale, IRenderSurface surface, CancellationToken cancellationToken = default)
    {
        Tile tile = await GetPageTileAsync(pageIndex, scale, 0, cancellationToken).ConfigureAwait(true);
        await RenderTileAsync(tile, surface, cancellationToken).ConfigureAwait(true);
        return tile;
    }

    /// <summary>
    /// Starts an edit of <see cref="Document"/> on the calling thread (the UI thread): in <see cref="ViewerThreading.Background"/> mode it
    /// stops the reads that workers have in progress (page loads, display-list builds and page-model loads, which start again after
    /// the edit) and holds new ones until the returned scope is disposed. Edit the document only inside such a scope while the session
    /// reads it; <see cref="AnnotationLayer"/>'s edits take one themselves.
    /// </summary>
    /// <returns>The edit's scope; dispose it when the edit is done (then invalidate the tiles it touched).</returns>
    /// <exception cref="InvalidOperationException">Another thread is editing the document.</exception>
    /// <remarks>
    /// Spec #33 viewer capability 1 (#357): the thread-safety contract, concurrent reads and renders, single-threaded mutation. Tile
    /// replays read only the finished display list and go on. In <see cref="ViewerThreading.Cooperative"/> mode every read runs on the
    /// caller's thread, so the scope does nothing.
    /// </remarks>
    public IDisposable BeginEdit()
    {
        bool modified = IsModified;
        IDisposable scope = BeginEditCore();
        if (!modified)
        {
            try
            {
                ModifiedChanged?.Invoke(this, EventArgs.Empty);
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }

        return scope;
    }

    /// <summary>
    /// Gets a value indicating whether the document was edited (<see cref="BeginEdit"/>) since it was opened or last saved with
    /// <see cref="SaveAsync(Stream, CancellationToken)"/>.
    /// </summary>
    /// <remarks>
    /// Not a spec feature (issue #664). Every edit made through the session's components counts, an undo or a redo included, so an
    /// edit undone back to the saved state still counts as a change; <see cref="EditHistory.IsModified"/> tells those apart.
    /// </remarks>
    public bool IsModified => EditCount != Interlocked.Read(ref _savedEdits);

    /// <summary>Raised on the editing thread when <see cref="IsModified"/> changes: at the first edit after an open or a save, and after a save.</summary>
    /// <remarks>Not a spec feature (issue #664). A view raises its own <c>Closing</c> event with the value before it replaces the document.</remarks>
    public event EventHandler? ModifiedChanged;

    /// <summary>
    /// Saves the document to a stream: by default as an incremental update after the file's bytes (§7.5.6), so a signed file keeps its
    /// signatures, or as a complete file where an update cannot be written (a file whose cross-reference information was rebuilt) and
    /// for a remote document.
    /// </summary>
    /// <param name="output">Where to write, from its current position; not disposed.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>A task that completes, on the caller's context, once the file is written.</returns>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <exception cref="NotSupportedException">The document cannot be saved as asked (see <see cref="PdfDocument.Save(Stream, PdfSaveOptions)"/>).</exception>
    /// <remarks>
    /// <para>
    /// ISO 32000-2 §7.5 (the file structure) and §7.5.6 (incremental updates). Call it on the editing thread (the UI thread): it writes
    /// the live document inside <see cref="BeginEdit"/>, so no worker reads it meanwhile (appearances may be generated as it writes),
    /// and a paused cooperative build is dropped. A remote document's missing bytes are fetched first (<see cref="PdfDocument.ReadAsync{T}"/>).
    /// </para>
    /// <para>
    /// Once written, <see cref="IsModified"/> is <see langword="false"/> and every <see cref="EditHistory"/> of the session is marked
    /// saved (<see cref="EditHistory.MarkSaved"/>). A save that fails leaves both as they were. Reading repairs are in the document's
    /// diagnostics already; the save adds or hides none.
    /// </para>
    /// </remarks>
    public Task SaveAsync(Stream output, CancellationToken cancellationToken = default) => SaveToStreamAsync(output, null, cancellationToken);

    /// <summary>Saves the document to a stream as <paramref name="options"/> say (see <see cref="SaveAsync(Stream, CancellationToken)"/>).</summary>
    /// <param name="output">Where to write, from its current position; not disposed.</param>
    /// <param name="options">How to lay the file out.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>A task that completes, on the caller's context, once the file is written.</returns>
    /// <remarks>ISO 32000-2 §7.5 and §7.5.6. Issue #664.</remarks>
    public Task SaveAsync(Stream output, PdfSaveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return SaveToStreamAsync(output, options, cancellationToken);
    }

    /// <summary>
    /// Saves the document to a file, replacing it: written to a temporary file beside it and moved over it once complete, as
    /// <see cref="SaveAsync(Stream, CancellationToken)"/> writes it.
    /// </summary>
    /// <param name="path">The file. Not the file the session reads the document from.</param>
    /// <param name="cancellationToken">Cancels the writes; a canceled save leaves an existing file as it was.</param>
    /// <returns>A task that completes, on the caller's context, once the file is written.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or names the file the session reads from.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <remarks>ISO 32000-2 §7.5 and §7.5.6. Issue #664.</remarks>
    public Task SaveAsync(string path, CancellationToken cancellationToken = default) => SaveToFileAsync(path, null, cancellationToken);

    /// <summary>Saves the document to a file as <paramref name="options"/> say (see <see cref="SaveAsync(string, CancellationToken)"/>).</summary>
    /// <param name="path">The file. Not the file the session reads the document from.</param>
    /// <param name="options">How to lay the file out.</param>
    /// <param name="cancellationToken">Cancels the writes; a canceled save leaves an existing file as it was.</param>
    /// <returns>A task that completes, on the caller's context, once the file is written.</returns>
    /// <remarks>ISO 32000-2 §7.5 and §7.5.6. Issue #664.</remarks>
    public Task SaveAsync(string path, PdfSaveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return SaveToFileAsync(path, options, cancellationToken);
    }

    /// <summary>Takes in an <see cref="EditHistory"/> of this session, which a save marks saved.</summary>
    internal void AttachHistory(EditHistory history)
    {
        lock (_gate)
        {
            _histories.Add(history);
        }
    }

    private Task SaveToStreamAsync(Stream output, PdfSaveOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        return SaveCoreAsync(
            chosen => _remote ? WriteRemoteAsync(chosen, (bytes, token) => output.WriteAsync(bytes, token).AsTask(), cancellationToken) : Document.SaveAsync(output, chosen, cancellationToken),
            options);
    }

    private Task SaveToFileAsync(string path, PdfSaveOptions? options, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (_path is { } source && string.Equals(source, Path.GetFullPath(path), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The session reads the document from this file; save to another file.", nameof(path));
        }

        return SaveCoreAsync(
            chosen => _remote ? WriteRemoteAsync(chosen, (bytes, token) => File.WriteAllBytesAsync(path, bytes, token), cancellationToken) : Document.SaveAsync(path, chosen, cancellationToken),
            options);
    }

    private async Task SaveCoreAsync(Func<PdfSaveOptions, Task> write, PdfSaveOptions? options)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        bool fallback = options is null && Document.DefaultSaveOptions is null && !_remote;
        PdfSaveOptions chosen = options ?? Document.DefaultSaveOptions ?? new PdfSaveOptions().WithIncrementalUpdate(!_remote);
        bool modified = IsModified;
        long edits;
        using (BeginEditCore())
        {
            edits = EditCount;
            try
            {
                await write(chosen).ConfigureAwait(true);
            }
            catch (NotSupportedException) when (fallback)
            {
                // The default incremental update cannot be written (a rebuilt cross-reference table): planned before any byte is
                // written, so the output is untouched and a complete file goes there instead.
                await write(new PdfSaveOptions()).ConfigureAwait(true);
            }
        }

        Interlocked.Exchange(ref _savedEdits, edits);
        if (IsModified)
        {
            return; // an edit started while the file was written: it is not in the file
        }

        EditHistory[] histories;
        lock (_gate)
        {
            histories = [.. _histories];
        }

        foreach (EditHistory history in histories)
        {
            history.MarkSaved();
        }

        if (modified)
        {
            ModifiedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task WriteRemoteAsync(PdfSaveOptions options, Func<byte[], CancellationToken, Task> write, CancellationToken cancellationToken)
    {
        // The writer reads the whole file synchronously: each range it misses is fetched and the save runs again.
        byte[] bytes = await Document.ReadAsync(
            document =>
            {
                using var buffer = new MemoryStream();
                document.Save(buffer, options);
                return buffer.ToArray();
            },
            cancellationToken).ConfigureAwait(true);
        await write(bytes, cancellationToken).ConfigureAwait(true);
    }

    private EditScope BeginEditCore()
    {
        DropSlicedBuilds(-1); // a paused list build must not continue over an edit (issue #365)
        Interlocked.Increment(ref _edits); // nor a paused extraction (issue #546)
        if (_reads is not { } reads)
        {
            return EditScope.None;
        }

        reads.BeginEdit();
        return new EditScope(reads.EndEdit);
    }

    /// <summary>
    /// Reads the document off the caller's thread: on a worker in <see cref="ViewerThreading.Background"/> mode, outside any edit
    /// (<see cref="BeginEdit"/>); on the caller's thread in cooperative mode. A remote document's read fetches what it misses
    /// asynchronously (<see cref="PdfDocument.ReadAsync{T}"/>): what a page's prefetch does not reach, such as the structure tree
    /// of a linearized file, which lies after its pages (issue #417).
    /// </summary>
    internal async ValueTask<T> ReadAsync<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken)
    {
        if (_reads is not { } reads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _remote ? await ReadRemoteAsync(work, cancellationToken).ConfigureAwait(false) : work(cancellationToken);
        }

        CancellationTokenSource operation = Enter(cancellationToken);
        try
        {
            return _remote
                ? await ReadRemoteAsync(reads, work, operation.Token).ConfigureAwait(false)
                : await reads.ReadAsync(work, operation.Token).ConfigureAwait(false);
        }
        finally
        {
            Exit(operation);
        }
    }

    /// <summary>
    /// Runs a page-model step that reads the document, such as a text or layout extraction (issue #546): in cooperative mode on the
    /// caller's thread in slices of the slice budget, with a yield before it and between its slices, started again when the document
    /// is edited between two slices; otherwise in one call, as <see cref="ReadAsync{T}"/> runs it. <paramref name="begin"/> starts the
    /// step; <paramref name="step"/> continues it for a budget and returns whether it is done; <paramref name="result"/> reads what it
    /// made. A remote document whose step reaches data not fetched yet runs it in one call, fetching what it misses.
    /// </summary>
    internal async ValueTask<TResult> ReadInSlicesAsync<TWork, TResult>(
        Func<TWork> begin, Func<TWork, TimeSpan, bool> step, Func<TWork, TResult> result, CancellationToken cancellationToken)
        where TWork : IDisposable
    {
        if (!_cooperative)
        {
            return await ReadAsync(_ => RunToEnd(begin, step, result), cancellationToken).ConfigureAwait(false);
        }

        TimeSpan budget = _sliceBudget;
        while (true)
        {
            await _yield(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_closed, this);
            long edits = EditCount;
            bool edited = false;
            try
            {
                // Issue #584: each slice is pending work, so closing the session between two slices releases the document only once
                // the running slice has returned; the next slice then sees the session closed.
                using TWork work = InSlice(static begin => begin(), begin);
                while (!InSlice(static state => state.step(state.work, state.budget), (step, work, budget)))
                {
                    await _yield(cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    ObjectDisposedException.ThrowIf(_closed, this);
                    if (EditCount != edits)
                    {
                        edited = true; // what the slices read so far may have changed: start again
                        break;
                    }
                }

                if (!edited)
                {
                    return InSlice(static state => state.result(state.work), (result, work));
                }
            }
            catch (PdfRangeNotLoadedException) when (_remote)
            {
                return await ReadAsync(_ => RunToEnd(begin, step, result), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private T InSlice<TState, T>(Func<TState, T> slice, TState state)
    {
        EnterPending();
        try
        {
            return slice(state);
        }
        finally
        {
            ExitPending();
        }
    }

    private static TResult RunToEnd<TWork, TResult>(Func<TWork> begin, Func<TWork, TimeSpan, bool> step, Func<TWork, TResult> result)
        where TWork : IDisposable
    {
        using TWork work = begin();
        step(work, Timeout.InfiniteTimeSpan);
        return result(work);
    }

    /// <summary>
    /// Takes in a change of the document's page list (issue #654), made inside <see cref="BeginEdit"/> on the editing thread: the page
    /// geometry of pages that only moved is kept under their new index (never read again), that of changed pages is read now, list
    /// builds keyed by the old indices are forgotten, renders already started are dropped instead of presented, and
    /// <see cref="PagesChanged"/> is raised.
    /// </summary>
    /// <param name="oldToNew">For each page before the change, its index after it, or -1 when it was removed.</param>
    /// <param name="changed">The indices, after the change, of pages that were not there before or whose geometry changed (a rotation).</param>
    internal void ReloadPages(IReadOnlyList<int> oldToNew, IReadOnlyCollection<int> changed)
    {
        ArgumentNullException.ThrowIfNull(oldToNew);
        ArgumentNullException.ThrowIfNull(changed);
        PdfPageCollection pages = Document.Pages;
        int count = pages.Count;
        var metrics = new PageMetrics?[count];
        var args = new PagesChangedEventArgs(oldToNew, count, changed);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            PageMetrics?[] previous = _metrics;
            for (int old = 0; old < previous.Length && old < oldToNew.Count; old++)
            {
                int index = oldToNew[old];
                if (index >= 0 && index < count && previous[old] is { } known && !args.IsModified(index))
                {
                    metrics[index] = known with { Index = index };
                }
            }

            // Builds in progress for the old indices finish for whoever waits on them, but no new request joins them.
            _builds.Clear();
            Interlocked.Increment(ref _pageVersion);
            Volatile.Write(ref _metrics, metrics);
        }

        foreach (int index in changed)
        {
            if ((uint)index < (uint)count && !_remote)
            {
                PageMetrics read = PageMetrics.Of(index, pages[index]);
                lock (_gate)
                {
                    metrics[index] = read;
                }
            }
        }

        DropSlicedBuilds(-1);
        PagesChanging?.Invoke(this, args);
        PagesChanged?.Invoke(this, args);
    }

    private void ThrowIfPagesChanged(long version, CancellationToken token)
    {
        if (Interlocked.Read(ref _pageVersion) != version)
        {
            // The tile's page index names another page now (or none): the render is dropped, never presented (issue #654).
            Interlocked.Increment(ref _cancelled);
            throw new OperationCanceledException("The document's pages changed while the tile rendered.", token);
        }
    }

    /// <summary>Closes the session: cancels pending work; the backends and the document are released once that work has stopped.</summary>
    public void Dispose() => _ = CloseAsync();

    /// <summary>Closes the session and completes once pending work has stopped and every resource is released.</summary>
    /// <returns>A task that completes when the session is fully released.</returns>
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);

    private static PdfEngine EngineOf(ViewerOptions options) =>
        options.Engine ?? new PdfEngine(options.DocumentOptions ?? new PdfOptions());

    private static PdfDocument OpenBytes(PdfEngine engine, ReadOnlyMemory<byte> bytes, PdfCredentials? credentials) =>
        credentials is null ? engine.Open(bytes) : engine.Open(bytes, credentials);

    private static string? NameOf(Stream stream) => stream is FileStream file ? Path.GetFileName(file.Name) : null;

    /// <summary>An engine like <see cref="EngineOf"/>'s that opens a remote document with a prompted password, which it does not keep.</summary>
    private static PdfEngine RemoteEngine(ViewerOptions options, PdfCredentials credentials)
    {
        // The engine copies its options: the password is on them only while it is built.
        PdfOptions document = options.DocumentOptions ?? new PdfOptions();
        document.WithCredentials(credentials);
        try
        {
            return new PdfEngine(document);
        }
        finally
        {
            document.WithCredentials(null);
        }
    }

    /// <summary>
    /// Opens with <paramref name="credentials"/> and, when the document wants a password the options' prompt can give, asks it and opens
    /// again (ISO 32000-2 §7.6.4.1), up to <see cref="ViewerOptions.MaxPasswordAttempts"/> times. Synchronous: the prompt is asked on the
    /// calling thread and waited for.
    /// </summary>
    private static PdfDocument OpenWithPrompt(ViewerOptions options, string? name, PdfCredentials? credentials, Func<PdfCredentials?, PdfDocument> open)
    {
        if (PromptOf(options, credentials, canPrompt: true) is not { } prompt)
        {
            return open(credentials);
        }

        PdfPasswordException failed;
        try
        {
            return open(credentials);
        }
        catch (PdfPasswordException exception)
        {
            failed = exception;
        }

        for (int attempt = 1; ; attempt++)
        {
            ValueTask<string?> asked = prompt.RequestAsync(name, failed.Failure, attempt, CancellationToken.None);
            string? password = asked.IsCompleted ? asked.Result : asked.AsTask().GetAwaiter().GetResult();
            if (password is null)
            {
                ExceptionDispatchInfo.Throw(failed); // canceled: the open fails as it did without a prompt
            }

            try
            {
                return open(new PdfPassword(password)); // used for this open and dropped
            }
            catch (PdfPasswordException exception) when (attempt < options.MaxPasswordAttempts)
            {
                failed = exception;
            }
        }
    }

    /// <summary>
    /// As <see cref="OpenWithPrompt"/>, asynchronously: the prompt is asked on the synchronization context the open started on (the
    /// UI thread), whatever thread the failed attempt ended on.
    /// </summary>
    private static async Task<PdfDocument> OpenWithPromptAsync(
        ViewerOptions options,
        string? name,
        PdfCredentials? credentials,
        bool canPrompt,
        Func<PdfCredentials?, CancellationToken, Task<PdfDocument>> open,
        CancellationToken cancellationToken)
    {
        if (PromptOf(options, credentials, canPrompt) is not { } prompt)
        {
            return await open(credentials, cancellationToken).ConfigureAwait(false);
        }

        SynchronizationContext? context = SynchronizationContext.Current;
        int limit = options.MaxPasswordAttempts;
        PdfPasswordException failed;
        try
        {
            return await open(credentials, cancellationToken).ConfigureAwait(false);
        }
        catch (PdfPasswordException exception)
        {
            failed = exception;
        }

        for (int attempt = 1; ; attempt++)
        {
            string? password = await AskAsync(prompt, context, name, failed.Failure, attempt, cancellationToken).ConfigureAwait(false);
            if (password is null)
            {
                ExceptionDispatchInfo.Throw(failed); // canceled: the open fails as it did without a prompt
            }

            try
            {
                return await open(new PdfPassword(password), cancellationToken).ConfigureAwait(false); // used for this open and dropped
            }
            catch (PdfPasswordException exception) when (attempt < limit)
            {
                failed = exception;
            }
        }
    }

    private static IPasswordPrompt? PromptOf(ViewerOptions options, PdfCredentials? credentials, bool canPrompt) =>
        canPrompt && credentials is not PdfCertificateCredentials ? options.PasswordPrompt : null;

    private static Task<string?> AskAsync(
        IPasswordPrompt prompt, SynchronizationContext? context, string? name, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
    {
        if (context is null || ReferenceEquals(SynchronizationContext.Current, context))
        {
            return prompt.RequestAsync(name, failure, attempt, cancellationToken).AsTask();
        }

        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Post(_ => _ = AskOnContextAsync(prompt, answer, name, failure, attempt, cancellationToken), null);
        return answer.Task;
    }

    private static async Task AskOnContextAsync(
        IPasswordPrompt prompt, TaskCompletionSource<string?> answer, string? name, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
    {
        try
        {
            answer.TrySetResult(await prompt.RequestAsync(name, failure, attempt, cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException exception)
        {
            answer.TrySetCanceled(exception.CancellationToken);
        }
#pragma warning disable CA1031 // the prompt's failure is the open's
        catch (Exception exception)
#pragma warning restore CA1031
        {
            answer.TrySetException(exception);
        }
    }

    private static async ValueTask YieldAsync(CancellationToken cancellationToken) => await Task.Yield();

    private async Task DrawAndPresentAsync(Tile tile, IRenderSurface surface, ITileBackend backend, DisplayList list, Matrix transform, long version, CancellationToken token)
    {
        ColorFilter filter = _colorFilter;
        using var target = new Bitmap(tile.Region.Width, tile.Region.Height);
        long bytes = (long)target.Stride * target.Height;
        Interlocked.Add(ref _pixelBytes, bytes);
        try
        {
            if ((tile.Layers & DisplayLayers.Content) != 0)
            {
                target.Pixels.Fill(byte.MaxValue); // the paper: opaque white, premultiplied BGRA
            }

            // Platform image decoders decode the tile's images first (#372); the replay below never waits on them.
            await backend.PrefetchImagesAsync(list, transform, tile.Region.Width, tile.Region.Height, token).ConfigureAwait(true);
            if (_cooperative)
            {
                // The render outlives the presentation: a tile its backend left on the device (ADR 0012) is read back for a surface
                // that reads pixels, and dropped by the render's disposal before the bitmap is released (#380).
                using ITileRender rendering = backend.Begin(list, target, transform, filter, token);
                while (!rendering.RenderSlice(_sliceBudget))
                {
                    await _yield(token).ConfigureAwait(true);
                }

                // A render cancelled after its last slice still never reaches the surface.
                token.ThrowIfCancellationRequested();
                ThrowIfPagesChanged(version, token);
                if (!surface.AcceptsDevicePixels)
                {
                    rendering.ReadBack();
                }

                surface.Present(tile, target);
            }
            else
            {
                await Task.Run(
                    () =>
                    {
                        using ITileRender rendering = backend.Begin(list, target, transform, filter, token);
                        rendering.RenderSlice(Timeout.InfiniteTimeSpan);
                        rendering.ReadBack(); // the render ends before the tile is presented
                    },
                    token).ConfigureAwait(true);
                token.ThrowIfCancellationRequested();
                ThrowIfPagesChanged(version, token);
                surface.Present(tile, target);
            }
        }
        finally
        {
            Interlocked.Add(ref _pixelBytes, -bytes);
        }
    }

    internal async ValueTask<PdfPage> ReadPageAsync(int pageIndex, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        long version = PageVersion;
        PdfPage page;
        PageMetrics metrics;
        if (_reads is { } reads && _remote)
        {
            // A remote page's prefetch reads the document (its page, annotation and resource collections): an edit cancels it and it
            // starts again afterwards. The geometry is read under the same lease.
            (page, metrics) = await PrefetchPageAsync(reads, pageIndex, token).ConfigureAwait(false);
        }
        else if (_remote)
        {
            page = await Document.Pages.PrefetchAsync(pageIndex, token).ConfigureAwait(false);
            metrics = PageMetrics.Of(pageIndex, page);
        }
        else if (_reads is null)
        {
            page = Document.Pages[pageIndex];
            metrics = PageMetrics.Of(pageIndex, page);
        }
        else if (_reads.TryEnterRead())
        {
            // No edit in progress: the page object and its geometry are read here, so requests for a page arrive at its list build
            // together and share it.
            try
            {
                page = Document.Pages[pageIndex];
                metrics = PageMetrics.Of(pageIndex, page);
            }
            finally
            {
                _reads.ExitRead();
            }
        }
        else
        {
            // An edit is in progress: read after it, on a worker.
            (page, metrics) = await ReadPageAsync(_reads, pageIndex, token).ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (version == _pageVersion)
            {
                _metrics[pageIndex] ??= metrics; // a page read before the pages changed is not the page at that index now
            }
        }

        return page;
    }

    // The lambdas live in methods of their own: a lambda that captures a parameter makes the compiler allocate its closure on every
    // call of the method that declares the parameter, so ReadPageAsync and BuildCoreAsync would allocate even in cooperative mode.
    private Task<(PdfPage, PageMetrics)> ReadPageAsync(DocumentGate reads, int pageIndex, CancellationToken token) =>
        reads.ReadAsync(
            _ =>
            {
                PdfPage page = Document.Pages[pageIndex];
                return (page, PageMetrics.Of(pageIndex, page));
            },
            token);

    private Task<T> ReadRemoteAsync<T>(Func<CancellationToken, T> work, CancellationToken token) => Document.ReadAsync(_ => work(token), token);

    private Task<T> ReadRemoteAsync<T>(DocumentGate reads, Func<CancellationToken, T> work, CancellationToken token) =>
        reads.ReadAsync(read => Task.Run(() => Document.ReadAsync(_ => work(read), read), read), token);

    private Task<(PdfPage, PageMetrics)> PrefetchPageAsync(DocumentGate reads, int pageIndex, CancellationToken token) =>
        reads.ReadAsync(
            async read =>
            {
                PdfPage page = await Document.Pages.PrefetchAsync(pageIndex, read).ConfigureAwait(false);
                return (page, PageMetrics.Of(pageIndex, page));
            },
            token);

    /// <summary>Fetches a remote page's whole closure (what it uses beyond the hints) as a read, so an edit never races it.</summary>
    internal Task PrefetchClosureAsync(PdfPage page, CancellationToken token) =>
        _reads is { } reads ? PrefetchClosureAsync(reads, page, token) : page.PrefetchAsync(token);

    private static Task<bool> PrefetchClosureAsync(DocumentGate reads, PdfPage page, CancellationToken token) =>
        reads.ReadAsync(
            async read =>
            {
                await page.PrefetchAsync(read).ConfigureAwait(false);
                return true;
            },
            token);

    /// <summary>The tile's device transform, read under a lease in background mode so an edit of the page's geometry never races it.</summary>
    private ValueTask<Matrix> GetTileTransformAsync(PdfPage page, Tile tile, CancellationToken token)
    {
        if (_reads is not { } reads)
        {
            return ValueTask.FromResult(GetTileTransform(page, tile));
        }

        if (reads.TryEnterRead())
        {
            try
            {
                return ValueTask.FromResult(GetTileTransform(page, tile));
            }
            finally
            {
                reads.ExitRead();
            }
        }

        return new ValueTask<Matrix>(ReadTileTransformAsync(reads, page, tile, token));
    }

    private static Task<Matrix> ReadTileTransformAsync(DocumentGate reads, PdfPage page, Tile tile, CancellationToken token) =>
        reads.ReadAsync(_ => GetTileTransform(page, tile), token);

    private Task<DisplayList> BuildOnWorkerAsync(PdfPage page, DisplayLayers layers, PdfOptionalContentState? state, CancellationToken token) =>
        _reads!.ReadAsync(read => page.CreateDisplayList(layers, _intent, ListOptions(state, read)), token);

    /// <summary>Builds (or takes from the document's cache) a page's list on the calling thread: the tile scheduler's cooperative path.</summary>
    // Form-field widgets without an appearance draw a transient one (#218): display only, the document is left as it is.
    private ContentOptions ListOptions(CancellationToken token) => ListOptions(_optionalContentState, token);

    private ContentOptions ListOptions(PdfOptionalContentState? state, CancellationToken token) =>
        new ContentOptions().WithCancellation(token).WithTransientFieldAppearances(_transientFieldAppearances).WithOptionalContentState(state)
            .WithRedactionPreview(_redactionPreview);

    /// <summary>
    /// Gets or sets whether display lists draw Redact annotations as they will look once applied (<see cref="ContentOptions.RedactionPreview"/>);
    /// set by <see cref="RedactionSession.IsPreviewing"/>, which then redraws the annotation tiles. A change stops the paused list builds
    /// and the lists kept for an optional-content state, as an edit does.
    /// </summary>
    internal bool RedactionPreview
    {
        get => _redactionPreview;
        set
        {
            if (_redactionPreview == value)
            {
                return;
            }

            _redactionPreview = value;
            DropSlicedBuilds(-1);
            Interlocked.Increment(ref _edits);
        }
    }

    internal DisplayList CreateDisplayList(PdfPage page, DisplayLayers layers, CancellationToken token) =>
        page.CreateDisplayList(layers, _intent, ListOptions(token));

    /// <summary>
    /// Continues the build of a page's list on the calling thread for about <paramref name="budget"/> (issue #365: the tile scheduler's
    /// cooperative path): the list once it is built, or <see langword="null"/> when the slice ended first. The build is the session's,
    /// shared by every tile of the page, so a tile cancelled between two slices leaves it for the next.
    /// </summary>
    internal DisplayList? ContinueDisplayList(int pageIndex, PdfPage page, DisplayLayers layers, TimeSpan budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        (int, DisplayLayers) key = (pageIndex, layers);
        if (TryGetStateList(key, out DisplayList? kept))
        {
            return kept;
        }

        DisplayListBuild? build;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (!_slicedBuilds.TryGetValue(key, out build))
            {
                build = page.BeginDisplayList(layers, _intent, new ContentOptions().WithCancellation(_closing.Token).WithOptionalContentState(_optionalContentState)
                    .WithRedactionPreview(_redactionPreview));
                if (!build.IsCompleted)
                {
                    while (_slicedBuilds.Count >= MaxSlicedBuilds && _slicedOrder.Count > 0)
                    {
                        // The oldest paused build is dropped (its page has most likely scrolled away).
                        (int, DisplayLayers) oldest = _slicedOrder.Dequeue();
                        if (_slicedBuilds.Remove(oldest, out DisplayListBuild? dropped))
                        {
                            dropped.Dispose();
                        }
                    }

                    _slicedBuilds.Add(key, build);
                    _slicedOrder.Enqueue(key);
                }
            }
        }

        bool done;
        try
        {
            done = build.Continue(budget);
        }
        catch
        {
            ForgetSlicedBuild(key, build);
            throw;
        }

        if (!done)
        {
            return null;
        }

        ForgetSlicedBuild(key, build);
        KeepStateList(key, build.Result, EditCount, _optionalContentState);
        return build.Result;
    }

    /// <summary>
    /// A list built under <see cref="OptionalContentState"/> that the session kept (the document's cache keeps none), or none when the
    /// state is the default, changed or the document was edited since.
    /// </summary>
    private bool TryGetStateList((int, DisplayLayers) key, [NotNullWhen(true)] out DisplayList? list)
    {
        list = null;
        PdfOptionalContentState? state = _optionalContentState;
        if (state is null)
        {
            return false;
        }

        lock (_gate)
        {
            if (_stateLists.TryGetValue(key, out var kept) && ReferenceEquals(kept.State, state) && kept.Edits == EditCount)
            {
                list = kept.List;
                return true;
            }
        }

        return false;
    }

    /// <summary>Keeps a list built under a non-default state, the last few of them, while the state and the document stay as they were.</summary>
    private void KeepStateList((int, DisplayLayers) key, DisplayList list, long edits, PdfOptionalContentState? state)
    {
        if (state is null)
        {
            return;
        }

        lock (_gate)
        {
            if (!ReferenceEquals(state, _optionalContentState) || edits != EditCount)
            {
                return;
            }

            if (!_stateLists.ContainsKey(key))
            {
                while (_stateLists.Count >= MaxStateLists && _stateListOrder.TryDequeue(out (int, DisplayLayers) oldest))
                {
                    _stateLists.Remove(oldest);
                }

                _stateListOrder.Enqueue(key);
            }

            _stateLists[key] = (list, edits, state);
        }
    }

    /// <summary>Drops the paused list builds of a page (all pages when <paramref name="pageIndex"/> is negative): after an edit.</summary>
    internal void DropSlicedBuilds(int pageIndex)
    {
        List<DisplayListBuild>? dropped = null;
        lock (_gate)
        {
            foreach ((int Page, DisplayLayers Layers) key in _slicedBuilds.Keys.ToArray())
            {
                if (pageIndex < 0 || key.Page == pageIndex)
                {
                    _slicedBuilds.Remove(key, out DisplayListBuild? build);
                    (dropped ??= []).Add(build!);
                }
            }
        }

        if (dropped is not null)
        {
            foreach (DisplayListBuild build in dropped)
            {
                build.Dispose();
            }
        }
    }

    private void ForgetSlicedBuild((int, DisplayLayers) key, DisplayListBuild build)
    {
        lock (_gate)
        {
            if (_slicedBuilds.TryGetValue(key, out DisplayListBuild? current) && current == build)
            {
                _slicedBuilds.Remove(key);
            }
        }
    }

    /// <summary>The device transform that draws <paramref name="tile"/>'s region of <paramref name="page"/> at the bitmap's origin.</summary>
    internal static Matrix GetTileTransform(PdfPage page, in Tile tile) =>
        new RenderOptions().WithScale(tile.Scale).WithRotation(tile.Rotation).GetDeviceTransform(page)
            * Matrix.CreateTranslation(-tile.Region.X, -tile.Region.Y);

    /// <summary>Counts pixels a tile render holds outside the session (the scheduler's cooperative renders).</summary>
    internal void AddPixelBytes(long bytes) => Interlocked.Add(ref _pixelBytes, bytes);

    /// <summary>Counts a tile presented (or cancelled) by the scheduler's cooperative path.</summary>
    internal void CountTile(bool presented) => Interlocked.Increment(ref presented ? ref _presented : ref _cancelled);

    private async ValueTask<DisplayList> BuildAsync(int pageIndex, PdfPage page, DisplayLayers layers, CancellationToken token)
    {
        // Requests for the same list while it is being built share one build (the tiles of a page arrive together). The build stops
        // when every requester has stopped waiting, or when the session closes.
        (int, DisplayLayers) key = (pageIndex, layers);
        if (TryGetStateList(key, out DisplayList? kept))
        {
            return kept;
        }

        PendingBuild? build;
        bool start = false;
        lock (_gate)
        {
            if (!_builds.TryGetValue(key, out build))
            {
                build = new PendingBuild(_closing.Token);
                _builds.Add(key, build);
                start = true;
            }

            build.Waiters++;
        }

        try
        {
            if (start)
            {
                _ = RunBuildAsync(key, page, layers, build);
            }

            return await build.Completion.Task.WaitAsync(token).ConfigureAwait(false);
        }
        finally
        {
            bool abandon;
            lock (_gate)
            {
                abandon = --build.Waiters == 0 && !build.Completion.Task.IsCompleted;
                if (abandon && _builds.TryGetValue(key, out PendingBuild? current) && current == build)
                {
                    _builds.Remove(key);
                }
            }

            if (abandon)
            {
                try
                {
                    await build.Cancellation.CancelAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    // The build finished meanwhile.
                }
            }
        }
    }

    private async Task RunBuildAsync((int, DisplayLayers) key, PdfPage page, DisplayLayers layers, PendingBuild build)
    {
        try
        {
            long edits = EditCount;
            PdfOptionalContentState? state = _optionalContentState;
            DisplayList list = await BuildCoreAsync(page, layers, state, build.Cancellation.Token).ConfigureAwait(false);
            KeepStateList(key, list, edits, state);
            build.Completion.TrySetResult(list);
        }
        catch (OperationCanceledException exception)
        {
            build.Completion.TrySetCanceled(exception.CancellationToken);
        }
#pragma warning disable CA1031 // every failure reaches the requesters through the shared task
        catch (Exception exception)
#pragma warning restore CA1031
        {
            build.Completion.TrySetException(exception);
        }
        finally
        {
            lock (_gate)
            {
                if (_builds.TryGetValue(key, out PendingBuild? current) && current == build)
                {
                    _builds.Remove(key);
                }
            }

            build.Dispose();
        }
    }

    private async ValueTask<DisplayList> BuildCoreAsync(PdfPage page, DisplayLayers layers, PdfOptionalContentState? state, CancellationToken token)
    {
        ContentOptions options = ListOptions(state, token);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (_cooperative)
                {
                    // Issue #365: in slices of the slice budget, with a yield before the build and between its slices.
                    await _yield(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    using DisplayListBuild build = page.BeginDisplayList(layers, _intent, options);
                    while (!build.Continue(_sliceBudget == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan : _sliceBudget))
                    {
                        await _yield(token).ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                    }

                    return build.Result;
                }

                // A read: an edit stops the build and it starts again after the edit.
                return await BuildOnWorkerAsync(page, layers, state, token).ConfigureAwait(false);
            }
            catch (PdfRangeNotLoadedException) when (_remote && attempt == 0)
            {
                // A resource outside the page's prefetched closure (a shared object the hints did not list): fetch the page's whole
                // closure without blocking, then build again.
                await PrefetchClosureAsync(page, token).ConfigureAwait(false);
            }
        }
    }

    internal CancellationTokenSource Enter(CancellationToken cancellationToken)
    {
        EnterPending();
        return CancellationTokenSource.CreateLinkedTokenSource(_closing.Token, cancellationToken);
    }

    internal void Exit(CancellationTokenSource operation)
    {
        operation.Dispose();
        ExitPending();
    }

    /// <summary>Counts a step that reads the document as pending, so closing waits for it to return before releasing the document.</summary>
    private void EnterPending()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _pending++;
        }
    }

    private void ExitPending()
    {
        bool release;
        lock (_gate)
        {
            _pending--;
            release = _cancelIssued && _pending == 0;
        }

        if (release)
        {
            Release();
        }
    }

    internal ITileBackend RentBackend()
    {
        lock (_gate)
        {
            if (_idleBackends.TryPop(out ITileBackend? idle))
            {
                return idle;
            }
        }

#pragma warning disable CA2000 // The session owns the backend: it is returned to the pool and disposed when the session closes.
        ITileBackend created = _backendFactory?.Invoke() ?? new SoftwareTileBackend(_scaledImageDecode, _imageSamplesPerPixel);
#pragma warning restore CA2000
        Interlocked.Increment(ref _liveBackends);
        return created;
    }

    internal void ReturnBackend(ITileBackend backend)
    {
        lock (_gate)
        {
            if (!_closed)
            {
                _idleBackends.Push(backend);
                return;
            }
        }

        DisposeBackend(backend);
    }

    private void DisposeBackend(ITileBackend backend)
    {
        backend.Dispose();
        Interlocked.Decrement(ref _liveBackends);
    }

    private async Task CloseAsync()
    {
        bool release;
        lock (_gate)
        {
            if (_closed)
            {
                release = false;
            }
            else
            {
                _closed = true;
                release = true;
            }
        }

        if (!release)
        {
            await _released.Task.ConfigureAwait(false);
            return;
        }

        await _closing.CancelAsync().ConfigureAwait(false);
        lock (_gate)
        {
            _cancelIssued = true;
            release = _pending == 0;
        }

        if (release)
        {
            Release();
        }

        await _released.Task.ConfigureAwait(false);
    }

    private void Release()
    {
        // Runs once, after Close has cancelled: by Close when nothing is pending, else by the last pending operation's Exit.
        ITileBackend[] backends;
        lock (_gate)
        {
            if (_releasing)
            {
                return;
            }

            _releasing = true;
            backends = [.. _idleBackends];
            _idleBackends.Clear();
        }

        DropSlicedBuilds(-1);

        foreach (ITileBackend idle in backends)
        {
            DisposeBackend(idle);
        }

        _slots.Dispose();
        _closing.Dispose();
        _reads?.Dispose();
        RemoteRenderer?.Dispose();
        Document.Dispose();
        _released.TrySetResult();
    }

    private sealed class PendingBuild(CancellationToken closing) : IDisposable
    {
        public CancellationTokenSource Cancellation { get; } = CancellationTokenSource.CreateLinkedTokenSource(closing);

        public TaskCompletionSource<DisplayList> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Waiters { get; set; }

        public void Dispose() => Cancellation.Dispose();
    }

    private sealed class EditScope(Action? end) : IDisposable
    {
        public static readonly EditScope None = new(null);

        private Action? _end = end;

        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
