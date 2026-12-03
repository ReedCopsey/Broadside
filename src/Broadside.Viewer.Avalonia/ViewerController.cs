using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Rendering;
using AvaloniaBitmap = Avalonia.Media.Imaging.Bitmap;
using Matrix = Avalonia.Matrix;
using PixelSize = Avalonia.PixelSize;
using RenderOptions = Avalonia.Media.RenderOptions;

namespace Broadside.Viewer.Avalonia;

/// <summary>
/// The Avalonia shell's logic: it maps pointer (mouse, touch, pen), wheel and key events onto the viewer core (<see cref="InputModel"/>,
/// <see cref="TextSelection"/>, <see cref="AnnotationLayer"/>, <see cref="AccessibilityBridge"/>, <see cref="DocumentSearch"/>) and
/// draws the <see cref="TileScheduler"/>'s tiles, the search highlights, the selection and the focus chrome into the control's
/// drawing context.
/// </summary>
/// <remarks>
/// A port of the MAUI and Blazor shells' controllers: the input model owns the gestures (pan, fling, pinch, double-tap, keys), this
/// class only routes pointers to the annotation layer, the text selection or the input model. Coordinates arrive in device-independent
/// units from the control's top-left; the viewport is in device pixels (units times the render scaling). Every member runs on the
/// UI thread; tiles are rendered and copied into bitmaps on workers (background sessions) and only applied here.
/// </remarks>
internal sealed class ViewerController : IDisposable
{
    internal static readonly TimeSpan FrameBudget = TimeSpan.FromMilliseconds(8);
    internal static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan IdleFrame = TimeSpan.FromMilliseconds(4);
    private static readonly TimeSpan RelayoutInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ClickInterval = TimeSpan.FromMilliseconds(350);
    private const double ClickSlop = 6;
    private const double TouchSlop = 10;
    private const double HandleReach = 28;
    private const double HandleRadius = 7;
    private const DisplayLayers OverlayLayers = DisplayLayers.Annotations | DisplayLayers.FormFields;
    private const DisplayLayers AllLayers = DisplayLayers.Content | OverlayLayers;

    // The kinds of compare change drawn, in drawing order: whole pages under the words on them (#680).
    private static readonly CompareChangeKind[] CompareKinds =
    [
        CompareChangeKind.PageInserted, CompareChangeKind.PageDeleted, CompareChangeKind.VisualOnly,
        CompareChangeKind.Replaced, CompareChangeKind.Inserted, CompareChangeKind.Deleted,
    ];

    private ViewerTheme? _theme;
    private ThemeBrushes _brushes = new(ViewerTheme.Light);
    private readonly IViewerHost _host;
    private readonly SynchronizationContext? _ui;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _closing = new();
    private readonly HashSet<int> _requested = [];
    private readonly List<int> _accessiblePages = [];
    private int _wakePosted;
    private FramePart[] _parts = new FramePart[64];
    private VisiblePage[] _visible = new VisiblePage[8];
    private Quad[] _quads = new Quad[64];
    private DocumentComparison? _comparison; // a compare view's highlights over this view's pages (#680)
    private DocumentSide _comparisonSide;
    private double _width;
    private double _height;
    private double _ratio = 1;
    private DocumentSession? _session;
    private bool _ownsSession;
    private int _generation;
    private PageMetrics[] _metrics = [];
    private bool _metricsDirty;
    private long _lastRelayout;
    private PageLayoutOptions? _layoutOptions;
    private TileScheduler? _scheduler;
    private ProgressiveZoom? _zoom;
    private InputModel? _input;
    private TextSelection? _selection;
    private AnnotationLayer? _annotations;
    private AnnotationTools? _tools;
    private MeasureTools? _measure;
    private FormDesigner? _designer;
    private long _designPointer = -1;
    private ContentEditing? _content;
    private readonly LayoutRectangle[] _contentHandles = new LayoutRectangle[ContentEditing.HandleCount];
    private long _toolPointer = -1;
    private SigningFlow? _signing;
    private long? _placementPointer;
    private FormFilling? _filling;
    private AccessibilityBridge? _bridge;
    private DocumentSearch? _search;
    private PageLabelTable? _labels;
    private SearchMatch? _revealed;
    private ColorFilter? _colorFilter;
    private bool _showAnnotations = true;
    private bool _interacted;
    private bool _frameRequested;
    private PointerMode _mode;
    private int _panPointers;
    private long _selectPointer = -1;
    private FieldEditor? _editor;
    private LayoutRectangle _editorBounds;
    private PdfViewState _state;
    private Viewport _reportedViewport;
    private PageLayout? _reportedLayout;
    private double _reportedRatio;
    private bool _pagesHidden;
    private int _pendingLoads;
    private bool _keyboardFocus;
    private bool _mouseHover;
    private bool _disposed;

    // Touch: a press that stays put on text turns into a word selection after LongPress.
    private long _pressId = -1;
    private long _pressTime;
    private double _pressX;
    private double _pressY;
    private bool _pressOnText;

    // Mouse: consecutive clicks (word, line, paragraph granularity).
    private long _lastClick;
    private double _lastClickX;
    private double _lastClickY;
    private int _clicks;

    // Selection handles (touch), in device-independent units; valid after a frame drew them.
    private bool _handlesShown;
    private Point _startHandle;
    private Point _endHandle;

    public ViewerController(IViewerHost host, TimeProvider? time = null)
    {
        _host = host;
        _time = time ?? TimeProvider.System;
        Surface = new BitmapTileSurface(_time);

        // A background session presents on workers: the frame request goes back to the UI thread.
        _ui = SynchronizationContext.Current;
        Surface.Presented += (_, _) => WakeFromAnyThread();
    }

    private enum PointerMode
    {
        None,
        Pan,
        Select,
        Handle,
        Annotation,
        Tool,
        Design,
        Content,
    }

    internal BitmapTileSurface Surface { get; }

    public bool AllowAnnotationEditing { get; set; }

    /// <summary>Receives the tile scheduler's trace (diagnostics and tests); set before opening.</summary>
    public Action<TileSchedulerEvent>? SchedulerObserver { get; set; }

    public DocumentSession? Session => _session;

    public TextSelection? Selection => _selection;

    public AnnotationLayer? Annotations => _annotations;

    /// <summary>The annotation tools of the open document (#637): pointer input goes to them first while one is active.</summary>
    public AnnotationTools? Tools => _tools;

    /// <summary>The form designer of the open document (#678): pointer and key input go to it first while it designs.</summary>
    public FormDesigner? Designer => _designer;

    /// <summary>The measurement tools of the open document (#667): they draw through <see cref="Tools"/>, so pointer input reaches them the same way.</summary>
    public MeasureTools? Measure => _measure;

    /// <summary>What the measurement tools ask for a calibration line's real length (the view's dialog), set on each document's tools.</summary>
    public Func<MeasureCalibrationEventArgs, Task<MeasureScale?>>? CalibrationPrompt { get; set; }

    /// <summary>Gets the measurement reading the last frame drew beside the pointer, or null (tests).</summary>
    internal string? LastReadout { get; private set; }
    /// <summary>Gets the content-editing mode (#679): set <see cref="Viewer.ContentEditing.IsEditing"/> to edit text, images and paths in place.</summary>
    public ContentEditing? ContentEditing => _content;

    /// <summary>Gets the signing flow of the open document (#639), or null.</summary>
    public SigningFlow? Signing => _signing;

    /// <summary>Raised when the user activates an unsigned signature field: the view opens its signature dialog (#639).</summary>
    public event EventHandler<SignaturePlacementEventArgs>? SignatureFieldRequested;

    /// <summary>Raised before the first change to a signed document's content (#807): the view asks the user, or its app does.</summary>
    public event EventHandler<SignedDocumentEditingEventArgs>? SignedDocumentEditing;

    /// <summary>Raised when a placement the signature dialog started ends on a page (#639).</summary>
    public event EventHandler<SignaturePlacementEventArgs>? SignaturePlaced;

    /// <summary>
    /// Raised after a frame that shows the pages somewhere else than the frame before it (#817): the viewport, the page layout or
    /// the open document changed, so <see cref="TryGetPagePoint"/> and <see cref="TryGetPageTransform"/> may answer differently.
    /// </summary>
    public event EventHandler? ViewportChanged;

    /// <summary>The form filling of the open document (#218): Tab order, one commit per edit through the form API.</summary>
    public FormFilling? Forms => _filling;

    public AccessibilityBridge? Bridge => _bridge;

    public DocumentSearch? Search => _search;

    /// <summary>Gets the open document's page labels once they are read (null before), for page names.</summary>
    public PageLabelTable? PageLabels => _labels;

    public InputModel? Input => _input;

    public ProgressiveZoom? Zoom => _zoom;

    public TileScheduler? Scheduler => _scheduler;

    public FieldEditor? Editor => _editor;

    public IReadOnlyList<int> AccessiblePages => _accessiblePages;

    public PdfViewState State => _state;

    /// <summary>Whether visible pages' text, links and accessibility nodes are still loading.</summary>
    internal bool IsLoadingPages => _pendingLoads > 0;

    public double PixelRatio => _ratio;

    /// <summary>Gets whether the open document draws with the dark-mode color filter (dark paper and surroundings).</summary>
    public bool IsDark => _session?.ColorFilter == ColorFilter.DarkMode;

    /// <summary>
    /// Gets or sets the app's theme (<see cref="ViewerOptions.Theme"/>), or <see langword="null"/> for Light, or Dark under smart dark
    /// mode (#665). A change shows on the next paint.
    /// </summary>
    public ViewerTheme? Theme
    {
        get => _theme;
        set
        {
            if (!Equals(_theme, value))
            {
                _theme = value;
                _host.RequestPaint();
            }
        }
    }

    /// <summary>Gets the theme the view draws with now: the app's, or Light or Dark by the color filter.</summary>
    public ViewerTheme EffectiveTheme => ViewerTheme.Resolve(_theme, IsDark);

    // ---- Documents ----

    /// <summary>Opens the session <paramref name="open"/> returns and shows the top of page 1 at fit-width once the view has a size.</summary>
    public async Task OpenAsync(Func<CancellationToken, Task<DocumentSession>> open, bool ownsSession, PageLayoutOptions? layoutOptions)
    {
        ArgumentNullException.ThrowIfNull(open);
        Close();
        int generation = ++_generation;
        _layoutOptions = CopyLayout(layoutOptions);
        SetState(_state with { IsLoading = true, PageCount = 0, PageIndex = 0 });
        DocumentSession session = await open(_closing.Token).ConfigureAwait(true);
        if (generation != _generation || _closing.IsCancellationRequested)
        {
            if (ownsSession)
            {
                await session.DisposeAsync().ConfigureAwait(true);
            }

            return;
        }

        _session = session;
        session.PagesChanged += OnPagesChanged; // a page organizer's edits relayout the view (#654)
        _ownsSession = ownsSession;
        if (_colorFilter is { } filter)
        {
            session.ColorFilter = filter;
        }

        if (session.PageCount == 0)
        {
            SetState(_state with { IsLoading = false });
            return;
        }

        // Page 1's size stands in for every page until its own arrives, so a remote file draws page 1 at once.
        PageMetrics first = await session.GetPageMetricsAsync(0, _closing.Token).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        _metrics = new PageMetrics[session.PageCount];
        for (int i = 0; i < _metrics.Length; i++)
        {
            _metrics[i] = session.TryGetPageMetrics(i, out PageMetrics known) ? known : first with { Index = i };
        }

        PageLayout layout = PageLayout.Create(_metrics, _layoutOptions);

        // Overlay tiles of their own: a form or annotation edit redraws only the transparent overlay tiles it touches, never the page.
        var schedulerOptions = new TileSchedulerOptions().WithSeparateOverlays();
        if (SchedulerObserver is { } observer)
        {
            schedulerOptions.UseObserver(observer);
        }

        _scheduler = new TileScheduler(session, layout, Surface.ForCurrentSession(), schedulerOptions);
        if (!_showAnnotations)
        {
            _scheduler.SetLayers(DisplayLayers.Content);
        }

        _interacted = false;
        _zoom = new ProgressiveZoom(_scheduler, InitialViewport(layout), new ProgressiveZoomOptions().UseTimeProvider(_time));
        _input = new InputModel(_zoom, new InputModelOptions().WithPixelRatio(_ratio).UseTimeProvider(_time));
        _input.Resize(Math.Max(_width, 1), Math.Max(_height, 1));
        _selection = new TextSelection(session);
        _selection.Changed += (_, _) => Wake();
        _annotations = new AnnotationLayer(session, _scheduler);
        _annotations.History = new EditHistory(session); // Ctrl+Z and Ctrl+Y undo and redo the view's edits (#638)
        _signing = new SigningFlow(_annotations); // electronic and digital signatures (#639)
        _signing.FieldRequested += (_, e) => SignatureFieldRequested?.Invoke(this, e);
        _signing.Placed += (_, e) => SignaturePlaced?.Invoke(this, e);
        _annotations.ActionRequested += OnActionRequested;
        _annotations.Changed += OnAnnotationsChanged;
        _tools = new AnnotationTools(_annotations, _selection);
        _tools.PreviewChanged += (_, _) => Wake(); // the preview is an overlay over the frame (ADR 0006)
        _tools.Changed += (_, _) => Wake();
        _tools.EditingChanged += OnToolsEditingChanged; // a free text edit opens the field editor over its box (#752)
        _content = new ContentEditing(_annotations); // the content-editing mode (#679)
        _content.Changed += (_, _) => Wake();
        _content.EditingChanged += OnToolsEditingChanged; // a text block edited in place opens the field editor over it
        _content.SignedDocumentEditing += (_, e) => SignedDocumentEditing?.Invoke(this, e); // the view shows the warning (#807)
        _tools.Redaction.Changed += (_, _) => Wake(); // marks, the preview and an apply redraw the overlay tiles (#653)
        _measure = new MeasureTools(_tools) { CalibrationPrompt = request => CalibrationPrompt?.Invoke(request) ?? Task.FromResult<MeasureScale?>(null) };
        _measure.Changed += (_, _) => Wake(); // the live reading is drawn with the tools' preview (#667)
        _designer = new FormDesigner(_annotations, _tools);
        _designer.Changed += (_, _) => Wake(); // the design chrome is an overlay over the frame (#678)
        _filling = new FormFilling(_annotations);
        _filling.Changed += OnFillingChanged;
        _bridge = new AccessibilityBridge(session, _annotations) { Viewer = _zoom, Observer = OnAccessibilityChange };
        _annotations.Accessibility = _bridge;
        _search = new DocumentSearch(session);
        _search.Changed += (_, _) => WakeFromAnyThread();
        _revealed = null;
        SetState(_state with { IsLoading = false, PageCount = session.PageCount, IsRendering = true });
        _host.AccessibilityChanged(new AccessibilityChange(AccessibilityChangeKind.ChildrenChanged, null));
        _ = SweepMetricsAsync(session, generation);
        _ = LoadPageLabelsAsync(session, generation);
        Wake();
    }

    public void SetShowAnnotations(bool show)
    {
        _showAnnotations = show;
        if (!show)
        {
            Surface.ExpireStale(all: true);
        }

        _scheduler?.SetLayers(show ? AllLayers : DisplayLayers.Content);
        Wake();
    }

    /// <summary>
    /// Sets the color filter of the open document and of those opened later; null keeps each session's own. A change draws every tile
    /// again from the cached display lists (spec #33 viewer capability 9); the tiles on screen stay until their replacements arrive.
    /// </summary>
    public void SetColorFilter(ColorFilter? filter)
    {
        _colorFilter = filter;
        if (filter is { } value && _session is { } session && session.ColorFilter != value)
        {
            session.ColorFilter = value;
            Redraw();
        }
    }

    /// <summary>Invalidates every tile of every page so that all are drawn again.</summary>
    public void Redraw()
    {
        if (_scheduler is null || _session is null)
        {
            return;
        }

        for (int page = 0; page < _session.PageCount; page++)
        {
            _scheduler.Invalidate(page, AllLayers);
        }

        _host.RequestPaint();
        Wake();
    }

    public void SetLayoutOptions(PageLayoutOptions? options)
    {
        if (Same(options, _layoutOptions))
        {
            return;
        }

        _layoutOptions = CopyLayout(options);
        if (_scheduler is null || _zoom is null || _input is null)
        {
            return;
        }

        int page = _input.CurrentPage;
        PageLayout layout = PageLayout.Create(_metrics, _layoutOptions);
        _scheduler.SetLayout(layout);
        Viewport viewport = _zoom.Viewport;
        double zoom = layout.GetZoom(ZoomMode.FitWidth, viewport.Width, viewport.Height, page, _input.ActualSize);
        _zoom.SetViewport(layout.Clamp(layout.ScrollTo(viewport with { Zoom = zoom }, page)));
        Wake();
    }

    // ---- Navigation ----

    /// <summary>
    /// Signs the open document digitally and opens the signed file in its place, at the same page and zoom (#639). A failure (the
    /// signer's, or a refusal) is thrown with the document unchanged; the view reports it through its Error event.
    /// </summary>
    public async Task SignAsync(Broadside.Signatures.IPdfSigner signer, SigningRequest request, ViewerOptions? options, CancellationToken cancellationToken)
    {
        SigningFlow signing = _signing ?? throw new InvalidOperationException("No document is open.");
        (int page, double zoom) = (_state.PageIndex, _state.Zoom);
        byte[] signed;
        using (var output = new System.IO.MemoryStream())
        {
            await signing.SignAsync(output, signer, request, cancellationToken).ConfigureAwait(true);
            signed = output.ToArray();
        }

        await OpenAsync(_ => Task.FromResult(DocumentSession.Open(signed, options ?? new ViewerOptions())), ownsSession: true, _layoutOptions).ConfigureAwait(true);
        GoToPage(page);
        if (zoom > 0 && _state.Zoom > 0 && Math.Abs(zoom - _state.Zoom) > 1e-9)
        {
            ZoomBy(zoom / _state.Zoom);
        }
    }

    /// <summary>The redaction mode of the open document (#653): the tools' Redact tool and the search panel mark through it.</summary>
    public RedactionSession? Redaction => _tools?.Redaction;

    /// <summary>
    /// Applies the redaction marks, writes the redacted file to <paramref name="output"/> (a full save, never an incremental update) and
    /// opens it in place of the document, at the same page and zoom (#653). A failure is thrown with nothing opened.
    /// </summary>
    public async Task<RedactionResult> ApplyRedactionsAsync(System.IO.Stream output, ViewerOptions? options, CancellationToken cancellationToken)
    {
        RedactionSession redaction = Redaction ?? throw new InvalidOperationException("No document is open.");
        (int page, double zoom) = (_state.PageIndex, _state.Zoom);
        byte[] redacted;
        RedactionResult result;
        using (var file = new System.IO.MemoryStream())
        {
            result = await redaction.ApplyAsync(file, cancellationToken).ConfigureAwait(true);
            redacted = file.ToArray();
        }

        await output.WriteAsync(redacted, cancellationToken).ConfigureAwait(true);
        await OpenAsync(_ => Task.FromResult(DocumentSession.Open(redacted, options ?? new ViewerOptions())), ownsSession: true, _layoutOptions).ConfigureAwait(true);
        GoToPage(page);
        if (zoom > 0 && _state.Zoom > 0 && Math.Abs(zoom - _state.Zoom) > 1e-9)
        {
            ZoomBy(zoom / _state.Zoom);
        }

        return result;
    }

    public void GoToPage(int pageIndex)
    {
        _interacted = true;
        _input?.GoToPage(pageIndex);
        Wake();
    }

    public void NextPage()
    {
        _interacted = true;
        _input?.NextPage();
        Wake();
    }

    public void PreviousPage()
    {
        _interacted = true;
        _input?.PreviousPage();
        Wake();
    }

    public void ZoomTo(ZoomMode mode)
    {
        _interacted = true;
        _input?.ZoomTo(mode);
        Wake();
    }

    public void ZoomBy(double factor)
    {
        if (_zoom is not null)
        {
            _interacted = true;
            _zoom.ZoomBy(factor, _width * _ratio / 2, _height * _ratio / 2);
            Wake();
        }
    }

    /// <summary>Scrolls the least distance that shows an area of a page (in default user space) with a margin around it.</summary>
    public void Reveal(int pageIndex, PdfRectangle area)
    {
        if (_zoom is null || _input is null || (uint)pageIndex >= (uint)_metrics.Length)
        {
            return;
        }

        _interacted = true;
        PageLayout layout = _zoom.Layout;
        Viewport viewport = _input.Viewport;
        if (layout.Mode is PageLayoutMode.SinglePage or PageLayoutMode.TwoUp && layout.GetSpread(pageIndex) != layout.GetSpread(_input.CurrentPage))
        {
            viewport = layout.ScrollTo(viewport, pageIndex);
        }

        LayoutRectangle box = layout.PageToViewport(viewport, pageIndex, area);
        double margin = 24 * _ratio;
        double dx = box.X < margin ? box.X - margin : box.X + box.Width > viewport.Width - margin ? box.X + box.Width - viewport.Width + margin : 0;
        double dy = box.Y < margin ? box.Y - margin : box.Y + box.Height > viewport.Height - margin ? box.Y + box.Height - viewport.Height + margin : 0;
        if (box.Y + box.Height < 0 || box.Y > viewport.Height)
        {
            dy = box.Y + (box.Height / 2) - (viewport.Height / 2);
        }

        _zoom.SetViewport(layout.Clamp(viewport with { X = viewport.X + dx, Y = viewport.Y + dy }));
        Wake();
    }

    /// <summary>Shows a resolved destination (an outline entry's target, a named destination): its page, zoom and position.</summary>
    public void GoTo(ViewTarget target)
    {
        if (_zoom is not null && _input is not null)
        {
            _interacted = true;
            _zoom.SetViewport(target.GetViewport(_zoom.Layout, _input.Viewport, _input.ActualSize, _zoom.MinZoom, _zoom.MaxZoom));
            Wake();
        }
    }

    // ---- Search ----

    /// <summary>Searches the document from the current page; the first match found becomes current and is scrolled into view.</summary>
    public void Find(string query, TextSearchOptions? options)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (_search is null || _input is null)
        {
            return;
        }

        _revealed = null;
        _search.Search(query, options, _input.CurrentPage);
        Wake();
    }

    /// <summary>Makes the next (or previous) match current and scrolls it into view.</summary>
    public SearchMatch? FindNext(bool backward)
    {
        SearchMatch? match = backward ? _search?.Previous() : _search?.Next();
        RevealCurrentMatch();
        return match;
    }

    public void ClearSearch()
    {
        _search?.Clear();
        _revealed = null;
        Wake();
    }

    private void RevealCurrentMatch()
    {
        if (_search?.Current is { } current && !ReferenceEquals(current, _revealed))
        {
            _revealed = current;
            Reveal(current.PageIndex, current.Bounds);
        }
    }

    // ---- Input ----

    /// <summary>Sets the view's size in device-independent units and its pixels per unit. The first real size shows the top of page 1.</summary>
    public void Resize(double width, double height, double pixelRatio)
    {
        if (width <= 0 || height <= 0 || pixelRatio <= 0 || (width == _width && height == _height && pixelRatio == _ratio))
        {
            return;
        }

        bool fitWidth = _input is not null && _zoom is not null && IsAtFitWidth();
        _width = width;
        _height = height;
        _ratio = pixelRatio;
        if (_input is null || _zoom is null)
        {
            Wake();
            return;
        }

        _input.PixelRatio = pixelRatio;
        _input.Resize(width, height);
        if (!_interacted)
        {
            _zoom.SetViewport(InitialViewport(_zoom.Layout));
        }
        else if (fitWidth)
        {
            // Keep fit-width across a resize: the old tiles stay on screen, scaled, until sharp ones arrive.
            Viewport viewport = _zoom.Viewport;
            double zoom = _zoom.Layout.GetZoom(ZoomMode.FitWidth, viewport.Width, viewport.Height, _input.CurrentPage, _input.ActualSize);
            _zoom.ZoomTo(zoom, 0, 0);
        }

        Wake();
    }

    /// <summary>Counts consecutive mouse clicks at a point (double: word, triple: line, quadruple: paragraph).</summary>
    public int CountClick(double x, double y)
    {
        long now = _time.GetTimestamp();
        bool again = _clicks > 0 && _time.GetElapsedTime(_lastClick, now) <= ClickInterval
            && Math.Abs(x - _lastClickX) <= ClickSlop && Math.Abs(y - _lastClickY) <= ClickSlop;
        _clicks = again ? _clicks + 1 : 1;
        _lastClick = now;
        _lastClickX = x;
        _lastClickY = y;
        return _clicks;
    }

    public void PointerDown(long pointerId, PointerKind kind, double x, double y, int clicks, InputModifiers modifiers, bool eraser = false)
    {
        // A placement the signature dialog started takes the next press on a page (#639).
        if (_signing is { IsPlacing: true } placing && TryGetPagePoint(x, y, out PagePoint placed) && placing.PlacementPointerDown(placed))
        {
            _placementPointer = pointerId;
            return;
        }

        if (_input is null)
        {
            return;
        }

        _interacted = true;
        _keyboardFocus = false;
        _mouseHover = kind == PointerKind.Mouse;
        if (_mode is PointerMode.Tool or PointerMode.Design)
        {
            // A second finger during a stroke or a design gesture: it is abandoned (#637, #678).
            _tools?.PointerCancel();
            _designer?.PointerCancel();
            _mode = PointerMode.None;
            _toolPointer = -1;
            _designPointer = -1;
            Wake();
            return;
        }

        if (_mode == PointerMode.Pan)
        {
            // A further finger joins the pan: the input model turns two into a pinch.
            _panPointers++;
            _pressId = -1;
            _input.PointerDown(pointerId, kind, x, y);
            Wake();
            return;
        }

        if (_mode != PointerMode.None)
        {
            return;
        }

        if (_designer is { IsDesigning: true } designer && TryGetPagePoint(x, y, out PagePoint designPoint))
        {
            // The form designer takes the press before the annotation layer: fields stop taking input while it designs (#678).
            designer.Zoom = _input.Viewport.Zoom;
            designer.Constrain = (modifiers & InputModifiers.Shift) != 0;
            if (designer.PointerDown(designPoint))
            {
                _designPointer = pointerId;
                _mode = PointerMode.Design;
                Wake();
                return;
            }
        }

        if (_content is { IsEditing: true } content && TryGetPagePoint(x, y, out PagePoint contentPoint))
        {
            // The content-editing mode takes presses on pages before the annotation tools and the text selection (#679); a press on
            // a handle of the selected image or path resizes it, keeping its aspect ratio while Shift is held (#807).
            content.Zoom = _input.Viewport.Zoom;
            content.Constrain = (modifiers & InputModifiers.Shift) != 0;
            content.PointerDown(contentPoint, clicks);
            _toolPointer = pointerId;
            _mode = PointerMode.Content;
            Wake();
            return;
        }

        if (_tools is { } tools && (tools.Active != AnnotationToolKind.None || eraser) && TryGetPagePoint(x, y, out PagePoint toolPoint))
        {
            // The annotation tools take the press before the annotation layer, the text selection and the input model (#637).
            tools.Zoom = _input.Viewport.Zoom;
            tools.Constrain = (modifiers & InputModifiers.Shift) != 0;
            if (tools.PointerDown(toolPoint, kind, eraser: eraser))
            {
                _toolPointer = pointerId;
                _mode = PointerMode.Tool;
                Wake();
                return;
            }
        }

        if (kind != PointerKind.Mouse && _handlesShown && !_selection!.IsEmpty && TryBeginHandleDrag(x, y))
        {
            _selectPointer = pointerId;
            _mode = PointerMode.Handle;
            Wake();
            return;
        }

        if (TryGetPagePoint(x, y, out PagePoint point))
        {
            if (clicks == 2 && AllowAnnotationEditing && _tools is { } editTools && _annotations!.HitTest(point) is { } freeText && editTools.BeginEdit(freeText))
            {
                // A double click on a free text edits its text in place (#752).
                Wake();
                return;
            }

            if (_annotations!.HitTest(point) is { } target
                && (AllowAnnotationEditing || _annotations.GetRole(target) != AnnotationRole.Annotation)
                && _annotations.PointerDown(point))
            {
                _mode = PointerMode.Annotation;
                Wake();
                return;
            }

            if (kind == PointerKind.Mouse && IsOverText(point))
            {
                if ((modifiers & InputModifiers.Shift) != 0 && !_selection!.IsEmpty)
                {
                    _selection.Extend(point);
                }
                else
                {
                    _selection!.Begin(point, clicks switch
                    {
                        2 => SelectionGranularity.Word,
                        3 => SelectionGranularity.Line,
                        >= 4 => SelectionGranularity.Paragraph,
                        _ => SelectionGranularity.Character,
                    });
                }

                _selectPointer = pointerId;
                _mode = PointerMode.Select;
                Wake();
                return;
            }

            _pressOnText = kind != PointerKind.Mouse && IsOverText(point);
        }
        else
        {
            _pressOnText = false;
        }

        if (!_selection!.IsEmpty)
        {
            _selection.Clear();
        }

        if (_annotations!.Focused is not null)
        {
            _annotations.Focus(null);
        }

        _pressId = kind == PointerKind.Mouse ? -1 : pointerId;
        _pressTime = _time.GetTimestamp();
        _pressX = x;
        _pressY = y;
        _mode = PointerMode.Pan;
        _panPointers = 1;
        _input.PointerDown(pointerId, kind, x, y);
        Wake();
    }

    public void PointerMove(long pointerId, double x, double y)
    {
        if (pointerId == _placementPointer)
        {
            return;
        }

        if (_input is null)
        {
            return;
        }

        switch (_mode)
        {
            case PointerMode.Pan:
                if (pointerId == _pressId && Math.Abs(x - _pressX) + Math.Abs(y - _pressY) > TouchSlop)
                {
                    _pressId = -1;
                }

                _input.PointerMove(pointerId, x, y);
                Wake();
                return;
            case PointerMode.Select or PointerMode.Handle when pointerId == _selectPointer:
                if (TryGetPagePoint(x, y, out PagePoint selecting))
                {
                    _selection!.Extend(selecting);
                }

                return;
            case PointerMode.Annotation:
                if (TryGetPagePoint(x, y, out PagePoint dragging))
                {
                    _annotations!.PointerMove(dragging);
                }

                return;
            case PointerMode.Content when pointerId == _toolPointer:
                if (TryGetPagePoint(x, y, out PagePoint contentMove))
                {
                    _content?.PointerMove(contentMove);
                }

                return;
            case PointerMode.Tool:
                ToolMove(pointerId, x, y);
                return;
            case PointerMode.Design when pointerId == _designPointer && _designer?.GesturePage is int designPage:
                _designer.PointerMove(ToolPoint(designPage, x, y));
                return;
            case PointerMode.None when _tools?.GesturePage is not null:
                ToolMove(pointerId, x, y); // a polygon's next edge follows the pointer between taps
                return;
            case PointerMode.None:
                Hover(x, y);
                return;
        }
    }

    public void PointerUp(long pointerId, double x, double y)
    {
        if (pointerId == _placementPointer)
        {
            _placementPointer = null;
            if (TryGetPagePoint(x, y, out PagePoint placedAt))
            {
                _signing?.PlacementPointerUp(placedAt);
            }
            else
            {
                _signing?.CancelPlacement();
            }

            Wake();
            return;
        }

        if (_input is null)
        {
            return;
        }

        switch (_mode)
        {
            case PointerMode.Annotation:
                _mode = PointerMode.None;
                if (TryGetPagePoint(x, y, out PagePoint point))
                {
                    _annotations!.PointerUp(point);
                }
                else
                {
                    _annotations!.PointerCancel();
                }

                break;
            case PointerMode.Content when pointerId == _toolPointer:
                _mode = PointerMode.None;
                _toolPointer = -1;
                if (TryGetPagePoint(x, y, out PagePoint contentUp))
                {
                    _content?.PointerUp(contentUp);
                }
                else
                {
                    _content?.PointerCancel();
                }

                break;
            case PointerMode.Tool when pointerId == _toolPointer:
                _mode = PointerMode.None;
                _toolPointer = -1;
                if (_tools?.GesturePage is int toolPage)
                {
                    _tools.PointerUp(ToolPoint(toolPage, x, y));
                }

                break;
            case PointerMode.Design when pointerId == _designPointer:
                _mode = PointerMode.None;
                _designPointer = -1;
                if (_designer?.GesturePage is int designPage)
                {
                    _designer.PointerUp(ToolPoint(designPage, x, y));
                }

                break;
            case PointerMode.Pan:
                _input.PointerUp(pointerId, x, y);
                if (--_panPointers <= 0)
                {
                    _mode = PointerMode.None;
                }

                if (pointerId == _pressId)
                {
                    _pressId = -1;
                }

                break;
            case PointerMode.Select or PointerMode.Handle when pointerId == _selectPointer:
                // The release point ends the drag too: a last move the platform folded into the release, or one it never
                // delivered (a fast drag), still selects up to where the pointer let go.
                if (TryGetPagePoint(x, y, out PagePoint released))
                {
                    _selection!.Extend(released);
                }

                _mode = PointerMode.None;
                _selectPointer = -1;
                break;
        }

        Wake();
    }

    public void PointerCancel(long pointerId)
    {
        if (pointerId == _placementPointer)
        {
            _placementPointer = null;
            _signing?.CancelPlacement();
            return;
        }

        switch (_mode)
        {
            case PointerMode.Annotation:
                _annotations?.PointerCancel();
                _mode = PointerMode.None;
                break;
            case PointerMode.Content when pointerId == _toolPointer:
                _content?.PointerCancel();
                _mode = PointerMode.None;
                _toolPointer = -1;
                break;
            case PointerMode.Tool when pointerId == _toolPointer:
                _tools?.PointerCancel();
                _mode = PointerMode.None;
                _toolPointer = -1;
                break;
            case PointerMode.Design when pointerId == _designPointer:
                _designer?.PointerCancel();
                _mode = PointerMode.None;
                _designPointer = -1;
                break;
            case PointerMode.Pan:
                _input?.PointerCancel(pointerId);
                _pressId = pointerId == _pressId ? -1 : _pressId;
                if (--_panPointers <= 0)
                {
                    _mode = PointerMode.None;
                }

                break;
            case PointerMode.Select or PointerMode.Handle when pointerId == _selectPointer:
                _mode = PointerMode.None;
                _selectPointer = -1;
                break;
        }

        Wake();
    }

    public void Wheel(double deltaX, double deltaY, WheelDeltaMode mode, InputModifiers modifiers, double x, double y)
    {
        if (_input is null)
        {
            return;
        }

        _interacted = true;
        _input.Wheel(deltaX, deltaY, mode, modifiers, x, y);
        Wake();
    }

    /// <summary>A trackpad pinch step: zooms by <paramref name="factor"/> around a point, as Ctrl+wheel does.</summary>
    public void Magnify(double factor, double x, double y)
    {
        if (factor > 0 && double.IsFinite(factor))
        {
            // InputModel's Ctrl+wheel zoom is exp(-dy * 0.002) for dy in device-independent units.
            Wheel(0, -Math.Log(factor) / 0.002, WheelDeltaMode.Pixel, InputModifiers.Control, x, y);
        }
    }

    /// <summary>A key press, named as DOM <c>KeyboardEvent.key</c> names it ("ArrowDown", "PageUp", " ", "a"); returns whether the viewer used it.</summary>
    public bool KeyDown(string key, InputModifiers modifiers)
    {
        if (key == "Escape" && _signing is { IsPlacing: true } placement)
        {
            placement.CancelPlacement(); // Escape abandons a signature placement (#639)
            return true;
        }

        ArgumentNullException.ThrowIfNull(key);
        if (_input is null)
        {
            return false;
        }

        bool shift = (modifiers & InputModifiers.Shift) != 0;
        bool command = (modifiers & (InputModifiers.Control | InputModifiers.Meta)) != 0;
        if (!command && _designer is { IsDesigning: true } designer && designer.KeyDown(DesignKey(key), modifiers))
        {
            // Arrows nudge the selected widget, Delete removes it, Escape steps back (#678).
            _interacted = true;
            Wake();
            return true;
        }

        bool handled = HandleKey(key, shift, command, modifiers);
        if (handled)
        {
            _interacted = true;
            Wake();
        }

        return handled;
    }

    /// <summary>
    /// The selected text (null when nothing is selected); pages the selection spans load first. A copy the document's closing
    /// overtakes while those pages load (another document opened, the view disposed) has nothing left to copy: it returns null rather
    /// than throwing into the host's click handler.
    /// </summary>
    public async Task<string?> GetSelectedTextAsync()
    {
        if (_selection is not { IsEmpty: false } selection)
        {
            return null;
        }

        try
        {
            return await selection.GetTextAsync(_closing.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when ((exception is OperationCanceledException or ObjectDisposedException)
            && (!ReferenceEquals(selection, _selection) || _closing.IsCancellationRequested))
        {
            // The document closed under the copy and its session stopped the page loads.
            return null;
        }
    }

    // ---- Form fields ----

    // The native editor over the widget is only the input surface: the form filling (#218) holds what is typed, cuts it at MaxLen
    // and to one line, picks options, and writes the field once through the form API when the edit ends (#543), so filling a field
    // here saves the same file as filling it through the API or in any other shell.

    /// <summary>The native editor's text changed (typing, an input method, a paste): the form filling holds it until the edit ends.</summary>
    public bool EditorInput(string text)
    {
        if (_editor is { Kind: FieldEditorKind.ContentText })
        {
            return _content?.SetEditText(text ?? string.Empty) ?? false;
        }

        ArgumentNullException.ThrowIfNull(text);
        if (_editor is { Kind: FieldEditorKind.FreeText })
        {
            return _tools?.SetEditText(text) ?? false;
        }

        return _filling is { } filling && _editor is { } editor && filling.Target == editor.Target && filling.SetText(text);
    }

    /// <summary>
    /// Ends the edit of the editor's field (focus loss, Enter): the form filling writes it once through the form API when it differs
    /// from the field's value, which regenerates the field's appearance and redraws only its overlay tiles.
    /// </summary>
    public bool CommitFieldEdit()
    {
        if (_editor is { Kind: FieldEditorKind.ContentText })
        {
            // The block's text is replaced as one step of the edit history (#679).
            bool replaced = _content?.CommitTextEdit() is { Applied: true };
            Wake();
            return replaced;
        }

        if (_editor is { Kind: FieldEditorKind.FreeText })
        {
            // The free text's text goes to Contents as one step of the edit history (#752).
            bool committed = _tools?.CommitEdit() ?? false;
            Wake();
            return committed;
        }

        bool done = _filling?.Commit() ?? false;
        Wake();
        return done;
    }

    /// <summary>Abandons the editor's edit (Escape): the field keeps its value.</summary>
    public bool CancelFieldEdit()
    {
        if (_editor is { Kind: FieldEditorKind.ContentText })
        {
            bool abandoned = _content?.CancelTextEdit() ?? false;
            Wake();
            return abandoned;
        }

        if (_editor is { Kind: FieldEditorKind.FreeText })
        {
            bool canceled = _tools?.CancelEdit() ?? false;
            Wake();
            return canceled;
        }

        bool done = _filling?.Cancel() ?? false;
        Wake();
        return done;
    }

    /// <summary>Sets the editor's text and ends the edit (the text a native editor holds when it closes).</summary>
    public bool CommitFieldText(string? text)
    {
        if (_editor is { Kind: FieldEditorKind.ContentText })
        {
            _content?.SetEditText(text ?? string.Empty);
            return CommitFieldEdit();
        }

        if (_editor is { Kind: FieldEditorKind.FreeText })
        {
            _tools?.SetEditText(text ?? string.Empty);
            return CommitFieldEdit();
        }

        if (_filling is null || _editor is null || _filling.Target != _editor.Target)
        {
            return false;
        }

        _filling.SetText(text ?? string.Empty);
        return CommitFieldEdit();
    }

    /// <summary>
    /// Sets the options picked in the editor's choice field (all of a multi-select list box's picks, as its native list holds them
    /// after each click), held by the form filling until the edit ends.
    /// </summary>
    public bool EditorSelectedOptions(IEnumerable<int> indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        return _filling is { } filling && _editor is { Kind: FieldEditorKind.Choice } editor && filling.Target == editor.Target
            && filling.SetSelectedOptions(indices);
    }

    /// <summary>Picks option <paramref name="index"/> of the editor's choice field and ends the edit.</summary>
    public bool CommitFieldChoice(int index)
    {
        if (_filling is null || _editor is not { Kind: FieldEditorKind.Choice } editor || _filling.Target != editor.Target)
        {
            return false;
        }

        _filling.SetSelectedOptions([index]);
        return CommitFieldEdit();
    }

    /// <summary>Closes the editor (focus leaves the field).</summary>
    public void EndFieldEdit()
    {
        if (_annotations?.Focused is not null)
        {
            _annotations.Focus(null);
        }

        UpdateEditor();
        Wake();
    }

    // ---- Frames ----

    /// <summary>Runs one frame: input animation, tile work, page loads, then asks the control to render. Returns whether another frame is needed.</summary>
    public bool Frame()
    {
        _frameRequested = false;
        if (_disposed)
        {
            return false;
        }

        if (_input is null || _zoom is null)
        {
            _host.RequestPaint();
            ReportViewport(default, null, _ratio, _pagesHidden);
            return false;
        }

        long start = Stopwatch.GetTimestamp();
        if (_metricsDirty && Stopwatch.GetElapsedTime(_lastRelayout) >= RelayoutInterval)
        {
            Relayout();
        }

        RevealCurrentMatch();
        bool longPress = CheckLongPress();
        bool more = _input.RunFrame(FrameBudget);
        Viewport viewport = _input.Viewport;
        _bridge!.Update();
        bool unloaded = RequestPageLoad(viewport, !more || Stopwatch.GetElapsedTime(start) < IdleFrame);
        Surface.Drain();
        bool stale = Surface.ExpireStale();
        PlaceEditor(viewport);
        _host.RequestPaint();

        // The state and viewport reports run the host's handlers, which may close or replace the document: what the frame still
        // needs from it is read first.
        PageLayout layout = _zoom.Layout;
        double ratio = _ratio;
        bool hidden = _pagesHidden;
        bool again = more || unloaded || stale || longPress || _metricsDirty || _input.IsAnimating;
        SetState(new PdfViewState(_input.CurrentPage, _metrics.Length, viewport.Zoom / _input.ActualSize, false, !_scheduler!.IsIdle));
        ReportViewport(viewport, layout, ratio, hidden);
        return again;
    }

    private void WakeFromAnyThread()
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
        {
            Wake();
        }
        else if (Interlocked.Exchange(ref _wakePosted, 1) == 0)
        {
            _ui.Post(static state => ((ViewerController)state!).WakeFromWorker(), this);
        }
    }

    private void WakeFromWorker()
    {
        Volatile.Write(ref _wakePosted, 0);
        Wake();
    }

    private void Wake()
    {
        if (!_frameRequested && !_disposed)
        {
            _frameRequested = true;
            _host.RequestFrame();
        }
    }

    private bool CheckLongPress()
    {
        if (_pressId < 0 || !_pressOnText || _mode != PointerMode.Pan || _panPointers != 1)
        {
            return false;
        }

        if (_time.GetElapsedTime(_pressTime) < LongPress)
        {
            return true;
        }

        long pointer = _pressId;
        _pressId = -1;
        if (!TryGetPagePoint(_pressX, _pressY, out PagePoint point))
        {
            return false;
        }

        // The press becomes a selection: the input model forgets the pointer (it never panned: it stayed inside the slop).
        _input!.PointerCancel(pointer);
        _panPointers = 0;
        _selection!.Begin(point, SelectionGranularity.Word);
        _selectPointer = pointer;
        _mode = PointerMode.Select;
        return false;
    }

    /// <summary>
    /// The document's pages were moved, rotated, inserted or removed (a page organizer's edit, or its undo or redo; issue #654): the
    /// pages are laid out again with the page in view kept in view wherever it went, and what the view knew per page (links, text,
    /// accessibility nodes, page sizes) is read again. The session's own components and the tile scheduler have reset themselves.
    /// </summary>
    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        if (_session is not { } session || !ReferenceEquals(sender, session) || _scheduler is null || _zoom is null)
        {
            return;
        }

        int generation = ++_generation;
        PageMetrics[] previousMetrics = _metrics;
        var metrics = new PageMetrics[e.PageCount];
        for (int old = 0; old < previousMetrics.Length && old < e.OldToNew.Count; old++)
        {
            if (e.OldToNew[old] is >= 0 and int index && index < metrics.Length)
            {
                metrics[index] = previousMetrics[old] with { Index = index };
            }
        }

        PageMetrics placeholder = previousMetrics.Length > 0 ? previousMetrics[0] : default;
        for (int i = 0; i < metrics.Length; i++)
        {
            metrics[i] = session.TryGetPageMetrics(i, out PageMetrics known) ? known
                : metrics[i].CropBox.Width > 0 ? metrics[i]
                : placeholder with { Index = i };
        }

        _metrics = metrics;
        _metricsDirty = false;
        _requested.Clear();
        _accessiblePages.Clear();
        _revealed = null;
        _labels = null;
        PageLayout previous = _zoom.Layout;
        PageLayout layout = PageLayout.Create(_metrics, _layoutOptions);
        _scheduler.SetLayout(layout);
        _zoom.SetViewport(layout.Anchor(previous, _zoom.Viewport, e.OldToNew));
        SetState(_state with { PageCount = e.PageCount });
        _host.AccessibilityChanged(new AccessibilityChange(AccessibilityChangeKind.ChildrenChanged, null));
        _ = SweepMetricsAsync(session, generation);
        _ = LoadPageLabelsAsync(session, generation);
        Wake();
    }

    private void Relayout()
    {
        _metricsDirty = false;
        _lastRelayout = Stopwatch.GetTimestamp();
        PageLayout previous = _zoom!.Layout;
        PageLayout layout = PageLayout.Create(_metrics, _layoutOptions);
        _scheduler!.SetLayout(layout);
        _zoom.SetViewport(_interacted ? layout.Anchor(previous, _zoom.Viewport) : InitialViewport(layout));
    }

    private async Task SweepMetricsAsync(DocumentSession session, int generation)
    {
        for (int i = 1; i < _metrics.Length; i++)
        {
            PageMetrics metrics;
            try
            {
                metrics = await session.GetPageMetricsAsync(i, _closing.Token).ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
#pragma warning disable CA1031 // a page that cannot be read keeps its placeholder size; its tiles report the failure
            catch (Exception)
#pragma warning restore CA1031
            {
                continue;
            }

            if (generation != _generation)
            {
                return;
            }

            if (metrics != _metrics[i])
            {
                _metrics[i] = metrics;
                _metricsDirty = true;
                Wake();
            }
        }
    }

    private async Task LoadPageLabelsAsync(DocumentSession session, int generation)
    {
        PageLabelTable labels;
        try
        {
            labels = await PageLabelTable.ReadAsync(session, _closing.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            return;
        }
#pragma warning disable CA1031 // pages keep their numbers as names; the host hears why the labels are missing
        catch (Exception exception)
#pragma warning restore CA1031
        {
            if (generation == _generation)
            {
                _host.Error(exception);
            }

            return;
        }

        if (generation == _generation)
        {
            // Pages are named by their labels from now on (§12.4.2): the accessibility tree's pages are announced again.
            _labels = labels;
            _host.AccessibilityChanged(new AccessibilityChange(AccessibilityChangeKind.ChildrenChanged, null));
        }
    }

    private bool RequestPageLoad(in Viewport viewport, bool start)
    {
        PageLayout layout = _zoom!.Layout;
        int count = VisiblePages(layout, viewport);
        foreach (VisiblePage page in _visible.AsSpan(0, count))
        {
            if (_requested.Contains(page.PageIndex))
            {
                continue;
            }

            if (!start)
            {
                return true;
            }

            _requested.Add(page.PageIndex);
            _ = ReadPageAsync(page.PageIndex, _generation);
            start = false;
        }

        return false;
    }

    /// <summary>Loads a page's links, text and accessibility nodes (screen readers ask for pages the viewport does not show).</summary>
    public void RequestAccessibilityPage(int pageIndex)
    {
        if (_bridge is not null && (uint)pageIndex < (uint)_metrics.Length && _requested.Add(pageIndex))
        {
            _ = ReadPageAsync(pageIndex, _generation);
        }
    }

    /// <summary>Scrolls the least distance that shows an accessible node (an assistive technology's "bring into view").</summary>
    public void BringIntoView(AccessibleNode node)
    {
        if (_bridge is not null && _zoom is not null && _bridge.TryGetViewportShowing(node, out Viewport viewport))
        {
            _interacted = true;
            _zoom.SetViewport(viewport);
            Wake();
        }
    }

    private async Task ReadPageAsync(int pageIndex, int generation)
    {
        // The open document's layers, held here: a document opened while this page loads replaces the fields, not these.
        AnnotationLayer annotations = _annotations!;
        TextSelection selection = _selection!;
        AccessibilityBridge bridge = _bridge!;
        _pendingLoads++;
        try
        {
            CancellationToken token = _closing.Token;
            await annotations.ReadPageAsync(pageIndex, token).ConfigureAwait(true);
            if (generation != _generation)
            {
                return;
            }

            Wake();
            await selection.ReadPageAsync(pageIndex, token).ConfigureAwait(true);
            if (generation != _generation)
            {
                return;
            }

            await bridge.ReadPageAsync(pageIndex, token).ConfigureAwait(true);
            if (generation == _generation)
            {
                RefreshAccessiblePages(pageIndex);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
        }
#pragma warning disable CA1031 // the page still draws; the host hears why its text or links are missing
        catch (Exception exception)
#pragma warning restore CA1031
        {
            if (generation == _generation)
            {
                _host.Error(exception);
            }
        }
        finally
        {
            _pendingLoads--;
        }

        Wake();
    }

    private void RefreshAccessiblePages(int loaded)
    {
        _accessiblePages.Clear();
        if (_bridge is not null)
        {
            // The bridge's pages change before this view's metrics do (a page organizer's edit, #654): only pages both know.
            for (int page = 0; page < Math.Min(_metrics.Length, _session?.PageCount ?? 0); page++)
            {
                if (_bridge.IsPageLoaded(page))
                {
                    _accessiblePages.Add(page);
                }
            }

            _host.AccessibilityChanged(new AccessibilityChange(AccessibilityChangeKind.ChildrenChanged, _bridge.GetPage(loaded)));
        }
    }

    private void OnAccessibilityChange(AccessibilityChange change)
    {
        if (change.Kind != AccessibilityChangeKind.BoundsChanged)
        {
            _host.AccessibilityChanged(change);
        }
    }

    private void OnActionRequested(object? sender, ViewerActionEventArgs e)
    {
        // Destinations inside the document are followed; URIs, launches and scripts go to the host and are never performed here.
        if (e.Destination is { } destination && _zoom is not null && _input is not null)
        {
            _zoom.SetViewport(AnnotationLayer.GetDestinationViewport(destination, _zoom.Layout, _input.Viewport));
        }
        else if (e.PageIndex is int page && e.Uri is null)
        {
            _input?.GoToPage(page);
        }

        _host.ActionRequested(e);
        Wake();
    }

    private void OnAnnotationsChanged(object? sender, EventArgs e) => Wake();

    // The form filling follows the layer's focus and raises Changed after it: the editor opens, changes field or closes from its state.
    private void OnFillingChanged(object? sender, EventArgs e)
    {
        UpdateEditor();
        Wake();
    }

    private void OnToolsEditingChanged(object? sender, EventArgs e)
    {
        UpdateEditor();
        Wake();
    }

    private void UpdateEditor()
    {
        // What the form filling edits decides the editor: read-only fields, buttons and signatures take focus but open none.
        FieldEditor? editor = _filling switch
        {
            { Target: { } target, IsReadOnly: false, Kind: FieldEditKind.Text, Field: PdfTextField text } filling => new FieldEditor(
                target, FieldEditorKind.Text, filling.Text, text.IsMultiline, text.IsPassword, filling.MaxLength, [], -1),
            { Target: { } target, IsReadOnly: false, Kind: FieldEditKind.Choice, Field: PdfChoiceField choice } filling => new FieldEditor(
                target,
                FieldEditorKind.Choice,
                filling.Text,
                false,
                false,
                null,
                [.. choice.Options.Select(option => option.DisplayText)],
                filling.SelectedOptions.Count > 0 ? filling.SelectedOptions[0] : -1,
                IsEditable: choice is PdfComboBoxField { IsEditable: true },
                IsMultiSelect: choice is PdfListBoxField { IsMultiSelect: true })
            { SelectedIndices = [.. filling.SelectedOptions] },
            _ => null,
        };

        if (editor is null && _tools?.Editing is { } freeText)
        {
            editor = new FieldEditor(freeText.Target, FieldEditorKind.FreeText, freeText.Text, true, false, null, [], -1) { FreeText = freeText };
        }

        if (editor is null && _content?.Editing is { } block)
        {
            // A text block edited in place (#679): one line over the block, its text replaced when the edit ends.
            editor = new FieldEditor(default, FieldEditorKind.ContentText, _content.EditText, false, false, null, [], -1) { Content = block };
        }

        // The same field keeps its editor (a committed value does not reopen it).
        if (editor?.Target == _editor?.Target && ReferenceEquals(editor?.FreeText, _editor?.FreeText) && ReferenceEquals(editor?.Content, _editor?.Content)
            && (editor is null) == (_editor is null))
        {
            return;
        }

        _editor = editor;
        _editorBounds = default;
        _host.EditorChanged(editor);
    }

    private void PlaceEditor(in Viewport viewport)
    {
        if (_editor is { Kind: FieldEditorKind.ContentText, Content: { } block } && _content is { } content && _zoom is not null)
        {
            LayoutRectangle area = content.GetScreenRectangle(block, _zoom.Layout, viewport);
            if (area != _editorBounds)
            {
                _editorBounds = area;
                _host.EditorMoved(area.X / _ratio, area.Y / _ratio, area.Width / _ratio, area.Height / _ratio);
            }

            return;
        }

        if (_editor is null || _annotations is null || _annotations.GetCount(_editor.Target.PageIndex) <= _editor.Target.Index)
        {
            return;
        }

        LayoutRectangle box = _annotations.GetScreenRectangle(_editor.Target, _zoom!.Layout, viewport);
        if (box != _editorBounds)
        {
            _editorBounds = box;
            _host.EditorMoved(box.X / _ratio, box.Y / _ratio, box.Width / _ratio, box.Height / _ratio);
        }
    }

    // ---- Drawing ----

    /// <summary>
    /// Draws the current frame: the surroundings, each visible page's paper, the content tiles (farthest scale first, so sharp tiles
    /// end on top), the transparent overlay tiles, search highlights, the selection and the focus chrome. Runs in the control's render
    /// pass; tiles are only drawn here, never rendered.
    /// </summary>
    public void Draw(DrawingContext context, Size size)
    {
        ThemeBrushes brushes = UseTheme();
        context.FillRectangle(brushes.Background, new Rect(size));
        if (_zoom is null || _input is null)
        {
            return;
        }

        PageLayout layout = _zoom.Layout;
        Viewport viewport = _input.Viewport;
        int count = _zoom.GetFrame(_parts);
        if (count > _parts.Length)
        {
            _parts = new FramePart[count * 2];
            count = _zoom.GetFrame(_parts);
        }

        ReadOnlySpan<FramePart> parts = _parts.AsSpan(0, count);

        // Device pixels from here on: tiles are drawn one bitmap pixel per device pixel when sharp, scaled when not.
        using (context.PushTransform(Matrix.CreateScale(1 / _ratio, 1 / _ratio)))
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality, EdgeMode = EdgeMode.Aliased }))
        {
            foreach (FramePart part in parts)
            {
                if (part.Kind == FramePartKind.Paper)
                {
                    Rect r = ToRect(part.Destination);
                    context.FillRectangle(brushes.Shadow, r.Inflate(_ratio));
                    context.FillRectangle(brushes.Paper, r);
                }
                else if ((part.Tile.Layers & DisplayLayers.Content) != 0 && Surface.TryGetImage(part.Tile, out AvaloniaBitmap? image))
                {
                    DrawTile(context, image!, part.Destination);
                }
            }

            if (_showAnnotations && Surface.Stale.Count > 0)
            {
                DrawStaleOverlays(context, parts, viewport, layout.Rotation);
            }

            foreach (FramePart part in parts)
            {
                if (part.Kind != FramePartKind.Paper && (part.Tile.Layers & DisplayLayers.Content) == 0 && Surface.TryGetImage(part.Tile, out AvaloniaBitmap? image))
                {
                    DrawTile(context, image!, part.Destination);
                }
            }

            DrawSearch(context, layout, viewport);
            DrawComparison(context, layout, viewport);
            DrawSelection(context, layout, viewport);
            DrawToolPreview(context, layout, viewport);
            DrawDesignChrome(context, layout, viewport);
            DrawContentSelection(context, layout, viewport);

            // Chrome: a pressed link or field, the mouse's hovered one, and the keyboard focus (never a ring after a tap or click).
            if (_annotations!.Pressed is { } pressed)
            {
                DrawChrome(context, pressed, layout, viewport, 2);
            }
            else if (_mouseHover && _mode == PointerMode.None && _annotations.Hovered is { } hovered
                && (AllowAnnotationEditing || _annotations.GetRole(hovered) != AnnotationRole.Annotation))
            {
                DrawChrome(context, hovered, layout, viewport, 1);
            }

            if (_keyboardFocus && _annotations.Focused is { } focused && _editor is null)
            {
                DrawChrome(context, focused, layout, viewport, 2);
            }
        }
    }

    // The theme's brushes (#665), made again only when the theme in force changes.
    private ThemeBrushes UseTheme()
    {
        ViewerTheme theme = EffectiveTheme;
        if (!ReferenceEquals(theme, _brushes.Theme))
        {
            _brushes = new ThemeBrushes(theme);
        }

        return _brushes;
    }

    private static void DrawTile(DrawingContext context, AvaloniaBitmap image, in LayoutRectangle destination)
    {
        PixelSize size = image.PixelSize;
        context.DrawImage(image, new Rect(0, 0, size.Width, size.Height), ToRect(destination));
    }

    private void DrawStaleOverlays(DrawingContext context, ReadOnlySpan<FramePart> parts, in Viewport viewport, int rotation)
    {
        foreach ((Tile tile, (WriteableBitmap image, long _)) in Surface.Stale)
        {
            if (tile.Scale != viewport.Zoom || tile.Rotation != rotation)
            {
                continue;
            }

            foreach (FramePart part in parts)
            {
                if (part.Kind == FramePartKind.Paper && part.Tile.PageIndex == tile.PageIndex)
                {
                    LayoutRectangle d = part.Destination;
                    DrawTile(context, image, new LayoutRectangle(d.X + tile.Region.X, d.Y + tile.Region.Y, tile.Region.Width, tile.Region.Height));
                    break;
                }
            }
        }
    }

    private void DrawSearch(DrawingContext context, PageLayout layout, in Viewport viewport)
    {
        // Search matches are an overlay over the tiles: highlighting them draws no page again.
        if (_search is null || _search.MatchCount == 0)
        {
            return;
        }

        int visible = VisiblePages(layout, viewport);
        foreach (VisiblePage page in _visible.AsSpan(0, visible))
        {
            int quads = _search.GetQuads(page.PageIndex, _quads);
            if (quads > _quads.Length)
            {
                _quads = new Quad[quads * 2];
                quads = _search.GetQuads(page.PageIndex, _quads);
            }

            for (int i = 0; i < quads; i++)
            {
                FillQuad(context, _brushes.SearchMatch, layout, viewport, page.PageIndex, _quads[i]);
            }
        }

        if (_search.Current is { } current)
        {
            foreach (Quad quad in current.Quads)
            {
                FillQuad(context, _brushes.CurrentMatch, layout, viewport, current.PageIndex, quad);
            }
        }
    }

    /// <summary>Shows a comparison's changes on this view's side over its pages (a compare view's, #680); <see langword="null"/> hides them.</summary>
    internal void SetComparison(DocumentComparison? comparison, DocumentSide side)
    {
        _comparison = comparison;
        _comparisonSide = side;
        WakeFromAnyThread();
    }

    /// <summary>Draws the frame again without rendering tiles: the comparison's highlights changed (any thread).</summary>
    internal void RepaintOverlays() => WakeFromAnyThread();

    private void DrawComparison(DrawingContext context, PageLayout layout, in Viewport viewport)
    {
        // Compare highlights are an overlay over the tiles, drawn like search matches: one color per kind of change (#680).
        if (_comparison is not { } comparison)
        {
            return;
        }

        int visible = VisiblePages(layout, viewport);
        foreach (VisiblePage page in _visible.AsSpan(0, visible))
        {
            foreach (CompareChangeKind kind in CompareKinds)
            {
                int quads = comparison.GetQuads(_comparisonSide, page.PageIndex, kind, _quads);
                if (quads > _quads.Length)
                {
                    _quads = new Quad[quads * 2];
                    quads = comparison.GetQuads(_comparisonSide, page.PageIndex, kind, _quads);
                }

                for (int i = 0; i < quads; i++)
                {
                    FillQuad(context, _brushes.Compare(kind), layout, viewport, page.PageIndex, _quads[i]);
                }
            }
        }
    }

    private void DrawSelection(DrawingContext context, PageLayout layout, in Viewport viewport)
    {
        _handlesShown = false;
        if (_selection is null || _selection.IsEmpty)
        {
            return;
        }

        TextPosition start = _selection.Start;
        TextPosition end = _selection.End;
        bool startShown = false;
        bool endShown = false;
        int visible = VisiblePages(layout, viewport);
        foreach (VisiblePage page in _visible.AsSpan(0, visible))
        {
            int quads = _selection.GetQuads(page.PageIndex, _quads);
            if (quads > _quads.Length)
            {
                _quads = new Quad[quads * 2];
                quads = _selection.GetQuads(page.PageIndex, _quads);
            }

            for (int i = 0; i < quads; i++)
            {
                Quad quad = _quads[i];
                (Point a, Point b, Point c, Point d) = FillQuad(context, _brushes.Selection, layout, viewport, page.PageIndex, quad);
                if (page.PageIndex == start.PageIndex && i == 0)
                {
                    DrawHandle(context, d, a);
                    _startHandle = new Point(a.X / _ratio, a.Y / _ratio);
                    startShown = true;
                }

                if (page.PageIndex == end.PageIndex && i == quads - 1)
                {
                    DrawHandle(context, c, b);
                    _endHandle = new Point(b.X / _ratio, b.Y / _ratio);
                    endShown = true;
                }
            }
        }

        _handlesShown = startShown || endShown;
        if (!startShown)
        {
            _startHandle = new Point(double.NaN, double.NaN);
        }

        if (!endShown)
        {
            _endHandle = new Point(double.NaN, double.NaN);
        }
    }

    private void DrawDesignChrome(DrawingContext context, PageLayout layout, in Viewport viewport)
    {
        // The form designer's outlines, handles and rubber band (#678), in the selection color, over the tiles.
        if (_designer is not { IsDesigning: true } designer)
        {
            return;
        }

        int count = designer.GetChromeQuads(layout, viewport, _quads);
        if (count > _quads.Length)
        {
            _quads = new Quad[count * 2];
            count = designer.GetChromeQuads(layout, viewport, _quads);
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.SetFillRule(global::Avalonia.Media.FillRule.NonZero);
            foreach (Quad quad in _quads.AsSpan(0, count))
            {
                g.BeginFigure(new Point(quad.BottomLeft.X, quad.BottomLeft.Y), isFilled: true);
                g.LineTo(new Point(quad.BottomRight.X, quad.BottomRight.Y));
                g.LineTo(new Point(quad.TopRight.X, quad.TopRight.Y));
                g.LineTo(new Point(quad.TopLeft.X, quad.TopLeft.Y));
                g.EndFigure(isClosed: true);
            }
        }

        context.DrawGeometry(_brushes.Selection, null, geometry);
    }

    private static InputKey DesignKey(string key) => key switch
    {
        "ArrowLeft" => InputKey.ArrowLeft,
        "ArrowRight" => InputKey.ArrowRight,
        "ArrowUp" => InputKey.ArrowUp,
        "ArrowDown" => InputKey.ArrowDown,
        "Delete" => InputKey.Delete,
        "Backspace" => InputKey.Backspace,
        "Escape" => InputKey.Escape,
        _ => InputKey.None,
    };

    private void DrawContentSelection(DrawingContext context, PageLayout layout, in Viewport viewport)
    {
        // The content-editing mode's selected item, moved by a drag in progress (#679): a frame over the tiles, never in them (ADR 0006).
        if (_content is not { IsEditing: true, Selected: { } item, Editing: null } content)
        {
            return;
        }

        LayoutRectangle box = content.GetScreenRectangle(item, layout, viewport);
        context.DrawRectangle(null, new ImmutablePen(_brushes.Frame, 2 * _ratio), ToRect(box).Inflate(_ratio));

        // The resize handles of an image or a path (#807): squares in the frame's color, where a press resizes the item.
        int handles = Math.Min(content.GetHandles(item, layout, viewport, _contentHandles), _contentHandles.Length);
        foreach (LayoutRectangle handle in _contentHandles.AsSpan(0, handles))
        {
            context.DrawRectangle(_brushes.Frame, null, ToRect(handle));
        }
    }

    private void DrawToolPreview(DrawingContext context, PageLayout layout, in Viewport viewport)
    {
        // The stroke or rubber band in progress (#637): one filled quad per segment, over the tiles, never into them (ADR 0006).
        LastReadout = null;
        if (_tools?.Preview is not { } preview)
        {
            return;
        }

        int count = preview.GetStrokeQuads(layout, viewport, _quads);
        if (count > _quads.Length)
        {
            _quads = new Quad[count * 2];
            count = preview.GetStrokeQuads(layout, viewport, _quads);
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.SetFillRule(global::Avalonia.Media.FillRule.NonZero);
            foreach (Quad quad in _quads.AsSpan(0, count))
            {
                g.BeginFigure(new Point(quad.BottomLeft.X, quad.BottomLeft.Y), isFilled: true);
                g.LineTo(new Point(quad.BottomRight.X, quad.BottomRight.Y));
                g.LineTo(new Point(quad.TopRight.X, quad.TopRight.Y));
                g.LineTo(new Point(quad.TopLeft.X, quad.TopLeft.Y));
                g.EndFigure(isClosed: true);
            }
        }

        context.DrawGeometry(new ImmutableSolidColorBrush(Color.FromUInt32(preview.Argb)), null, geometry);

        // A measurement's live reading (#667), in a box beside the pointer, in the theme's chrome colors.
        if (!preview.Label.IsEmpty)
        {
            string text = preview.Label.ToString();
            PathPoint at = preview.GetLabelPoint(layout, viewport);
            var formatted = new FormattedText(
                text, System.Globalization.CultureInfo.CurrentUICulture, global::Avalonia.Media.FlowDirection.LeftToRight, Typeface.Default, 12 * _ratio, _brushes.ChromeText);
            double pad = 4 * _ratio, left = at.X + (12 * _ratio), top = at.Y + (12 * _ratio);
            context.DrawRectangle(
                _brushes.Chrome, new ImmutablePen(_brushes.ChromeText, _ratio), new Rect(left, top, formatted.Width + (2 * pad), formatted.Height + (2 * pad)), 3 * _ratio, 3 * _ratio);
            context.DrawText(formatted, new Point(left + pad, top + pad));
            LastReadout = text;
        }
    }

    private static (Point A, Point B, Point C, Point D) FillQuad(DrawingContext context, IBrush brush, PageLayout layout, in Viewport viewport, int page, in Quad quad)
    {
        Point a = ToPoint(layout.PageToViewport(viewport, page, quad.BottomLeft.X, quad.BottomLeft.Y));
        Point b = ToPoint(layout.PageToViewport(viewport, page, quad.BottomRight.X, quad.BottomRight.Y));
        Point c = ToPoint(layout.PageToViewport(viewport, page, quad.TopRight.X, quad.TopRight.Y));
        Point d = ToPoint(layout.PageToViewport(viewport, page, quad.TopLeft.X, quad.TopLeft.Y));
        var geometry = new StreamGeometry();
        using (StreamGeometryContext g = geometry.Open())
        {
            g.BeginFigure(a, isFilled: true);
            g.LineTo(b);
            g.LineTo(c);
            g.LineTo(d);
            g.EndFigure(isClosed: true);
        }

        context.DrawGeometry(brush, null, geometry);
        return (a, b, c, d);
    }

    private void DrawHandle(DrawingContext context, Point top, Point bottom)
    {
        // A stem along the selection's edge with a knob below it (touch only: a mouse drags the text itself).
        double radius = HandleRadius * _ratio;
        context.DrawLine(new ImmutablePen(_brushes.Accent, 2 * _ratio), top, bottom);
        context.DrawEllipse(_brushes.Accent, null, new Point(bottom.X, bottom.Y + radius), radius, radius);
    }

    private void DrawChrome(DrawingContext context, AnnotationTarget target, PageLayout layout, in Viewport viewport, double width)
    {
        LayoutRectangle box = _annotations!.GetScreenRectangle(target, layout, viewport);
        context.DrawRectangle(null, new ImmutablePen(_brushes.Frame, width * _ratio), ToRect(box).Inflate(_ratio));
    }

    private bool TryBeginHandleDrag(double x, double y)
    {
        double startDistance = Distance(_startHandle, x, y);
        double endDistance = Distance(_endHandle, x, y);
        if (!(Math.Min(startDistance, endDistance) <= HandleReach))
        {
            return false;
        }

        // Dragging the start handle moves the selection's start: the end becomes the anchor and the finger moves the focus.
        TextPosition start = _selection!.Start;
        TextPosition end = _selection.End;
        if (startDistance < endDistance)
        {
            _selection.Select(end, start);
        }
        else
        {
            _selection.Select(start, end);
        }

        return true;

        static double Distance(Point handle, double x, double y) =>
            double.IsNaN(handle.X) ? double.PositiveInfinity : Math.Sqrt(((handle.X - x) * (handle.X - x)) + ((handle.Y - y) * (handle.Y - y)));
    }

    private int VisiblePages(PageLayout layout, in Viewport viewport)
    {
        int count = layout.GetVisiblePages(viewport, _visible);
        if (count > _visible.Length)
        {
            _visible = new VisiblePage[count * 2];
            count = layout.GetVisiblePages(viewport, _visible);
        }

        return Math.Min(count, _visible.Length);
    }

    private void Hover(double x, double y)
    {
        _mouseHover = true;
        if (_annotations is not null && TryGetPagePoint(x, y, out PagePoint point))
        {
            AnnotationTarget? before = _annotations.Hovered;
            if (_annotations.PointerMove(point) != before)
            {
                Wake();
            }
        }
    }

    /// <summary>What the pointer is over: a link or field (hand), selectable text (I-beam) or nothing.</summary>
    public HoverTarget GetHoverTarget(double x, double y)
    {
        if (_annotations is null || !TryGetPagePoint(x, y, out PagePoint point))
        {
            return HoverTarget.None;
        }

        if (_annotations.HitTest(point) is { } target && (AllowAnnotationEditing || _annotations.GetRole(target) != AnnotationRole.Annotation))
        {
            return HoverTarget.Link;
        }

        return IsOverText(point) ? HoverTarget.Text : HoverTarget.None;
    }

    private static InputKey FieldKey(string key) => key switch
    {
        " " => InputKey.Space,
        "Enter" => InputKey.Enter,
        "ArrowUp" => InputKey.ArrowUp,
        "ArrowDown" => InputKey.ArrowDown,
        "Home" => InputKey.Home,
        "End" => InputKey.End,
        _ => InputKey.None,
    };

    // Ctrl+Z (Cmd+Z) undoes the latest edit, Ctrl+Y and Ctrl+Shift+Z redo (#638); typing not yet committed is abandoned first.

    private bool UndoKey(bool redo)

    {

        if (_annotations?.History is not { } history)

        {

            return false;

        }


        if (!redo && _filling is { IsDirty: true } filling)

        {

            return filling.Cancel();

        }


        return redo ? history.Redo() : history.Undo();

    }


    private bool HandleKey(string key, bool shift, bool command, InputModifiers modifiers)
    {
        switch (key)
        {
            case "Tab":
                // The form filling commits the field's edit and moves on in each page's Tabs order (#218).
                _keyboardFocus = true;
                return _filling!.KeyDown(InputKey.Tab, modifiers);
            case " " or "Enter" or "ArrowUp" or "ArrowDown" or "Home" or "End" when !command && _filling!.Kind is FieldEditKind.Button or FieldEditKind.Choice
                && _filling.KeyDown(FieldKey(key), modifiers):
                return true;
            case "Enter" when _annotations!.Focused is { } focused:
                _annotations.Activate(focused);
                return true;
            case " " when _annotations!.Focused is not null && _annotations.ToggleField():
                return true;
            case "Delete" or "Backspace" when _content is { IsEditing: true, Selected: not null, Editing: null } content:
                return content.DeleteSelected(); // the content-editing mode deletes the selected item (#679)
            case "Escape" when _content is { IsEditing: true, Selected: not null } content:
                content.Select(null);
                return true;
            case "Enter" when _tools is { Active: AnnotationToolKind.Polygon or AnnotationToolKind.PolyLine, GesturePage: not null } tools:
                tools.Finish();
                return true;
            case "Escape" when _tools is { Editing: not null } editing:
                editing.CancelEdit();
                return true;
            case "Escape" when _tools is { GesturePage: not null } tools:
                tools.PointerCancel();
                return true;
            case "Escape":
                _selection!.Clear();
                _annotations!.Focus(null);
                _bridge!.SetFocus(null);
                return true;
            case "z" or "Z" when command:
                return UndoKey(redo: shift);
            case "y" or "Y" when command:
                return UndoKey(redo: true);
            case "a" or "A" when command:
                _selection!.SelectAll();
                return true;
            case "c" or "C" when command:
                if (_selection!.IsEmpty)
                {
                    return false;
                }

                _ = CopyAsync();
                return true;
            case "F3":
                return FindNext(shift) is not null;
        }

        if (shift && !command && !_selection!.IsEmpty && key.StartsWith("Arrow", StringComparison.Ordinal))
        {
            return _selection.Move(key switch
            {
                "ArrowLeft" => SelectionMove.CharacterBackward,
                "ArrowRight" => SelectionMove.CharacterForward,
                "ArrowUp" => SelectionMove.LineUp,
                _ => SelectionMove.LineDown,
            });
        }

        // Single letters move the accessible focus by kind, as screen readers' quick navigation does; Shift goes backwards.
        if (!command && (modifiers & InputModifiers.Alt) == 0 && key.Length == 1 && NavigationFor(char.ToLowerInvariant(key[0])) is { } navigation)
        {
            _bridge!.MoveFocus(navigation, shift);
            return true;
        }

        InputKey input = key switch
        {
            "ArrowLeft" => InputKey.ArrowLeft,
            "ArrowRight" => InputKey.ArrowRight,
            "ArrowUp" => InputKey.ArrowUp,
            "ArrowDown" => InputKey.ArrowDown,
            "PageUp" => InputKey.PageUp,
            "PageDown" => InputKey.PageDown,
            " " => InputKey.Space,
            "Home" => InputKey.Home,
            "End" => InputKey.End,
            "+" or "=" => InputKey.Plus,
            "-" => InputKey.Minus,
            "0" => InputKey.Zero,
            _ => InputKey.None,
        };
        return input != InputKey.None && _input!.KeyDown(input, modifiers);
    }

    private async Task CopyAsync()
    {
        try
        {
            string? text = await GetSelectedTextAsync().ConfigureAwait(true);
            if (!string.IsNullOrEmpty(text))
            {
                _host.CopyText(text);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static AccessibleNavigation? NavigationFor(char letter) => letter switch
    {
        'n' => AccessibleNavigation.Element,
        'h' => AccessibleNavigation.Heading,
        'd' => AccessibleNavigation.Landmark,
        't' => AccessibleNavigation.Table,
        'l' => AccessibleNavigation.List,
        'g' => AccessibleNavigation.Figure,
        'k' => AccessibleNavigation.Link,
        'f' => AccessibleNavigation.Control,
        'p' => AccessibleNavigation.Page,
        _ => null,
    };

    // ---- Helpers ----

    /// <summary>Fit-width at the top of page 1 (the content's top edge, padding included).</summary>
    private Viewport InitialViewport(PageLayout layout)
    {
        double width = Math.Max(_width, 1) * _ratio;
        double height = Math.Max(_height, 1) * _ratio;
        double zoom = layout.GetZoom(ZoomMode.FitWidth, width, height, 0, _ratio * 96 / 72);
        return layout.Clamp(new Viewport(0, 0, width, height, zoom));
    }

    private bool IsAtFitWidth()
    {
        Viewport viewport = _zoom!.Viewport;
        double fit = _zoom.Layout.GetZoom(ZoomMode.FitWidth, viewport.Width, viewport.Height, _input!.CurrentPage, _input.ActualSize);
        return Math.Abs(viewport.Zoom - fit) <= fit * 0.01;
    }

    /// <summary>A view point on the page of the tools' gesture, on or off the page (the tools clamp it to the crop box).</summary>
    private PagePoint ToolPoint(int page, double x, double y) =>
        _zoom is not null && _input is not null ? _zoom.Layout.ViewportToPage(_input.Viewport, page, x * _ratio, y * _ratio) : new PagePoint(page, double.NaN, double.NaN);

    private void ToolMove(long pointerId, double x, double y)
    {
        if (_tools?.GesturePage is int page && (pointerId == _toolPointer || _mode == PointerMode.None))
        {
            _tools.PointerMove(ToolPoint(page, x, y));
        }
    }

    public bool TryGetPagePoint(double x, double y, out PagePoint point)
    {
        if (_zoom is null || _input is null)
        {
            point = default;
            return false;
        }

        return _zoom.Layout.TryGetPageAt(_input.Viewport, x * _ratio, y * _ratio, out point);
    }

    /// <summary>
    /// The transform from a page's default user space to device-independent units from the view's top-left (#817): the layout's
    /// transform to device pixels (<see cref="PageLayout.GetPageTransform"/>) over the pixel ratio.
    /// </summary>
    public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
    {
        if (_zoom is null || _input is null || (uint)pageIndex >= (uint)_zoom.Layout.PageCount)
        {
            transform = Broadside.Graphics.Matrix.Identity;
            return false;
        }

        Broadside.Graphics.Matrix pixels = _zoom.Layout.GetPageTransform(_input.Viewport, pageIndex);
        double scale = 1 / _ratio;
        transform = new Broadside.Graphics.Matrix(pixels.A * scale, pixels.B * scale, pixels.C * scale, pixels.D * scale, pixels.E * scale, pixels.F * scale);
        return true;
    }

    /// <summary>
    /// The view shows something else than the pages (its reading mode) or shows them again (#817): the pages have no geometry
    /// while they are hidden, and the next frame reports the change.
    /// </summary>
    public void SetPagesHidden(bool hidden)
    {
        if (hidden != _pagesHidden)
        {
            _pagesHidden = hidden;
            Wake();
        }
    }

    // Tells the view once per frame that the pages show somewhere else: another viewport (scroll, zoom, size), another pixel ratio
    // (the same device pixels are other view coordinates), another layout (page sizes arrived, the layout options or the pages
    // changed) or none (the document closed, or the view hid the pages). The frame was composed from what is passed here: when a
    // handler of the state report has since closed or replaced the document, moved the view, changed the pixel ratio or hidden the
    // pages, what the mapping answers is no longer what the frame shows, and the report waits for the frame that shows it.
    private void ReportViewport(in Viewport viewport, PageLayout? layout, double pixelRatio, bool hidden)
    {
        if (!ReferenceEquals(layout, _zoom?.Layout) || (_input is { } input && input.Viewport != viewport) || pixelRatio != _ratio || hidden != _pagesHidden)
        {
            return;
        }

        bool shown = layout is not null && !hidden;
        Viewport reported = shown ? viewport : default;
        layout = shown ? layout : null;
        double ratio = shown ? pixelRatio : 0;
        if (ReferenceEquals(layout, _reportedLayout) && reported == _reportedViewport && ratio == _reportedRatio)
        {
            return;
        }

        _reportedViewport = reported;
        _reportedLayout = layout;
        _reportedRatio = ratio;
        ViewportChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A node's bounds in device-independent units from the view's top-left.</summary>
    public bool TryGetNodeBounds(AccessibleNode node, out LayoutRectangle bounds)
    {
        if (_bridge is not null && _bridge.TryGetBounds(node, out LayoutRectangle pixels))
        {
            bounds = new LayoutRectangle(pixels.X / _ratio, pixels.Y / _ratio, pixels.Width / _ratio, pixels.Height / _ratio);
            return true;
        }

        bounds = default;
        return false;
    }

    private bool IsOverText(in PagePoint point) =>
        _selection!.TryGetPage(point.PageIndex, out SelectableText? text) && text.GetGlyphAt(new PathPoint(point.X, point.Y)) >= 0;

    private static Rect ToRect(in LayoutRectangle r) => new(r.X, r.Y, Math.Max(r.Width, 0), Math.Max(r.Height, 0));

    private static Point ToPoint(PathPoint p) => new(p.X, p.Y);

    private static PageLayoutOptions? CopyLayout(PageLayoutOptions? options) =>
        options is null ? null : new PageLayoutOptions().WithMode(options.Mode).WithCover(options.ShowCover).WithGap(options.Gap).WithPadding(options.Padding).WithRotation(options.Rotation);

    private static bool Same(PageLayoutOptions? a, PageLayoutOptions? b)
    {
        a ??= new PageLayoutOptions();
        b ??= new PageLayoutOptions();
        return a.Mode == b.Mode && a.ShowCover == b.ShowCover && a.Gap == b.Gap && a.Padding == b.Padding && a.Rotation == b.Rotation;
    }

    private void SetState(PdfViewState state)
    {
        if (state != _state)
        {
            _state = state;
            _host.StateChanged(state);
        }
    }

    // ---- Lifetime ----

    /// <summary>Closes the open document (the view shows nothing).</summary>
    public void CloseDocument() => Close();

    private void Close()
    {
        _generation++;
        _scheduler?.Dispose();
        _scheduler = null;
        _zoom = null;
        _input = null;
        _selection = null;
        if (_annotations is not null)
        {
            _annotations.ActionRequested -= OnActionRequested;
            _annotations.Changed -= OnAnnotationsChanged;
        }

        _filling?.Changed -= OnFillingChanged;
        _filling = null;
        _tools?.PointerCancel();
        _tools = null;
        _measure = null;
        _designer?.PointerCancel();
        _designer = null;
        _content?.PointerCancel();
        _content = null;
        _annotations = null;
        _signing = null;
        _placementPointer = null;
        _bridge = null;
        _search?.Dispose();
        _labels = null;
        _search = null;
        _revealed = null;
        Surface.Clear();
        _requested.Clear();
        _accessiblePages.Clear();
        _metrics = [];
        _metricsDirty = false;
        _mode = PointerMode.None;
        _pressId = -1;
        _handlesShown = false;
        if (_editor is not null)
        {
            _editor = null;
            _host.EditorChanged(null);
        }

        if (_session is not null && _ownsSession)
        {
            _session.Dispose();
        }

        _session?.PagesChanged -= OnPagesChanged;
        _session = null;
        _host.AccessibilityChanged(new AccessibilityChange(AccessibilityChangeKind.ChildrenChanged, null));
        Wake();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _closing.Cancel();
        Close();
        _disposed = true;
        _closing.Dispose();
    }

    /// <summary>A theme's colors as the brushes the frame is drawn with.</summary>
    private sealed class ThemeBrushes(ViewerTheme theme)
    {
        public ViewerTheme Theme { get; } = theme;

        public IBrush Background { get; } = Brush(theme.Background);

        public IBrush Paper { get; } = Brush(theme.Paper);

        public IBrush Shadow { get; } = Brush(theme.Shadow);

        public IBrush Selection { get; } = Brush(theme.Selection);

        public IBrush SearchMatch { get; } = Brush(theme.SearchMatch);

        public IBrush CurrentMatch { get; } = Brush(theme.CurrentMatch);

        public ImmutableSolidColorBrush Accent { get; } = Brush(theme.Accent);

        public IBrush Chrome { get; } = Brush(theme.Chrome);

        public ImmutableSolidColorBrush ChromeText { get; } = Brush(theme.ChromeText);

        public IBrush CompareInserted { get; } = Brush(theme.CompareInserted);

        public IBrush CompareDeleted { get; } = Brush(theme.CompareDeleted);

        public IBrush CompareReplaced { get; } = Brush(theme.CompareReplaced);

        public IBrush CompareVisual { get; } = Brush(theme.CompareVisual);

        public IBrush Compare(CompareChangeKind kind) => kind switch
        {
            CompareChangeKind.Inserted or CompareChangeKind.PageInserted => CompareInserted,
            CompareChangeKind.Deleted or CompareChangeKind.PageDeleted => CompareDeleted,
            CompareChangeKind.Replaced => CompareReplaced,
            _ => CompareVisual,
        };

        // A selected or focused annotation's frame: the accent, a little translucent.
        public ImmutableSolidColorBrush Frame { get; } = Brush(ViewerTheme.WithAlpha(theme.Accent, 0xC0));

        public static ImmutableSolidColorBrush Brush(uint argb) => new(Color.FromUInt32(argb));
    }
}

/// <summary>What the pointer hovers over, for the cursor.</summary>
internal enum HoverTarget
{
    None,
    Text,
    Link,
}
