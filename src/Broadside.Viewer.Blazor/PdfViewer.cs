using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// A PDF viewer for Blazor WebAssembly: pages are rasterized in tiles by the managed software rasterizer on the browser's thread, in
/// slices that leave every animation frame to the browser, and drawn into a canvas; a remote <see cref="Source"/> is read through
/// HTTP range requests, so page 1 of a linearized file shows before the rest downloads. Pointer, wheel and keyboard input drive the
/// viewer core's <see cref="InputModel"/>; mouse drags over text select it (copy with the browser's copy command); links and form
/// fields work through the <see cref="AnnotationLayer"/>; and each loaded page's logical structure is mirrored into an invisible DOM
/// tree in reading order, so screen readers and the keyboard reach page text.
/// </summary>
/// <remarks>
/// <para>
/// Spec #33 track 6 shell (issue #221), over the viewer core of issues #209 to #220. Accessibility: ISO 32000-2 §14.8 (tagged PDF)
/// and §14.9.3 (alternate descriptions) through <see cref="AccessibilityBridge"/>. Actions: ISO 32000-2 §12.6.4 — destinations inside
/// the document are followed; every action, URIs included, is reported through <see cref="OnAction"/> and never performed.
/// </para>
/// <para>
/// Keys while the viewer has focus: arrows, Page Up/Down, Space, Home/End scroll and turn pages; + and - zoom, 0 fits the width; Tab and
/// Shift+Tab move between links and form fields, Enter activates one, Space toggles a check box or radio button, arrows pick a choice
/// field's option; a text or choice field gets a native input over its widget whose value is written through the form API when the
/// field loses focus (<see cref="FormFilling"/>); Ctrl/Cmd+A selects all text; Shift+arrows extend a selection;
/// N, H, T, L, G, K, F, D and P move the reading focus to the next element, heading, table, list, figure, link, form field, landmark or
/// page (Shift goes back); Escape clears the selection and the reading focus.
/// </para>
/// <para>
/// Size: the host element (<c>.bs-viewer</c>) is as wide as its container and, with nothing else to size it, min(80vh, 600px) tall
/// (an intrinsic height through CSS size containment, in a rule with no specificity). A height, flex or grid sizing, or insets the app
/// sets through <see cref="Class"/> win; as for any flex item, set <c>min-height: 0</c> to let <c>flex: 1</c> shrink it below that.
/// </para>
/// <para>Runs in the browser only (it imports a small JavaScript module from <c>_content/Broadside.Viewer.Blazor</c>).</para>
/// </remarks>
[SupportedOSPlatform("browser")]
public sealed partial class PdfViewer : ComponentBase, IDocumentViewer, IThemedViewer, IAsyncDisposable
{
    private bool _dirty = true;
    private string? _renderedClass;
    private string? _renderedLabel;
    private ViewerOptions? _renderedOptions;
    private ViewerController? _controller;
    private HttpClient? _ownedClient;
    private Uri? _openedSource;
    private DocumentSession? _openedSession;
    private bool _attached;
    private string? _error;
    private bool _wasLoading;
    private EventHandler? _viewChanged;
    private Broadside.Rendering.ColorFilter? _colorFilter;
    private Broadside.Rendering.ColorFilter? _appliedColorFilter;
    private PageLayoutOptions? _layoutOptions;
    private PageLayoutOptions? _appliedLayoutOptions;
    private bool _parametersApplied;

    /// <summary>Gets or sets the address of the document to open; a relative address is resolved against the application's base address.</summary>
    [Parameter]
    public Uri? Source { get; set; }

    /// <summary>Gets or sets a document session the host opened itself (for example from a picked file); it wins over <see cref="Source"/> and is not disposed by the viewer.</summary>
    [Parameter]
    public DocumentSession? Session { get; set; }

    /// <summary>Gets or sets the client that fetches <see cref="Source"/>; the viewer creates one when it is <see langword="null"/>.</summary>
    [Parameter]
    public HttpClient? HttpClient { get; set; }

    /// <summary>
    /// Gets or sets the viewer options a <see cref="Source"/> opens with (engine, fonts, credentials, slice budget). Without an engine
    /// of its own, the browser's image decoder is added to <see cref="ViewerOptions.DocumentOptions"/> (<see cref="BrowserImageDecoder"/>;
    /// <c>WithPlatformImageDecoder(BrowserImageDecoder.DecoderName, false)</c> there turns it off).
    /// </summary>
    [Parameter]
    public ViewerOptions? Options { get; set; }

    /// <summary>Gets or sets the page layout (mode, cover, gaps, rotation); a change applies to the open document at once and keeps the current page in view.</summary>
    [Parameter]
    public PageLayoutOptions? LayoutOptions { get; set; }

    /// <summary>Gets or sets a value indicating whether annotations and form fields are drawn.</summary>
    [Parameter]
    public bool ShowAnnotations { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether presses on markup annotations select and move them (off: they pan or select text).</summary>
    [Parameter]
    public bool AllowAnnotationEditing { get; set; }

    /// <summary>
    /// Gets or sets the color filter the pages are drawn with, such as <see cref="Broadside.Rendering.ColorFilter.DarkMode"/> for smart dark
    /// mode; <see langword="null"/> (the default) keeps the session's own (<see cref="ViewerOptions.ColorFilter"/>).
    /// </summary>
    /// <remarks>
    /// Spec #33 viewer capability 9. Changing it redraws every tile from the cached display lists (none is built again), and the
    /// paper shown before a page's tiles arrive turns black with it. See <see cref="DocumentSession.ColorFilter"/>.
    /// </remarks>
    [Parameter]
    public Broadside.Rendering.ColorFilter? ColorFilter { get; set; }

    /// <summary>
    /// Gets or sets an observer of the tile scheduler's events (tiles started, presented, cancelled, evicted, failed), applied when a
    /// document opens: for instrumentation such as time to the first sharp page (#353's measurements).
    /// </summary>
    [Parameter]
    public Action<TileSchedulerEvent>? TileObserver { get; set; }

    /// <summary>Gets or sets the accessible name of the viewer region.</summary>
    [Parameter]
    public string? Label { get; set; }

    /// <summary>Gets or sets extra CSS classes for the viewer's host element, such as one that sizes it (see the remarks on size).</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets the callback raised when the current page, the page count, the zoom or the loading state changes.</summary>
    [Parameter]
    public EventCallback<PdfViewerState> OnStateChanged { get; set; }

    /// <summary>Gets or sets the callback raised for every action a link or a widget requests; the viewer never opens URIs itself.</summary>
    [Parameter]
    public EventCallback<ViewerActionEventArgs> OnAction { get; set; }

    /// <summary>
    /// Gets or sets the callback raised once per document whose form carries an XFA form, which the viewer neither renders nor runs:
    /// show its <see cref="XfaFormEventArgs.Explanation"/> to the user.
    /// </summary>
    [Parameter]
    public EventCallback<XfaFormEventArgs> OnXfaForm { get; set; }

    /// <summary>Gets or sets the callback raised when the document cannot be opened or a page cannot be loaded.</summary>
    [Parameter]
    public EventCallback<Exception> OnError { get; set; }

    /// <summary>Gets the current state.</summary>
    public PdfViewerState State => _controller?.State ?? default;

    /// <summary>
    /// Gets the text selection of the open document, or null while nothing is open: select a found match with
    /// <see cref="TextSelection.Select"/> (after <see cref="TextSelection.ReadPageAsync"/>) and the viewer draws it.
    /// </summary>
    public TextSelection? Selection => _controller?.Selection;

    /// <summary>
    /// Gets the find-in-document search of the open document, or null while nothing is open: every match of its query is highlighted
    /// over the pages (the current one distinctly) without drawing any page again; scroll a match into view with <see cref="Reveal"/>.
    /// </summary>
    /// <remarks>Spec #33 viewer capability 7.</remarks>
    public DocumentSearch? Search => _controller?.Search;

    /// <summary>
    /// Gets the annotation layer of the open document, or null while nothing is open: annotations added, edited or removed and form
    /// fields filled through it are redrawn at once.
    /// </summary>
    public AnnotationLayer? Annotations => _controller?.Annotations;

    /// <summary>
    /// Gets the annotation tools of the open document, or null: set <see cref="AnnotationTools.Active"/> to draw ink, shapes and
    /// markups, place notes and stamps, or erase; a pen's eraser end or barrel button erases (#637).
    /// </summary>
    public AnnotationTools? Tools => _controller?.Tools;

    /// <summary>
    /// Gets the form designer of the open document, or null: set <see cref="Broadside.Viewer.FormDesigner.IsDesigning"/> to place, move,
    /// resize and edit form fields with the pointer and the arrow keys (#678); a <see cref="PdfFormDesignerPane"/> edits the selected field's properties.
    /// </summary>
    public FormDesigner? FormDesigner => _controller?.Designer;

    /// <summary>
    /// Gets the measurement tools of the open document, or null: set <see cref="MeasureTools.Active"/> to measure a distance, perimeter
    /// or area at the drawing's scale, or call <see cref="MeasureTools.BeginCalibration"/>; the view asks for the calibration line's real
    /// length with its own prompt unless <see cref="MeasureTools.CalibrationRequested"/> answers (#667).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9.</remarks>
    public MeasureTools? MeasureTools => _controller?.Measure;

    /// <summary>
    /// Gets the content-editing mode of the open document, or null: set <see cref="Viewer.ContentEditing.IsEditing"/> to select, move,
    /// resize and delete the page's images, paths and text blocks, and double-click a text block to edit its text in place (#679).
    /// Edits stay within the item's bounds; the page is never reflowed.
    /// </summary>
    public ContentEditing? ContentEditing => _controller?.ContentEditing;

    /// <summary>
    /// Gets the form filling of the open document, or null while nothing is open: the field being edited, its text and picked options
    /// (spec #33 viewer capability 12).
    /// </summary>
    public FormFilling? Forms => _controller?.Forms;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Scrolls to a page.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    public void GoToPage(int pageIndex)
    {
        if (!ReflowGoToPage(pageIndex))
        {
            _controller?.GoToPage(pageIndex);
        }
    }

    /// <summary>
    /// Shows a resolved destination (an outline entry's <see cref="OutlineEntry.Target"/>, a named destination): its page, the zoom and
    /// the position its view asks for, at once. The page is reported through <see cref="OnStateChanged"/> as usual.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <remarks>ISO 32000-2 §12.3.2.2, Table 149. Spec #33 viewer capability 10.</remarks>
    public void GoTo(ViewTarget target) => _controller?.GoTo(target);

    /// <summary>Goes to the next page (or spread).</summary>
    public void NextPage()
    {
        if (!ReflowGoToPage(_reflowPage + 1) && !Reflowing)
        {
            _controller?.NextPage();
        }
    }

    /// <summary>Goes to the previous page (or spread).</summary>
    public void PreviousPage()
    {
        if (!ReflowGoToPage(_reflowPage - 1) && !Reflowing)
        {
            _controller?.PreviousPage();
        }
    }

    /// <summary>Zooms to actual size, the page width or the whole page.</summary>
    /// <param name="mode">The zoom.</param>
    public void ZoomTo(ZoomMode mode)
    {
        if (Reflowing)
        {
            SetTextScale(1); // the reading mode's text is as wide as the view at any size
            return;
        }

        _controller?.ZoomTo(mode);
    }

    /// <summary>Draws every tile again, for example after the session's backend changed what it draws with.</summary>
    public void Redraw() => _controller?.Redraw();

    /// <summary>Zooms by a factor about the centre of the viewport.</summary>
    /// <param name="factor">The factor (above 1 zooms in).</param>
    public void ZoomBy(double factor)
    {
        if (Reflowing)
        {
            SetTextScale(_reflowTextScale * factor); // the reading mode zooms its text (#693)
            return;
        }

        _controller?.ZoomBy(factor);
    }

    /// <summary>Scrolls the least distance that brings an area of a page into view (a found match, an annotation), or centres it.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The area in the page's default user space.</param>
    public void Reveal(int pageIndex, PdfRectangle area) => _controller?.Reveal(pageIndex, area);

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
        return !Reflowing && _controller is { } controller && controller.TryGetPagePoint(x, y, out point);
    }

    /// <inheritdoc/>
    public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
    {
        transform = Broadside.Graphics.Matrix.Identity;
        return !Reflowing && _controller is { } controller && controller.TryGetPageTransform(pageIndex, out transform);
    }

    /// <inheritdoc/>
    DocumentSession? IDocumentViewer.Session => _controller?.Session;

    /// <inheritdoc/>
    int IDocumentViewer.PageIndex => Reflowing ? _reflowPage : State.PageIndex;

    /// <inheritdoc/>
    int IDocumentViewer.PageCount => State.PageCount;

    /// <inheritdoc/>
    double IDocumentViewer.Zoom => State.Zoom;

    /// <inheritdoc/>
    PageLabelTable? IDocumentViewer.PageLabels => null;

    /// <inheritdoc/>
    PageLayoutOptions? IDocumentViewer.LayoutOptions => _layoutOptions;

    /// <inheritdoc/>
    Broadside.Rendering.ColorFilter? IDocumentViewer.ColorFilter
    {
        get => _colorFilter;
        set
        {
            _colorFilter = value;
            _controller?.SetColorFilter(value);
            RequestRender(); // the theme follows dark mode (#665)
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---- Text and theme (#665) ----

    IViewerStrings IDocumentViewer.Strings => Strings;

    System.Globalization.CultureInfo IDocumentViewer.Culture => Culture;

    internal IViewerStrings Strings => Options?.Strings ?? _controller?.Session?.Strings ?? ViewerStrings.Default;

    internal System.Globalization.CultureInfo Culture => Options?.Culture ?? _controller?.Session?.Culture ?? System.Globalization.CultureInfo.CurrentUICulture;

    internal bool RightToLeft => ViewerStrings.IsRightToLeft(Culture);

    /// <summary>The colors the view draws with: the options' theme, or the light or dark one by the color filter in force.</summary>
    internal ViewerTheme Theme =>
        ViewerTheme.Resolve(Options?.Theme, (_controller?.Session?.ColorFilter ?? _colorFilter ?? Options?.ColorFilter) == Broadside.Rendering.ColorFilter.DarkMode);

    ViewerTheme IThemedViewer.Theme => Theme;

    internal string Text(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(Strings, key, Culture, arguments);

    /// <inheritdoc/>
    void IDocumentViewer.SetLayout(PageLayoutOptions options)
    {
        _layoutOptions = options;
        _controller?.SetLayoutOptions(options);
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _reflow?.Dispose();
        _reflow = null;
        if (_controller is not null)
        {
            await _controller.DisposeAsync().ConfigureAwait(true);
            _controller = null;
        }

        _ownedClient?.Dispose();
        _ownedClient = null;
    }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        _controller = new ViewerController(this);
        _controller.CalibrationPrompt = AskForCalibrationAsync;
        _controller.ViewportChanged += (_, _) => ViewportChanged?.Invoke(this, EventArgs.Empty);
        InitializeSigning(_controller);
        InitializeContentEditing(_controller);
        _overlayPrompt = new OverlayPrompt(this);
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (_controller is null)
        {
            return;
        }

        if (!string.Equals(Class, _renderedClass, StringComparison.Ordinal) || !string.Equals(Label, _renderedLabel, StringComparison.Ordinal)
            || !ReferenceEquals(Options, _renderedOptions))
        {
            _renderedClass = Class;
            _renderedLabel = Label;
            _renderedOptions = Options; // its text, culture and theme (#665)
            _dirty = true;
        }

        _controller.AllowAnnotationEditing = AllowAnnotationEditing;
        _controller.TileObserver = TileObserver;
        _controller.SetShowAnnotations(ShowAnnotations);
        // The color filter and the layout follow their parameters when the parent changes them; in between, a toolbar may change them
        // through IDocumentViewer, and a parent that re-renders with the same values does not undo that.
        if (!_parametersApplied || ColorFilter != _appliedColorFilter)
        {
            _appliedColorFilter = _colorFilter = ColorFilter;
            _controller.SetColorFilter(ColorFilter);
            _dirty = true;
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }

        if (!_parametersApplied || !ReferenceEquals(LayoutOptions, _appliedLayoutOptions))
        {
            _appliedLayoutOptions = _layoutOptions = LayoutOptions;
            _controller.SetLayoutOptions(LayoutOptions);
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }

        _parametersApplied = true;
        if (_attached)
        {
            await OpenIfChangedAsync().ConfigureAwait(true);
            await ApplyReflowParametersAsync().ConfigureAwait(true); // issue #693
        }
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await FocusPasswordAsync().ConfigureAwait(true); // issue #664
        ScrollReflow(); // issue #693
        if (firstRender && _controller is not null)
        {
            await _controller.AttachAsync().ConfigureAwait(true);
            _attached = true;
            await OpenIfChangedAsync().ConfigureAwait(true);
            await ApplyReflowParametersAsync().ConfigureAwait(true); // issue #693
        }
    }

    /// <summary>
    /// Renders only when the viewer's own markup changed (its text layer, status or attributes), not each time the parent re-renders
    /// (it does on every page change through <see cref="OnStateChanged"/>): diffing the text layer of every loaded page would stall a
    /// scroll on a phone (#357).
    /// </summary>
    /// <returns>Whether to render.</returns>
    protected override bool ShouldRender()
    {
        bool render = _dirty;
        _dirty = false;
        return render;
    }

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (_controller is null)
        {
            return;
        }

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", _controller.ElementId);
        string hostClass = Reflowing ? "bs-viewer bs-reflowing" : "bs-viewer"; // the reading mode hides the pages (#693)
        builder.AddAttribute(2, "class", Class is null ? hostClass : hostClass + " " + Class);
        builder.AddAttribute(3, "tabindex", "0");
        builder.AddAttribute(4, "role", "region");
        builder.AddAttribute(5, "aria-label", Label ?? Text("viewer.name"));
        builder.AddAttribute(6, "aria-busy", _controller.State.IsLoading ? "true" : "false");

        // The theme (#665): CSS custom properties with no specificity, so an app's own rule for them wins.
        builder.OpenElement(17, "style");
        builder.AddContent(18, ThemeCss.Rule(_controller.ElementId, Theme));
        builder.CloseElement();

        builder.OpenElement(7, "canvas");
        builder.AddAttribute(8, "aria-hidden", "true");
        builder.CloseElement();
        RenderReflow(builder); // issue #693

        string? status = _error ?? (_controller.State.IsLoading ? Text("viewer.loading") : null);
        if (status is not null)
        {
            builder.OpenElement(9, "div");
            builder.AddAttribute(10, "class", "bs-status");
            builder.AddAttribute(11, "role", "status");
            builder.AddContent(12, status);
            builder.CloseElement();
        }

        builder.OpenElement(13, "div");
        builder.AddAttribute(14, "class", "bs-a11y");
        builder.AddAttribute(15, "role", "document");
        if (_controller.Bridge is { } bridge)
        {
            builder.AddAttribute(16, "aria-label", bridge.Root.Name ?? Label ?? Text("a11y.document"));
            AccessibleText.Render(builder, _controller, bridge);
        }

        builder.CloseElement();
        RenderSignatureDialog(builder);
        RenderFileInput(builder); // issue #664
        RenderDataInput(builder); // issue #663
        RenderPasswordPrompt(builder);
        RenderRedactionConfirmation(builder);
        RenderCalibrationPrompt(builder); // issue #667
        RenderSignedWarning(builder); // issue #807
        builder.CloseElement();
    }

    /// <summary>Re-renders the text layer (pages loaded or changed).</summary>
    internal void RequestRender()
    {
        _dirty = true;
        _ = InvokeAsync(StateHasChanged);
    }

    internal void RaiseStateChanged(PdfViewerState state)
    {
        if (state.IsLoading != _wasLoading)
        {
            _wasLoading = state.IsLoading;
            RequestRender();
        }

        if (OnStateChanged.HasDelegate)
        {
            _ = InvokeAsync(() => OnStateChanged.InvokeAsync(state));
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void RaiseAction(ViewerActionEventArgs action)
    {
        if (OnAction.HasDelegate)
        {
            _ = InvokeAsync(() => OnAction.InvokeAsync(action));
        }
    }

    internal void RaiseXfaForm(XfaFormEventArgs notice)
    {
        if (OnXfaForm.HasDelegate)
        {
            _ = InvokeAsync(() => OnXfaForm.InvokeAsync(notice));
        }
    }

    internal void ReportError(Exception exception)
    {
        if (OnError.HasDelegate)
        {
            _ = InvokeAsync(() => OnError.InvokeAsync(exception));
        }
    }

    /// <summary>The options a document opens with: the app's, with the browser's image decoder and the view's password prompt.</summary>
    private async Task<ViewerOptions> OpenOptionsAsync()
    {
        ViewerOptions options = FileFlows.WithPasswordPrompt(Options, PasswordPrompt ?? _overlayPrompt) ?? new ViewerOptions();
        if (options.Engine is null)
        {
            // The browser's own image decoder is on by default (#373); the options can turn it off by name or all platform
            // decoding off, and an engine the app gives is used as it is.
            (options.DocumentOptions ??= new PdfOptions()).UseBrowserImageDecoder();
            await BrowserImageDecoder.InitializeAsync().ConfigureAwait(true);
        }

        return options;
    }

    private async Task OpenIfChangedAsync()
    {
        if (ReferenceEquals(Session, _openedSession) && Equals(Source, _openedSource))
        {
            return;
        }

        await AnnounceClosingAsync(canCancel: false).ConfigureAwait(true); // issue #664
        _openedSession = Session;
        _openedSource = Source;
        _pickedName = null;
        _error = null;
        try
        {
            if (Session is { } session)
            {
                await _controller!.OpenAsync(_ => Task.FromResult(session), ownsSession: false, LayoutOptions).ConfigureAwait(true);
            }
            else if (Source is { } source)
            {
                Uri address = source.IsAbsoluteUri ? source : new Uri(new Uri(Navigation.BaseUri), source);
                HttpClient client = HttpClient ?? (_ownedClient ??= new HttpClient());
                ViewerOptions options = await OpenOptionsAsync().ConfigureAwait(true);
                await _controller!.OpenAsync(token => DocumentSession.OpenAsync(client, address, options, token), ownsSession: true, LayoutOptions)
                    .ConfigureAwait(true);
            }
        }
#pragma warning disable CA1031 // shown in the viewer and reported to the host
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _error = Text("files.openError", exception.Message);
            ReportError(exception);
        }

        if (Reflowing)
        {
            // The reading mode follows the new document from its first page (#693).
            _reflow?.Detach();
            _figures.Clear();
            _viewMode = ViewMode.Pages;
            await SwitchModeAsync(ViewMode.Reflow).ConfigureAwait(true);
        }

        _dirty = true;
        StateHasChanged();
    }
}
