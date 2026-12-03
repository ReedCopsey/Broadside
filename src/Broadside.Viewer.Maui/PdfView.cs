using System.Diagnostics;
using Broadside.Rendering;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <summary>
/// A .NET MAUI control that shows a PDF document on the shared viewer core, drawn with SkiaSharp: tiles render through
/// <see cref="SkiaTileBackend"/> off the UI thread and are composed on the GPU (Metal on iOS and Mac Catalyst, OpenGL ES on Android
/// through <see cref="SKGLView"/>, Direct3D on Windows) unless <see cref="UseHardwareAcceleration"/> is off (a CPU raster canvas).
/// </summary>
/// <remarks>
/// <para>
/// Touch, mouse, pen and wheel input go through one <see cref="InputModel"/>, so pan, fling, pinch and double-tap behave the same on
/// every platform. Mouse drags over text select it (double click: word, triple: line); on touch a long press selects a word and
/// handles extend it. Links and form fields go through the <see cref="AnnotationLayer"/>: links inside the document navigate, every
/// other action (URIs, launches, scripts) is raised as <see cref="ActionRequested"/> and never performed. A tapped text or choice field
/// opens a native editor over the widget; an edit redraws only the overlay tiles it touches. With <see cref="MauiAppBuilderExtensions.UseBroadsideViewer"/>
/// the view also takes keyboard input on desktops and hardware keyboards (arrows, Page Up/Down, Home/End, +/-, Tab between fields,
/// Ctrl/Cmd+A and +C).
/// </para>
/// <para>ISO 32000-2 §12.3.2 (destinations), §12.5.6.5 (link annotations), §12.7 (interactive forms), §14.8 and §14.11.2.</para>
/// </remarks>
public sealed partial class PdfView : ContentView, IViewerHost, IDocumentViewer, IDisposable
{
    /// <summary>The <see cref="Source"/> property: a file path or an http(s) address of the document to show.</summary>
    public static readonly BindableProperty SourceProperty =
        BindableProperty.Create(nameof(Source), typeof(string), typeof(PdfView), null, propertyChanged: (b, _, _) => ((PdfView)b).Reopen());

    /// <summary>The <see cref="Session"/> property: a document session the host opened and owns.</summary>
    public static readonly BindableProperty SessionProperty =
        BindableProperty.Create(nameof(Session), typeof(DocumentSession), typeof(PdfView), null, propertyChanged: (b, _, _) => ((PdfView)b).Reopen());

    /// <summary>The <see cref="LayoutOptions"/> property.</summary>
    public static readonly BindableProperty LayoutOptionsProperty =
        BindableProperty.Create(nameof(LayoutOptions), typeof(PageLayoutOptions), typeof(PdfView), null, propertyChanged: (b, _, n) => ((PdfView)b).OnLayoutOptionsChanged((PageLayoutOptions?)n));

    /// <summary>The <see cref="ShowAnnotations"/> property.</summary>
    public static readonly BindableProperty ShowAnnotationsProperty =
        BindableProperty.Create(nameof(ShowAnnotations), typeof(bool), typeof(PdfView), true, propertyChanged: (b, _, n) => ((PdfView)b)._controller.SetShowAnnotations((bool)n));

    /// <summary>The <see cref="AllowAnnotationEditing"/> property.</summary>
    public static readonly BindableProperty AllowAnnotationEditingProperty =
        BindableProperty.Create(nameof(AllowAnnotationEditing), typeof(bool), typeof(PdfView), false, propertyChanged: (b, _, n) => ((PdfView)b)._controller.AllowAnnotationEditing = (bool)n);

    /// <summary>The <see cref="UseHardwareAcceleration"/> property.</summary>
    public static readonly BindableProperty UseHardwareAccelerationProperty =
        BindableProperty.Create(nameof(UseHardwareAcceleration), typeof(bool), typeof(PdfView), true, propertyChanged: (b, _, _) => ((PdfView)b).ReplaceCanvas());

    /// <summary>The <see cref="ColorFilter"/> property.</summary>
    public static readonly BindableProperty ColorFilterProperty =
        BindableProperty.Create(nameof(ColorFilter), typeof(ColorFilter?), typeof(PdfView), null, propertyChanged: (b, _, n) => ((PdfView)b).ApplyColorFilter((ColorFilter?)n));

    private static readonly Lazy<HttpClient> SharedHttp = new(() => new HttpClient());
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan SemanticInterval = TimeSpan.FromMilliseconds(250);

    private readonly ViewerController _controller;
    private readonly Grid _root = new();
    private readonly SemanticLayer _semantics = new();
    private readonly AbsoluteLayout _editorLayer = new() { InputTransparent = true, CascadeInputTransparent = false };
    private View _canvas;
    private View? _editorView;
    private FreeTextEdit? _editorFreeText;
    private ContentItem? _editorContent;
    private IDispatcherTimer? _timer;
    private bool _framePending;
    private long _lastSemantics;
    private bool _semanticsDirty;
    private TaskCompletionSource<byte[]>? _capture;
    private int _openGeneration;
    private bool _disposed;
    private ViewerOptions? _options;
    private EventHandler? _viewChanged;

    /// <summary>Creates an empty view; set <see cref="Source"/> or <see cref="Session"/> to show a document.</summary>
    public PdfView()
    {
        _controller = new ViewerController(this);
        _controller.CalibrationPrompt = AskForCalibrationAsync;
        _controller.ViewportChanged += (_, _) => ViewportChanged?.Invoke(this, EventArgs.Empty);
        InitializeSigning();
        InitializeContentEditing();
        PasswordPrompt = new SheetPrompt(this);
        _canvas = CreateCanvas();
        _root.Add(_canvas);
        _root.Add(_semantics);
        _root.Add(_editorLayer);
        Content = _root;
        _controller.AppTheme = () => Options?.Theme;
        DocumentChanged += (_, _) => ApplyTheme();
        DocumentChanged += (_, _) => OnReflowDocumentChanged(); // issue #693
        ApplyTheme();
    }

    /// <summary>Raised when the page, page count, zoom or loading state changes.</summary>
    public event EventHandler<PdfViewStateChangedEventArgs>? StateChanged;

    /// <summary>
    /// Raised for every action a link, widget or annotation asks for. Destinations inside the document have already been followed when
    /// this is raised; URIs, launches, named actions and scripts are never performed by the view.
    /// </summary>
    public event EventHandler<ViewerActionEventArgs>? ActionRequested;

    /// <summary>
    /// Raised on the UI thread when another document is shown or the view closes it (<see cref="CurrentSession"/>, <see cref="Search"/>,
    /// <see cref="Selection"/> and <see cref="Annotations"/> are new): panels that follow the view reload on it.
    /// </summary>
    public event EventHandler? DocumentChanged;

    /// <summary>Raised when opening the document, loading a page's text or links, or drawing fails.</summary>
    public event EventHandler<PdfViewErrorEventArgs>? Error;

    /// <summary>Gets or sets the document to show: a file path, or an http(s) address read through range requests.</summary>
    public string? Source
    {
        get => (string?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>Gets or sets a document session the host opened (and disposes); it takes precedence over <see cref="Source"/>.</summary>
    /// <remarks>Open it with <c>ViewerOptions.UseBackend(() =&gt; new SkiaTileBackend())</c> to draw with Skia; otherwise its own backend draws.</remarks>
    public DocumentSession? Session
    {
        get => (DocumentSession?)GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    /// <summary>Gets or sets the page layout (continuous by default); changes apply at once, keeping the current page.</summary>
    public PageLayoutOptions? LayoutOptions
    {
        get => (PageLayoutOptions?)GetValue(LayoutOptionsProperty);
        set => SetValue(LayoutOptionsProperty, value);
    }

    /// <summary>Gets or sets whether annotations and form fields are drawn and interactive (default true).</summary>
    public bool ShowAnnotations
    {
        get => (bool)GetValue(ShowAnnotationsProperty);
        set => SetValue(ShowAnnotationsProperty, value);
    }

    /// <summary>Gets or sets whether markup annotations can be selected and dragged (default false; links and fields always work).</summary>
    public bool AllowAnnotationEditing
    {
        get => (bool)GetValue(AllowAnnotationEditingProperty);
        set => SetValue(AllowAnnotationEditingProperty, value);
    }

    /// <summary>Gets or sets whether the view composes on the GPU (<see cref="SKGLView"/>, default) or on the CPU (<see cref="SKCanvasView"/>).</summary>
    public bool UseHardwareAcceleration
    {
        get => (bool)GetValue(UseHardwareAccelerationProperty);
        set => SetValue(UseHardwareAccelerationProperty, value);
    }

    /// <summary>
    /// Gets or sets the color filter the pages are drawn with, such as <see cref="Broadside.Rendering.ColorFilter.DarkMode"/> for smart
    /// dark mode; <see langword="null"/> (the default) keeps the session's own (<see cref="ViewerOptions.ColorFilter"/>).
    /// </summary>
    /// <remarks>
    /// Spec #33 viewer capability 9. Changing it redraws every tile from the cached display lists (none is built again); the old tiles
    /// stay on screen until the new ones arrive, and the surroundings and the paper shown before a page's tiles arrive turn dark with it.
    /// See <see cref="DocumentSession.ColorFilter"/>.
    /// </remarks>
    public ColorFilter? ColorFilter
    {
        get => (ColorFilter?)GetValue(ColorFilterProperty);
        set => SetValue(ColorFilterProperty, value);
    }

    /// <summary>Gets or sets the options for documents opened from <see cref="Source"/>; without a backend factory, tiles draw with <see cref="SkiaTileBackend"/>.</summary>
    /// <remarks>
    /// Without an <see cref="ViewerOptions.Engine"/>, the engine built from <see cref="ViewerOptions.DocumentOptions"/> (created when
    /// absent) decodes JPEG images with SkiaSharp's decoder (<c>Broadside.Rendering.Skia.SkiaImageDecoder</c>, bit-identical to the
    /// managed codec); <c>DocumentOptions.WithPlatformImageDecoder("skia", false)</c> turns it off.
    /// </remarks>
    /// <remarks>
    /// Its <see cref="ViewerOptions.Strings"/>, <see cref="ViewerOptions.Culture"/> and <see cref="ViewerOptions.Theme"/> also set the
    /// text and colors of the view and of the toolbar, sidebar and panels bound to it (#665).
    /// </remarks>
    public ViewerOptions? Options
    {
        get => _options;
        set
        {
            _options = value;
            ApplyTheme();
        }
    }

    /// <summary>Gets what the view shows.</summary>
    public PdfViewState State => _controller.State;

    /// <summary>Gets the open document's session (from <see cref="Source"/> or <see cref="Session"/>), or null.</summary>
    public DocumentSession? CurrentSession => _controller.Session;

    /// <summary>Gets the text selection of the open document, or null.</summary>
    public TextSelection? Selection => _controller.Selection;

    /// <summary>
    /// Gets the find-in-document search of the open document, or null: every match of its query is highlighted over the pages (the
    /// current one distinctly) without drawing any page again; scroll a match into view with <see cref="Reveal"/>.
    /// </summary>
    /// <remarks>Spec #33 viewer capability 7. Its <see cref="DocumentSearch.Changed"/> event is raised on the indexing thread.</remarks>
    public DocumentSearch? Search => _controller.Search;

    /// <summary>Gets the annotation and link layer of the open document, or null (form values and annotation edits go through it).</summary>
    public AnnotationLayer? Annotations => _controller.Annotations;

    /// <summary>
    /// Gets the annotation tools of the open document, or null: set <see cref="AnnotationTools.Active"/> to draw ink, shapes and
    /// markups, place notes and stamps, or erase (#637).
    /// </summary>
    public AnnotationTools? Tools => _controller.Tools;

    /// <summary>
    /// Gets the form designer of the open document, or null: set <see cref="Broadside.Viewer.FormDesigner.IsDesigning"/> to place, move,
    /// resize and edit form fields with the pointer and the arrow keys (#678); a <see cref="PdfFormDesignerPane"/> edits the selected field's properties.
    /// </summary>
    public FormDesigner? FormDesigner => _controller.Designer;

    /// <summary>
    /// Gets the measurement tools of the open document, or null: set <see cref="MeasureTools.Active"/> to measure a distance, perimeter
    /// or area at the drawing's scale, or call <see cref="MeasureTools.BeginCalibration"/>; the view asks for the calibration line's real
    /// length with its own prompt unless <see cref="MeasureTools.CalibrationRequested"/> answers (#667).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9.</remarks>
    public MeasureTools? MeasureTools => _controller.Measure;

    /// <summary>
    /// Gets the content-editing mode of the open document, or null: set <see cref="Viewer.ContentEditing.IsEditing"/> to select, move,
    /// resize and delete the page's images, paths and text blocks, and double-click a text block to edit its text in place (#679).
    /// Edits stay within the item's bounds; the page is never reflowed.
    /// </summary>
    public ContentEditing? ContentEditing => _controller.ContentEditing;

    /// <summary>
    /// Gets the form filling of the open document, or null: the field the keyboard edits, Tab order (each page's Tabs entry), and one
    /// commit per edit through the form API (filling through the view saves the same file as filling through the API).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7 (interactive forms), §12.5 Table 166 (Tabs). Spec #33 viewer capability 12.</remarks>
    public FormFilling? Forms => _controller.Forms;

    /// <summary>Gets the accessibility bridge of the open document, or null.</summary>
    public AccessibilityBridge? Accessibility => _controller.Bridge;

    /// <summary>Shows a page (zero-based).</summary>
    /// <param name="pageIndex">The page.</param>
    public void GoToPage(int pageIndex)
    {
        if (!ReflowGoToPage(pageIndex))
        {
            _controller.GoToPage(pageIndex);
        }
    }

    /// <summary>Shows a destination's view, such as an outline entry's <see cref="OutlineEntry.Target"/>: its page, the view it asks for and its zoom.</summary>
    /// <param name="target">The resolved destination.</param>
    /// <remarks>ISO 32000-2 §12.3.2.2 (explicit destinations, Table 149). Spec #33 viewer capability 10.</remarks>
    public void GoTo(ViewTarget target) => _controller.GoTo(target);

    /// <summary>Shows the next page or spread.</summary>
    public void NextPage()
    {
        if (Reflowing)
        {
            ReflowGoToPage(ReflowPage + 1);
            return;
        }

        _controller.NextPage();
    }

    /// <summary>Shows the previous page or spread.</summary>
    public void PreviousPage()
    {
        if (Reflowing)
        {
            ReflowGoToPage(ReflowPage - 1);
            return;
        }

        _controller.PreviousPage();
    }

    /// <summary>Zooms to a fit mode or the actual size, animated.</summary>
    /// <param name="mode">The zoom mode.</param>
    public void ZoomTo(ZoomMode mode)
    {
        if (Reflowing)
        {
            ReflowTextScale = 1; // the reading mode's text is as wide as the view at any size (#693)
            return;
        }

        _controller.ZoomTo(mode);
    }

    /// <summary>Zooms by a factor around the view's centre.</summary>
    /// <param name="factor">The factor (above 1 zooms in).</param>
    public void ZoomBy(double factor)
    {
        if (Reflowing)
        {
            ReflowTextScale *= factor; // the reading mode zooms its text (#693)
            return;
        }

        _controller.ZoomBy(factor);
    }

    /// <summary>Scrolls the least distance that brings an area of a page into view (a found match, an annotation, a field), or centres it.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The area in the page's default user space.</param>
    public void Reveal(int pageIndex, PdfRectangle area) => _controller.Reveal(pageIndex, area);

    /// <summary>Draws every tile again (the old tiles stay on screen until the new ones arrive), for example after the session's backend changed what it draws with.</summary>
    public void Redraw() => _controller.Redraw();

    /// <summary>Scrolls the view by a distance in device-independent units, as a wheel or trackpad scroll does (no animation).</summary>
    /// <param name="deltaX">The horizontal distance; positive scrolls right.</param>
    /// <param name="deltaY">The vertical distance; positive scrolls down.</param>
    public void ScrollBy(double deltaX, double deltaY) => HandleScroll(deltaX, deltaY, InputModifiers.None, Width / 2, Height / 2);

    /// <summary>Copies the selected text to the clipboard.</summary>
    /// <param name="cancellationToken">Stops waiting for the selection's pages to load; nothing is copied then.</param>
    /// <returns>The copied text, or null when nothing is selected or the document closed before the selection's pages loaded.</returns>
    public async Task<string?> CopySelectionAsync(CancellationToken cancellationToken = default)
    {
        string? text = await _controller.GetSelectedTextAsync().WaitAsync(cancellationToken).ConfigureAwait(true);
        if (!string.IsNullOrEmpty(text))
        {
            await Clipboard.Default.SetTextAsync(text).ConfigureAwait(true);
        }

        return text;
    }

    /// <summary>Captures the next frame the canvas draws (read back from the GPU surface when hardware accelerated) as PNG bytes.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The PNG file's bytes, at the canvas's pixel size.</returns>
    public Task<byte[]> CaptureFrameAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource<byte[]> capture = _capture ??= new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => capture.TrySetCanceled(cancellationToken));
        Invalidate();
        return capture.Task;
    }

    // ---- IDocumentViewer (#632): what a PdfToolbar drives ----

    /// <inheritdoc/>
    event EventHandler? IDocumentViewer.ViewChanged
    {
        add => _viewChanged += value;
        remove => _viewChanged -= value;
    }

    /// <inheritdoc/>
    public event EventHandler? ViewportChanged;

    /// <inheritdoc/>
    public bool TryGetPagePoint(double x, double y, out PagePoint point)
    {
        point = default;
        return !Reflowing && Controller.TryGetPagePoint(x, y, out point);
    }

    /// <inheritdoc/>
    public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
    {
        transform = Broadside.Graphics.Matrix.Identity;
        return !Reflowing && Controller.TryGetPageTransform(pageIndex, out transform);
    }

    /// <inheritdoc/>
    DocumentSession? IDocumentViewer.Session => CurrentSession;

    /// <inheritdoc/>
    int IDocumentViewer.PageIndex => Reflowing ? ReflowPage : State.PageIndex;

    /// <inheritdoc/>
    int IDocumentViewer.PageCount => State.PageCount;

    /// <inheritdoc/>
    double IDocumentViewer.Zoom => State.Zoom;

    /// <inheritdoc/>
    PageLabelTable? IDocumentViewer.PageLabels => null;

    /// <inheritdoc/>
    void IDocumentViewer.SetLayout(PageLayoutOptions options) => LayoutOptions = options;

    /// <summary>Closes the document and releases the tiles and GPU images.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _timer?.Stop();
            _controller.Dispose();
        }
    }

    /// <summary>Routes a key press from the platform (DOM key names); returns whether the viewer used it.</summary>
    /// <summary>Runs one frame now (tests without a dispatcher): the work the frame timer's next tick would do. Returns whether another is needed.</summary>
    internal bool RunFrame() => _controller.Frame();

    /// <summary>Gets whether pages are still loading (tests).</summary>
    internal bool IsLoadingPages => _controller.IsLoadingPages;

    internal bool HandleKey(string key, InputModifiers modifiers) => _editorView is null && _controller.KeyDown(key, modifiers);

    /// <summary>Routes a platform scroll (trackpad or wheel) in device-independent units.</summary>
    internal void HandleScroll(double deltaX, double deltaY, InputModifiers modifiers, double x, double y) =>
        _controller.Wheel(deltaX, deltaY, WheelDeltaMode.Pixel, modifiers, x, y);

    /// <summary>Routes a platform magnify gesture step.</summary>
    internal void HandleMagnify(double factor, double x, double y) => _controller.Magnify(factor, x, y);

    /// <inheritdoc/>
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        double density = 1;
        try
        {
            density = DeviceDisplay.Current.MainDisplayInfo.Density;
        }
#pragma warning disable CA1031 // no display information (a unit test host): one pixel per unit until the canvas reports its size
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        _controller.Resize(width, height, density > 0 ? density : 1);
    }

    /// <inheritdoc/>
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        if (Handler is null)
        {
            _timer?.Stop();
            _timer = null;
        }
        else if (_framePending)
        {
            StartTimer();
        }
    }

    // ---- IViewerHost ----

    void IViewerHost.RequestFrame()
    {
        _framePending = true;
        StartTimer();
    }

    void IViewerHost.RequestPaint()
    {
        Invalidate();
        if (_semanticsDirty || Stopwatch.GetElapsedTime(_lastSemantics) >= SemanticInterval)
        {
            _semanticsDirty = false;
            _lastSemantics = Stopwatch.GetTimestamp();
            _semantics.Reposition(_controller);
        }
    }

    void IViewerHost.StateChanged(PdfViewState state)
    {
        StateChanged?.Invoke(this, new PdfViewStateChangedEventArgs(state));
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    void IViewerHost.ActionRequested(ViewerActionEventArgs e) => ActionRequested?.Invoke(this, e);

    void IViewerHost.Error(Exception exception) => Error?.Invoke(this, new PdfViewErrorEventArgs(exception));

    void IViewerHost.EditorChanged(FieldEditor? editor)
    {
        if (_editorView is not null)
        {
            _editorLayer.Children.Remove(_editorView);
            _editorView = null;
        }

        _editorFreeText = editor?.FreeText;
        _editorContent = editor?.Content;
        if (editor is null)
        {
            return;
        }

        View view = editor.Kind == FieldEditorKind.Choice ? CreatePicker(editor) : CreateTextEditor(editor);
        view.IsVisible = false;
        _editorView = view;
        _editorLayer.Children.Add(view);
    }

    void IViewerHost.EditorMoved(double x, double y, double width, double height)
    {
        if (_editorView is not { } view)
        {
            return;
        }

        AbsoluteLayout.SetLayoutBounds((BindableObject)view, new Rect(x, y, Math.Max(width, 44), Math.Max(height, 28)));
        if (_editorFreeText is { } freeText && view is Editor box)
        {
            box.FontSize = Math.Max(1, freeText.FontSize * freeText.GetScale(width, height)); // the page's points at the view's zoom (#752)
        }

        if (_editorContent is { FontSize: > 0 } block && view is Entry contentBox)
        {
            double area = block.Bounds.Width * block.Bounds.Height;
            double scale = area > 0 && width > 0 && height > 0 ? Math.Sqrt(width * height / area) : 1;
            contentBox.FontSize = Math.Max(1, block.FontSize * scale); // the block's points at the view's zoom (#679)
        }

        if (!view.IsVisible)
        {
            view.IsVisible = true;
            view.Focus();
        }
    }

    void IViewerHost.AccessibilityChanged(AccessibilityChange change)
    {
        if (change.Kind == AccessibilityChangeKind.FocusChanged)
        {
            // Focus that only follows scrolling (page changes) does not pull the screen reader away from what it is reading.
            if (!change.FollowsViewer)
            {
                _semantics.Focus(change.Node);
            }
        }
        else
        {
            _semantics.Rebuild(_controller, change.Node);
            _semanticsDirty = true;
        }
    }

    void IViewerHost.CopyText(string text) => _ = Clipboard.Default.SetTextAsync(text);

    private void ApplyColorFilter(ColorFilter? filter)
    {
        _controller.SetColorFilter(filter);
        ApplyTheme();
        Invalidate();
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnLayoutOptionsChanged(PageLayoutOptions? options)
    {
        _controller.SetLayoutOptions(options);
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- Frames and painting ----

    private void StartTimer()
    {
        if (_disposed || Dispatcher is not { } dispatcher)
        {
            return;
        }

        if (_timer is null)
        {
            _timer = dispatcher.CreateTimer();
            _timer.Interval = FrameInterval;
            _timer.IsRepeating = true;
            _timer.Tick += OnTick;
        }

        if (!_timer.IsRunning)
        {
            _timer.Start();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _framePending = false;
        bool more;
        try
        {
            more = _controller.Frame();
        }
#pragma warning disable CA1031 // a failing frame is reported; the next event runs another
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
            more = false;
        }

        if (!more && !_framePending)
        {
            _timer?.Stop();
            _semantics.Reposition(_controller);
        }
    }

    private void Invalidate()
    {
        switch (_canvas)
        {
            case MetalCanvas metal:
                metal.InvalidateSurface();
                break;
            case SKGLView gl:
                gl.InvalidateSurface();
                break;
            case SKCanvasView cpu:
                cpu.InvalidateSurface();
                break;
        }
    }

    private View CreateCanvas()
    {
        if (UseHardwareAcceleration && MetalCanvas.IsSupported)
        {
            // iOS: Metal, as on Mac Catalyst (SKGLView is OpenGL ES there: deprecated, and emulated slowly on the simulator).
            var metal = new MetalCanvas();
            metal.Painted += Paint;
            metal.Touch += OnTouch;
            return metal;
        }

        if (UseHardwareAcceleration)
        {
            var gl = new SKGLView { EnableTouchEvents = true, HasRenderLoop = false };
            gl.PaintSurface += OnPaintGpu;
            gl.Touch += OnTouch;
            return gl;
        }

        var cpu = new SKCanvasView { EnableTouchEvents = true, IgnorePixelScaling = false };
        cpu.PaintSurface += OnPaintCpu;
        cpu.Touch += OnTouch;
        return cpu;
    }

    private void ReplaceCanvas()
    {
        View old = _canvas;
        switch (old)
        {
            case MetalCanvas metal:
                metal.Painted -= Paint;
                metal.Touch -= OnTouch;
                break;
            case SKGLView gl:
                gl.PaintSurface -= OnPaintGpu;
                gl.Touch -= OnTouch;
                break;
            case SKCanvasView cpu:
                cpu.PaintSurface -= OnPaintCpu;
                cpu.Touch -= OnTouch;
                break;
        }

        _canvas = CreateCanvas();
        _root.Remove(old);
        _root.Insert(0, _canvas);
    }

    private void OnTouch(object? sender, SKTouchEventArgs e) => _controller.Touch(e);

    private void OnPaintGpu(object? sender, SKPaintGLSurfaceEventArgs e) => Paint(e.Surface, e.BackendRenderTarget.Width);

    private void OnPaintCpu(object? sender, SKPaintSurfaceEventArgs e) => Paint(e.Surface, e.Info.Width);

    // May run on the GL thread (Android): it only draws the published frame and reads back a capture. Metal (iOS) paints on the UI thread.
    private void Paint(SKSurface surface, int pixelWidth)
    {
        _controller.Presenter.Draw(surface.Canvas);
        surface.Canvas.Flush();
        double width = Width;
        if (width > 0 && pixelWidth > 0 && Math.Abs((pixelWidth / width) - _controller.PixelRatio) > 0.01)
        {
            // The canvas knows its true pixels per unit (Mac Catalyst scales its iPad idiom); correct the controller on the UI thread.
            double ratio = pixelWidth / width;
            Dispatcher?.Dispatch(() => _controller.Resize(Width, Height, ratio));
        }

        if (Interlocked.Exchange(ref _capture, null) is { } capture)
        {
            Capture(surface, capture);
        }
    }

    // Reads the drawn pixels back (from the GPU surface when accelerated) and encodes them as PNG. A surface that cannot be read
    // back (OpenGL ES on the iOS simulator) gets the same frame drawn again into a raster surface.
    private void Capture(SKSurface surface, TaskCompletionSource<byte[]> capture)
    {
        try
        {
            SKRectI bounds = surface.Canvas.DeviceClipBounds;
            var info = new SKImageInfo(bounds.Width, bounds.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var bitmap = new SKBitmap(info);
            if (!surface.ReadPixels(info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
            {
                using var raster = SKSurface.Create(info);
                _controller.Presenter.Draw(raster.Canvas);
                if (!raster.ReadPixels(info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
                {
                    throw new InvalidOperationException("The canvas's pixels could not be read back.");
                }
            }

            using SKData png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            capture.TrySetResult(png.ToArray());
        }
#pragma warning disable CA1031 // the capture's awaiter hears why it failed; the paint goes on
        catch (Exception exception)
#pragma warning restore CA1031
        {
            capture.TrySetException(exception);
        }
    }

    // ---- Documents ----

    private void Reopen() => _opening = ReloadAsync();

    private async Task ReloadAsync()
    {
        int generation = ++_openGeneration;
        DocumentSession? session = Session;
        string? source = Source;
        AnnounceClosing(canCancel: false); // issue #664
        try
        {
            if (session is not null)
            {
                await _controller.OpenAsync(_ => Task.FromResult(session), ownsSession: false, LayoutOptions).ConfigureAwait(true);
            }
            else if (!string.IsNullOrEmpty(source))
            {
                ViewerOptions options = SkiaViewerOptions.For(Options); // a copy: the view's prompt goes on it, not on the app's options
                options.PasswordPrompt ??= PasswordPrompt;
                await _controller.OpenAsync(token => OpenSourceAsync(source, options, token), ownsSession: true, LayoutOptions).ConfigureAwait(true);
            }
            else
            {
                _controller.CloseDocument();
            }

            if (generation == _openGeneration)
            {
                DocumentChanged?.Invoke(this, EventArgs.Empty);
                _viewChanged?.Invoke(this, EventArgs.Empty);
            }
        }
#pragma warning disable CA1031 // the host hears why the document did not open
        catch (Exception exception) when (generation == _openGeneration)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
        }
    }

    private static async Task<DocumentSession> OpenSourceAsync(string source, ViewerOptions options, CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return await DocumentSession.OpenAsync(SharedHttp.Value, uri, options, cancellationToken).ConfigureAwait(true);
        }

        return await DocumentSession.OpenAsync(source, options, cancellationToken).ConfigureAwait(true); // prompts for a password on this thread
    }

    // ---- Form-field editors ----

    private InputView CreateTextEditor(FieldEditor editor)
    {
        InputView input = editor.IsMultiline
            ? new Editor { Text = editor.Text, AutoSize = EditorAutoSizeOption.Disabled }
            : new Entry { Text = editor.Text, IsPassword = editor.IsPassword, ReturnType = ReturnType.Done, ClearButtonVisibility = ClearButtonVisibility.Never };
        input.MaxLength = editor.MaxLength is int max && max > 0 ? max : int.MaxValue;
        input.BackgroundColor = Colors.White;
        input.TextColor = Colors.Black;
        if (editor.FreeText is { } freeText && input is Editor box)
        {
            // A free text's editor (#752) looks like its appearance: a sans-serif face, the DA color and justification.
            box.TextColor = Color.FromUint(freeText.TextColor);
            box.HorizontalTextAlignment = freeText.Justification switch
            {
                Broadside.Annotations.PdfTextJustification.Centered => TextAlignment.Center,
                Broadside.Annotations.PdfTextJustification.Right => TextAlignment.End,
                _ => TextAlignment.Start,
            };
        }

        bool committed = false;

        // The form filling (#218) holds what is typed and writes it once when the edit ends (focus loss, Enter): filling a field here
        // saves the same file as filling it through the API.
        input.TextChanged += (_, e) =>
        {
            if (ReferenceEquals(_editorView, input))
            {
                _controller.EditorInput(e.NewTextValue ?? string.Empty);
            }
        };
        void Commit()
        {
            if (!committed && ReferenceEquals(_editorView, input))
            {
                committed = true;
                _controller.CommitFieldEdit();
                _controller.EndFieldEdit();
            }
        }

        if (input is Entry entry)
        {
            entry.Completed += (_, _) => Commit();
        }

        input.Unfocused += (_, _) => Commit();
        return input;
    }

    private Picker CreatePicker(FieldEditor editor)
    {
        var picker = new Picker { ItemsSource = editor.Options.ToList(), SelectedIndex = editor.SelectedIndex, BackgroundColor = Colors.White, TextColor = Colors.Black };
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0)
            {
                _controller.CommitFieldChoice(picker.SelectedIndex);
            }
        };
        picker.Unfocused += (_, _) =>
        {
            if (ReferenceEquals(_editorView, picker))
            {
                _controller.EndFieldEdit();
            }
        };
        return picker;
    }
}
