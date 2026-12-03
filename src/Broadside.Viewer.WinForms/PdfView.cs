using System.ComponentModel;
using System.Drawing;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Broadside.Rendering;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// A Windows Forms control that shows a PDF document on the shared viewer core. Tiles render off the UI thread with the fully managed
/// software rasterizer (unless the options name another backend) and are copied into GDI+ bitmaps there; the view paints them,
/// double-buffered, with the selection, search highlights and focus rings every frame.
/// </summary>
/// <remarks>
/// <para>
/// Mouse, touch, pen, wheel and keyboard input go through one <see cref="InputModel"/>, so pan, fling, pinch and double-tap behave as
/// in the other Broadside viewers. A mouse drag over text selects it (double click: word, triple: line); on touch a long press
/// selects a word and handles extend it. Touch and pen arrive as Windows pointer messages, never as promoted mouse input. Links and
/// form fields go through the <see cref="AnnotationLayer"/>: links inside the document navigate, every other action (URIs, launches,
/// scripts) is raised as <see cref="ActionRequested"/> and never performed. A focused text or choice field opens a text box, a combo
/// box or (a multi-select list box) a multi-select list over the widget; an edit redraws only the overlay tiles it touches.
/// Keys: arrows, Page Up/Down, Home/End, +/-/0, Tab between fields and links, Enter, Ctrl+A, Ctrl+C, F3 (find next) and the
/// single-letter quick navigation of screen readers (H headings, T tables, L lists, K links, F fields, P pages).
/// </para>
/// <para>
/// Accessibility clients see a document whose children are its loaded pages, each with its text in reading order as its value and
/// the accessibility bridge's nodes (headings, paragraphs, lists, tables, figures, links, fields) as its children.
/// </para>
/// <para>
/// The view follows the window's DPI (per-monitor V2: <see cref="Control.DeviceDpi"/> sets the pixel ratio) and Windows' high-contrast
/// mode. It is the same control as the WPF shell's <c>PdfView</c>, member for member where both frameworks allow.
/// </para>
/// <para>ISO 32000-2 §12.3.2 (destinations), §12.5.6.5 (link annotations), §12.7 (interactive forms), §14.8, §14.9.3 and §14.11.2.</para>
/// </remarks>
[ToolboxItem(true)]
[DefaultEvent(nameof(StateChanged))]
[DefaultProperty(nameof(Source))]
public sealed partial class PdfView : Control, IViewerHost, IDocumentViewer
{
    private const long MousePointer = 1;
    private const long TouchPointers = 1L << 32;
    private const long PenPointers = 2L << 32;
    private static readonly Lazy<HttpClient> SharedHttp = new(() => new HttpClient());

    private readonly FrameRenderer _renderer = new();
    private readonly System.Windows.Forms.Timer _frames = new() { Interval = 15 };
    private readonly Dictionary<uint, (long Id, PointerKind Kind)> _pointers = [];
    private string? _source;
    private DocumentSession? _sessionSource;
    private PageLayoutOptions? _layoutOptions;
    private bool _showAnnotations = true;
    private ColorFilter? _colorFilter;
    private Control? _editorView;
    private FreeTextEdit? _editorFreeText;
    private ContentItem? _editorContent;
    private Font? _editorFont;
    private bool _framePending;
    private bool _mouseDown;
    private int _clicks;
    private long _lastClick;
    private Point _lastClickAt;
    private int _openGeneration;
    private bool _disposed;
    private EventHandler? _viewChanged;
    private ViewerTheme? _publishedTheme;
    private PdfViewAccessibleObject? _accessible;

    /// <summary>Initializes a new instance of the <see cref="PdfView"/> class; set <see cref="Source"/> or <see cref="Session"/> to show a document.</summary>
    public PdfView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.SupportsTransparentBackColor, false);
        TabStop = true;

        // Control's constructor installed the Windows Forms synchronization context the controller wakes the UI thread through.
        Controller = new ViewerController(this, FrameRenderer.CreateImage);
        Controller.ViewportChanged += (_, _) => ViewportChanged?.Invoke(this, EventArgs.Empty);
        PasswordPrompt = new DialogPrompt(this);
        _frames.Tick += (_, _) => OnFrameTick();
    }

    /// <summary>Raised when the page, page count, zoom or loading state changes.</summary>
    [Category("Behavior")]
    public event EventHandler<PdfViewStateChangedEventArgs>? StateChanged;

    /// <summary>
    /// Raised for every action a link, widget or annotation asks for. Destinations inside the document have already been followed when
    /// this is raised; URIs, launches, named actions and scripts are never performed by the view.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.6 (actions) and §12.5.6.5 (link annotations).</remarks>
    [Category("Action")]
    public event EventHandler<ViewerActionEventArgs>? ActionRequested;

    /// <summary>Raised when opening the document, loading a page's text or links, or drawing fails.</summary>
    [Category("Behavior")]
    public event EventHandler<PdfViewErrorEventArgs>? Error;

    /// <summary>Gets or sets the document to show: a file path, or an http(s) address read through range requests.</summary>
    [Category("Behavior")]
    [DefaultValue(null)]
    public string? Source
    {
        get => _source;
        set
        {
            if (!string.Equals(_source, value, StringComparison.Ordinal))
            {
                _source = value;
                Reopen();
            }
        }
    }

    /// <summary>Gets or sets a document session the host opened (and disposes); it takes precedence over <see cref="Source"/>.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DocumentSession? Session
    {
        get => _sessionSource;
        set
        {
            if (!ReferenceEquals(_sessionSource, value))
            {
                _sessionSource = value;
                Reopen();
            }
        }
    }

    /// <summary>Gets or sets the page layout (continuous by default); changes apply at once, keeping the current page.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PageLayoutOptions? LayoutOptions
    {
        get => _layoutOptions;
        set
        {
            _layoutOptions = value;
            Controller.SetLayoutOptions(value);
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets or sets a value indicating whether annotations and form fields are drawn and interactive (default true).</summary>
    /// <remarks>ISO 32000-2 §12.5.</remarks>
    [Category("Behavior")]
    [DefaultValue(true)]
    public bool ShowAnnotations
    {
        get => _showAnnotations;
        set
        {
            _showAnnotations = value;
            Controller.SetShowAnnotations(value);
        }
    }

    /// <summary>Gets or sets a value indicating whether markup annotations can be selected and dragged (default false; links and fields always work).</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    public bool AllowAnnotationEditing
    {
        get => Controller.AllowAnnotationEditing;
        set => Controller.AllowAnnotationEditing = value;
    }

    /// <summary>
    /// Gets or sets the color filter the pages are drawn with, such as <see cref="Rendering.ColorFilter.DarkMode"/> for smart dark mode;
    /// <see langword="null"/> (the default) keeps the session's own (<see cref="ViewerOptions.ColorFilter"/>).
    /// </summary>
    /// <remarks>
    /// Outside ISO 32000-2 (spec #33 viewer capability 9). A change draws every tile again from the cached display lists; the paper
    /// and the space around the pages turn dark with it. See <see cref="DocumentSession.ColorFilter"/>.
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ColorFilter? ColorFilter
    {
        get => _colorFilter;
        set
        {
            _colorFilter = value;
            Controller.SetColorFilter(value);
            Invalidate();
            PublishTheme();
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets or sets the options for documents opened from <see cref="Source"/>; without a backend factory, tiles draw with the software rasterizer.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ViewerOptions? Options { get; set; }

    /// <summary>Gets what the view shows.</summary>
    [Browsable(false)]
    public PdfViewState State => Controller.State;

    /// <summary>Gets the open document's session (from <see cref="Source"/> or <see cref="Session"/>), or null.</summary>
    [Browsable(false)]
    public DocumentSession? CurrentSession => Controller.Session;

    /// <summary>Gets the text selection of the open document, or null.</summary>
    [Browsable(false)]
    public TextSelection? Selection => Controller.Selection;

    /// <summary>
    /// Gets the find-in-document search of the open document, or null. Its matches are highlighted over the pages (the current one
    /// distinctly) without drawing any page again; scroll a match into view with <see cref="Reveal"/>, or press F3.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.10 (extraction of text content). Spec #33 viewer capability 7.</remarks>
    [Browsable(false)]
    public DocumentSearch? Search => Controller.Search;

    /// <summary>Gets the annotation and link layer of the open document, or null (form values and annotation edits go through it).</summary>
    [Browsable(false)]
    public AnnotationLayer? Annotations => Controller.Annotations;

    /// <summary>
    /// Gets the annotation tools of the open document, or null: set <see cref="AnnotationTools.Active"/> to draw ink, shapes and
    /// markups, place notes and stamps, or erase; a pen's eraser end (an inverted stylus) erases (#637).
    /// </summary>
    [Browsable(false)]
    public AnnotationTools? Tools => Controller.Tools;

    /// <summary>
    /// Gets the form designer of the open document, or null: set <see cref="Broadside.Viewer.FormDesigner.IsDesigning"/> to place,
    /// move, resize and edit form fields with the pointer and the arrow keys (#678).
    /// </summary>
    [Browsable(false)]
    public FormDesigner? FormDesigner => Controller.Designer;

    /// <summary>
    /// Gets the content-editing mode of the open document, or null: set <see cref="Viewer.ContentEditing.IsEditing"/> to select, move,
    /// resize and delete the page's images, paths and text blocks, and double-click a text block to edit its text in place (#679).
    /// </summary>
    [Browsable(false)]
    public ContentEditing? ContentEditing => Controller.ContentEditing;

    /// <summary>
    /// Gets the form filling of the open document, or null: the field the keyboard edits, Tab order (each page's Tabs entry), and one
    /// commit per edit through the form API (filling through the view saves the same file as filling through the API).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7 (interactive forms), §7.7.3.3 Table 31 (Tabs). Spec #33 viewer capability 12.</remarks>
    [Browsable(false)]
    public FormFilling? Forms => Controller.Forms;

    /// <summary>Gets the accessibility bridge of the open document, or null.</summary>
    /// <remarks>ISO 32000-2 §14.8.</remarks>
    [Browsable(false)]
    public AccessibilityBridge? Accessibility => Controller.Bridge;

    /// <inheritdoc/>
    protected override Size DefaultSize => new(400, 500);

    internal ViewerController Controller { get; }

    /// <summary>The native editor over the focused form field, or <see langword="null"/>.</summary>
    internal Control? EditorView => _editorView;

    /// <summary>Gets whether the frame timer is running (tests).</summary>
    internal bool IsRendering => _frames.Enabled;

    /// <summary>Shows a page (zero-based).</summary>
    /// <param name="pageIndex">The page.</param>
    public void GoToPage(int pageIndex) => Controller.GoToPage(pageIndex);

    /// <summary>Shows the next page or spread.</summary>
    public void NextPage() => Controller.NextPage();

    /// <summary>Shows the previous page or spread.</summary>
    public void PreviousPage() => Controller.PreviousPage();

    /// <summary>Zooms to a fit mode or the actual size, animated.</summary>
    /// <param name="mode">The zoom mode.</param>
    public void ZoomTo(ZoomMode mode) => Controller.ZoomTo(mode);

    /// <summary>Zooms by a factor around the view's centre.</summary>
    /// <param name="factor">The factor (above 1 zooms in).</param>
    public void ZoomBy(double factor) => Controller.ZoomBy(factor);

    /// <summary>Scrolls the view by a distance in device-independent units, as a wheel or touchpad scroll does (no animation).</summary>
    /// <param name="deltaX">The horizontal distance; positive scrolls right.</param>
    /// <param name="deltaY">The vertical distance; positive scrolls down.</param>
    public void ScrollBy(double deltaX, double deltaY) =>
        Controller.Wheel(deltaX, deltaY, WheelDeltaMode.Pixel, InputModifiers.None, Controller.Width / 2, Controller.Height / 2);

    /// <summary>Scrolls so that an area of a page is in view (with a margin), such as a search match's bounds.</summary>
    /// <param name="pageIndex">The page (zero-based).</param>
    /// <param name="area">The area, in the page's default user space.</param>
    /// <remarks>ISO 32000-2 §8.3.2.3 (user space).</remarks>
    public void Reveal(int pageIndex, PdfRectangle area) => Controller.Reveal(pageIndex, area);

    /// <summary>Copies the selected text to the clipboard.</summary>
    /// <param name="cancellationToken">Stops waiting for the selection's pages to load; nothing is copied then.</param>
    /// <returns>The copied text, or null when nothing is selected or the document closed before the selection's pages loaded.</returns>
    public async Task<string?> CopySelectionAsync(CancellationToken cancellationToken = default)
    {
        string? text = await Controller.GetSelectedTextAsync().WaitAsync(cancellationToken).ConfigureAwait(true);
        if (!string.IsNullOrEmpty(text))
        {
            SetClipboard(text);
        }

        return text;
    }

    // ---- IDocumentViewer (#632): what a PdfToolbar and the side panels drive ----

    /// <inheritdoc/>
    event EventHandler? IDocumentViewer.ViewChanged
    {
        add => _viewChanged += value;
        remove => _viewChanged -= value;
    }

    /// <inheritdoc/>
    public event EventHandler? ViewportChanged;

    /// <inheritdoc/>
    public bool TryGetPagePoint(double x, double y, out PagePoint point) => Controller.TryGetPagePoint(x, y, out point);

    /// <inheritdoc/>
    public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform) => Controller.TryGetPageTransform(pageIndex, out transform);

    /// <inheritdoc/>
    DocumentSession? IDocumentViewer.Session => CurrentSession;

    /// <inheritdoc/>
    int IDocumentViewer.PageIndex => State.PageIndex;

    /// <inheritdoc/>
    int IDocumentViewer.PageCount => State.PageCount;

    /// <inheritdoc/>
    double IDocumentViewer.Zoom => State.Zoom;

    /// <inheritdoc/>
    PageLabelTable? IDocumentViewer.PageLabels => null;

    /// <inheritdoc/>
    void IDocumentViewer.GoTo(ViewTarget target) => Controller.GoTo(target);

    /// <inheritdoc/>
    void IDocumentViewer.SetLayout(PageLayoutOptions options) => LayoutOptions = options;

    /// <inheritdoc/>
    IViewerStrings IDocumentViewer.Strings => Options?.Strings ?? CurrentSession?.Strings ?? ViewerStrings.Default;

    /// <inheritdoc/>
    System.Globalization.CultureInfo IDocumentViewer.Culture => Options?.Culture ?? CurrentSession?.Culture ?? System.Globalization.CultureInfo.CurrentUICulture;

    // ---- Text and theme (#665) ----

    /// <summary>Raised when the theme the view draws with changes: the chrome bound to the view restyles itself.</summary>
    internal event EventHandler? ThemeChanged;

    /// <summary>Gets the theme the app chose: <see cref="ViewerOptions.Theme"/>, or the high-contrast theme while Windows is in high contrast.</summary>
    internal ViewerTheme? ExplicitTheme => Options?.Theme ?? (SystemInformation.HighContrast ? ViewerTheme.HighContrast : null);

    /// <summary>Gets the theme in force: <see cref="ExplicitTheme"/>, or the light or dark theme by the color filter.</summary>
    internal ViewerTheme ActiveTheme => ViewerTheme.Resolve(ExplicitTheme, Controller.LatestFrame?.IsDark ?? (ColorFilter ?? CurrentSession?.ColorFilter) == Rendering.ColorFilter.DarkMode);

    /// <summary>Gets the view's text for a key, in its table and culture.</summary>
    internal string LocalText(string key, params ReadOnlySpan<object?> arguments) => ((IDocumentViewer)this).GetText(key, arguments);

    // Restyles the chrome bound to the view when the theme in force changed.
    private void PublishTheme()
    {
        ViewerTheme theme = ActiveTheme;
        if (ReferenceEquals(theme, _publishedTheme))
        {
            return;
        }

        _publishedTheme = theme;
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Runs one frame now (tests): the work the next timer tick would do. Returns whether another frame is needed.</summary>
    internal bool RunFrame()
    {
        _framePending = false;
        return Controller.Frame();
    }

    /// <summary>Whether the view takes a key itself rather than as a dialog key (tests).</summary>
    internal bool IsInputKeyForTests(Keys keyData) => IsInputKey(keyData);

    /// <summary>Presses a key on the view, as the focused view receives it (tests).</summary>
    internal void KeyDownForTests(Keys keyData) => OnKeyDown(new KeyEventArgs(keyData));

    /// <summary>Paints the current frame into a bitmap of the view's size (tests).</summary>
    internal System.Drawing.Bitmap Snapshot()
    {
        var bitmap = new System.Drawing.Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
        using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            _renderer.Draw(graphics, Controller.LatestFrame, bitmap.Width, bitmap.Height, ExplicitTheme);
        }

        return bitmap;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _frames.Stop();
            _frames.Dispose();
            Controller.Dispose();
            _renderer.Dispose();
            _editorFont?.Dispose();
        }

        base.Dispose(disposing);
    }

    // ---- Layout and painting ----

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ResizeController();
        if (_framePending)
        {
            _frames.Start();
        }
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ResizeController();
    }

    /// <inheritdoc/>
    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ResizeController();
    }

    /// <inheritdoc/>
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        Invalidate(); // high contrast turned on or off
        PublishTheme();
    }

    /// <inheritdoc/>
    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // OnPaint fills the whole view with the theme's background.
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        PublishTheme();
        _renderer.Draw(e.Graphics, Controller.LatestFrame, ClientSize.Width, ClientSize.Height, ExplicitTheme);
        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
        }

        base.OnPaint(e);
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => _accessible = new PdfViewAccessibleObject(this);

    // ---- Input ----

    /// <inheritdoc/>
    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End
            or Keys.Tab or Keys.Enter or Keys.Escape or Keys.Space
        || base.IsInputKey(keyData);

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Handled || _editorView is not null)
        {
            return;
        }

        if (KeyNames.Name(e.KeyData) is { } name && Controller.KeyDown(name, KeyNames.Modifiers(e.Modifiers)))
        {
            e.Handled = e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Tab && !e.Control && !e.Alt)
        {
            // Past the last field or link, Tab leaves the view as it leaves any other control.
            (TopLevelControl ?? Parent)?.SelectNextControl(this, !e.Shift, tabStopOnly: true, nested: true, wrap: true);
            e.Handled = e.SuppressKeyPress = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _mouseDown = true;
        Capture = true;
        Controller.PointerDown(MousePointer, PointerKind.Mouse, Dip(e.X), Dip(e.Y), CountClicks(e.Location), KeyNames.Current());
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        if (_mouseDown)
        {
            Controller.PointerMove(MousePointer, Dip(e.X), Dip(e.Y));
        }
        else
        {
            Controller.Hover(Dip(e.X), Dip(e.Y));
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_mouseDown)
        {
            return;
        }

        _mouseDown = false;
        Controller.PointerUp(MousePointer, Dip(e.X), Dip(e.Y));
        Capture = false;
    }

    /// <inheritdoc/>
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_mouseDown && !Capture)
        {
            _mouseDown = false;
            Controller.PointerCancel(MousePointer);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseWheel(e);

        // Windows reports 120 per notch, positive away from the user (scroll up); a notch is three lines.
        Controller.Wheel(0, -e.Delta / 40.0, WheelDeltaMode.Line, KeyNames.Current(), Dip(e.X), Dip(e.Y));
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    /// <inheritdoc/>
    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case NativeMethods.WM_MOUSEHWHEEL:
                // A tilt or horizontal swipe: positive to the right.
                Point at = PointToClient(NativeMethods.ScreenPoint(m.LParam));
                Controller.Wheel(NativeMethods.WheelDelta(m.WParam) / 40.0, 0, WheelDeltaMode.Line, KeyNames.Current(), Dip(at.X), Dip(at.Y));
                m.Result = 0;
                return;
            case NativeMethods.WM_POINTERDOWN or NativeMethods.WM_POINTERUPDATE or NativeMethods.WM_POINTERUP or NativeMethods.WM_POINTERCAPTURECHANGED
                when OnPointer(m.Msg, m.WParam, m.LParam):
                m.Result = 0; // handled: Windows promotes nothing to mouse input
                return;
        }

        base.WndProc(ref m);
    }

    // Touch and pen through WM_POINTER (mouse input stays with the mouse events): returns whether the message was the view's.
    private bool OnPointer(int message, nint wParam, nint lParam)
    {
        uint id = NativeMethods.PointerId(wParam);
        if (message == NativeMethods.WM_POINTERCAPTURECHANGED)
        {
            if (_pointers.Remove(id, out (long Id, PointerKind Kind) lost))
            {
                Controller.PointerCancel(lost.Id);
                return true;
            }

            return false;
        }

        Point at = PointToClient(NativeMethods.ScreenPoint(lParam));
        switch (message)
        {
            case NativeMethods.WM_POINTERDOWN:
                if (!NativeMethods.GetPointerType(id, out int type) || type is not (NativeMethods.PT_TOUCH or NativeMethods.PT_PEN))
                {
                    return false;
                }

                Focus();
                bool pen = type == NativeMethods.PT_PEN;
                bool eraser = pen && NativeMethods.GetPointerPenInfo(id, out NativeMethods.POINTER_PEN_INFO info)
                    && (info.penFlags & (NativeMethods.PEN_FLAG_INVERTED | NativeMethods.PEN_FLAG_ERASER)) != 0;
                (long Id, PointerKind Kind) pointer = (pen ? PenPointers + id : TouchPointers + id, pen ? PointerKind.Pen : PointerKind.Touch);
                _pointers[id] = pointer;
                Controller.PointerDown(pointer.Id, pointer.Kind, Dip(at.X), Dip(at.Y), 1, pen ? KeyNames.Current() : InputModifiers.None, eraser);
                return true;
            case NativeMethods.WM_POINTERUPDATE:
                if (!_pointers.TryGetValue(id, out (long Id, PointerKind Kind) moving))
                {
                    return false; // a pen hovering in the air, or another window's pointer
                }

                if ((NativeMethods.PointerFlags(wParam) & NativeMethods.PointerMessageFlagInContact) != 0)
                {
                    Controller.PointerMove(moving.Id, Dip(at.X), Dip(at.Y));
                }

                return true;
            default:
                if (!_pointers.Remove(id, out (long Id, PointerKind Kind) lifted))
                {
                    return false;
                }

                Controller.PointerUp(lifted.Id, Dip(at.X), Dip(at.Y));
                return true;
        }
    }

    // Windows Forms counts at most two clicks; the selection takes three (a line), so the view counts them itself.
    private int CountClicks(Point at)
    {
        long now = Environment.TickCount64;
        Size slop = SystemInformation.DoubleClickSize;
        bool repeat = now - _lastClick <= SystemInformation.DoubleClickTime
            && Math.Abs(at.X - _lastClickAt.X) <= slop.Width / 2 && Math.Abs(at.Y - _lastClickAt.Y) <= slop.Height / 2;
        _clicks = repeat ? Math.Min(_clicks + 1, 3) : 1;
        _lastClick = now;
        _lastClickAt = at;
        return _clicks;
    }

    // ---- IViewerHost ----

    void IViewerHost.RequestFrame()
    {
        _framePending = true;
        if (!_disposed && !_frames.Enabled)
        {
            _frames.Start();
        }
    }

    void IViewerHost.RequestPaint() => Invalidate();

    void IViewerHost.StateChanged(PdfViewState state)
    {
        StateChanged?.Invoke(this, new PdfViewStateChangedEventArgs(state));
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    void IViewerHost.ActionRequested(ViewerActionEventArgs e) => ActionRequested?.Invoke(this, e);

    void IViewerHost.Error(Exception exception) => Error?.Invoke(this, new PdfViewErrorEventArgs(exception));

    void IViewerHost.EditorChanged(FieldEditor? editor)
    {
        if (_editorView is { } old)
        {
            // The editor may be closing from its own event (Enter, focus leaving it): it is disposed after that returns.
            _editorView = null;
            old.Visible = false;
            Controls.Remove(old);
            if (IsHandleCreated && !_disposed)
            {
                BeginInvoke(old.Dispose);
            }
            else
            {
                old.Dispose();
            }
        }

        _editorFreeText = editor?.FreeText;
        _editorContent = editor?.Content;
        if (editor is null)
        {
            return;
        }

        Control view = editor switch
        {
            { Kind: FieldEditorKind.Choice, IsMultiSelect: true } => CreateMultiSelectEditor(editor),
            { Kind: FieldEditorKind.Choice } => CreateChoiceEditor(editor),
            _ => CreateTextEditor(editor),
        };
        view.Visible = false;
        _editorView = view;
        Controls.Add(view);
    }

    void IViewerHost.EditorMoved(double x, double y, double width, double height)
    {
        if (_editorView is not { } view)
        {
            return;
        }

        double ratio = Controller.PixelRatio;
        view.Bounds = new Rectangle(
            (int)Math.Round(x * ratio), (int)Math.Round(y * ratio), (int)Math.Round(Math.Max(width, 44) * ratio), (int)Math.Round(Math.Max(height, 22) * ratio));
        double size = 0;
        if (_editorFreeText is { } freeText)
        {
            size = Math.Max(1, freeText.FontSize * freeText.GetScale(width, height)); // the page's points at the view's zoom (#752)
        }

        if (_editorContent is { FontSize: > 0 } block)
        {
            double area = block.Bounds.Width * block.Bounds.Height;
            double scale = area > 0 && width > 0 && height > 0 ? Math.Sqrt(width * height / area) : 1;
            size = Math.Max(1, block.FontSize * scale); // the block's points at the view's zoom (#679)
        }

        if (size > 0)
        {
            Font? previous = _editorFont;
            _editorFont = new Font(_editorFreeText is null ? view.Font.FontFamily : new FontFamily("Arial"), (float)(size * ratio), GraphicsUnit.Pixel);
            view.Font = _editorFont;
            previous?.Dispose();
        }

        if (!view.Visible)
        {
            view.Visible = true;
            view.Focus();
        }
    }

    void IViewerHost.AccessibilityChanged(AccessibilityChange change)
    {
        _accessible?.OnAccessibilityChanged(change); // only once a client asked for the tree
    }

    void IViewerHost.CopyText(string text) => SetClipboard(text);

    // ---- Frames ----

    private void OnFrameTick()
    {
        _framePending = false;
        bool more;
        try
        {
            more = Controller.Frame();
        }
#pragma warning disable CA1031 // a failing frame is reported; the next tick runs another
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
            more = false;
        }

        if (!more && !_framePending)
        {
            _frames.Stop();
        }
    }

    private void ResizeController()
    {
        double ratio = DeviceDpi > 0 ? DeviceDpi / 96.0 : 1;
        Controller.Resize(ClientSize.Width / ratio, ClientSize.Height / ratio, ratio);
    }

    // Device pixels to the controller's device-independent units.
    private double Dip(int pixels) => pixels / Controller.PixelRatio;

    private static void SetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (ExternalException)
        {
            // Another process holds the clipboard; the copy is dropped, as a failed Ctrl+C is in other applications.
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
                await Controller.OpenAsync(_ => Task.FromResult(session), ownsSession: false, LayoutOptions).ConfigureAwait(true);
            }
            else if (!string.IsNullOrEmpty(source))
            {
                ViewerOptions? options = WithPasswordPrompt(Options);
                await Controller.OpenAsync(token => OpenSourceAsync(source, options, token), ownsSession: true, LayoutOptions).ConfigureAwait(true);
            }
            else
            {
                Controller.CloseDocument();
            }
        }
#pragma warning disable CA1031 // the host hears why the document did not open
        catch (Exception exception) when (generation == _openGeneration)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
        }
    }

    private static async Task<DocumentSession> OpenSourceAsync(string source, ViewerOptions? options, CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return await DocumentSession.OpenAsync(SharedHttp.Value, uri, options, cancellationToken).ConfigureAwait(true);
        }

        return await DocumentSession.OpenAsync(source, options, cancellationToken).ConfigureAwait(true); // prompts for a password on this thread
    }

    // ---- Form-field editors ----

    private TextBox CreateTextEditor(FieldEditor editor)
    {
        // The box only takes input: the form filling (#218) holds the text (cut at MaxLen, one line unless multi-line) and writes it
        // once when the edit ends (#543). Enter and focus loss commit; Escape abandons the edit.
        bool multiline = editor.IsMultiline;
        var box = new TextBox
        {
            Text = editor.Text,
            Multiline = multiline,
            AcceptsReturn = multiline,
            WordWrap = multiline,
            UseSystemPasswordChar = editor.IsPassword,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            ForeColor = Color.Black,
            AutoSize = false,
        };
        if (editor.MaxLength is int max && max > 0)
        {
            box.MaxLength = max;
        }

        if (editor.FreeText is { } freeText)
        {
            // A free text's editor (#752) looks like its appearance: a sans-serif face, the DA color and justification.
            box.ForeColor = ThemeColors.ToColor(freeText.TextColor | 0xFF000000u);
            box.TextAlign = freeText.Justification switch
            {
                Broadside.Annotations.PdfTextJustification.Centered => HorizontalAlignment.Center,
                Broadside.Annotations.PdfTextJustification.Right => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Left,
            };
        }

        bool closed = false;
        void Close(bool commit, bool refocus)
        {
            if (!closed && ReferenceEquals(_editorView, box))
            {
                closed = true;
                _ = commit ? Controller.CommitFieldText(box.Text) : Controller.CancelFieldEdit();
                Controller.EndFieldEdit();
                if (refocus)
                {
                    Focus();
                }
            }
        }

        box.TextChanged += (_, _) =>
        {
            if (ReferenceEquals(_editorView, box))
            {
                Controller.EditorInput(box.Text);
            }
        };
        box.PreviewKeyDown += (_, e) => e.IsInputKey |= e.KeyCode is Keys.Enter or Keys.Escape;
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !multiline)
            {
                e.Handled = e.SuppressKeyPress = true;
                Close(commit: true, refocus: true);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                Close(commit: false, refocus: true);
            }
        };
        box.Leave += (_, _) => Close(commit: true, refocus: false);
        return box;
    }

    private ComboBox CreateChoiceEditor(FieldEditor editor)
    {
        var combo = new ComboBox
        {
            DropDownStyle = editor.IsEditable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
            BackColor = Color.White,
            ForeColor = Color.Black,
            FlatStyle = FlatStyle.Flat,
        };
        combo.Items.AddRange([.. editor.Options]);
        combo.SelectedIndex = editor.SelectedIndex < combo.Items.Count ? editor.SelectedIndex : -1;
        if (editor.IsEditable)
        {
            combo.Text = editor.Text;

            // An editable combo box's typed text is held by the form filling until the edit ends.
            combo.TextUpdate += (_, _) =>
            {
                if (ReferenceEquals(_editorView, combo))
                {
                    Controller.EditorInput(combo.Text);
                }
            };
        }

        // A pick commits through the form filling at once.
        combo.SelectionChangeCommitted += (_, _) =>
        {
            if (ReferenceEquals(_editorView, combo) && combo.SelectedIndex >= 0 && combo.SelectedIndex != editor.SelectedIndex)
            {
                Controller.CommitFieldChoice(combo.SelectedIndex);
            }
        };
        combo.DropDownClosed += (_, _) =>
        {
            if (ReferenceEquals(_editorView, combo) && !editor.IsEditable)
            {
                Controller.EndFieldEdit();
                Focus();
            }
        };
        combo.Leave += (_, _) =>
        {
            if (ReferenceEquals(_editorView, combo))
            {
                if (editor.IsEditable)
                {
                    Controller.CommitFieldEdit();
                }

                Controller.EndFieldEdit();
            }
        };
        return combo;
    }

    private ListBox CreateMultiSelectEditor(FieldEditor editor)
    {
        // A multi-select list box (§12.7.5.4, MultiSelect): a click toggles its option.
        var list = new ListBox
        {
            SelectionMode = SelectionMode.MultiSimple,
            BackColor = Color.White,
            ForeColor = Color.Black,
            IntegralHeight = false,
        };
        list.Items.AddRange([.. editor.Options]);
        foreach (int index in editor.SelectedIndices)
        {
            if (index < list.Items.Count)
            {
                list.SetSelected(index, true);
            }
        }

        // Every change hands the whole selection to the form filling, which holds it until focus leaves the list and then writes it
        // once through the form API.
        list.SelectedIndexChanged += (_, _) =>
        {
            if (ReferenceEquals(_editorView, list))
            {
                Controller.EditorSelectedOptions(list.SelectedIndices.Cast<int>().ToArray());
            }
        };

        void Close(bool commit)
        {
            if (ReferenceEquals(_editorView, list))
            {
                _ = commit ? Controller.CommitFieldEdit() : Controller.CancelFieldEdit();
                Controller.EndFieldEdit();
            }
        }

        // Escape abandons the picks; focus leaving the list commits them.
        list.PreviewKeyDown += (_, e) => e.IsInputKey |= e.KeyCode == Keys.Escape;
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                Close(commit: false);
                Focus();
            }
        };
        list.Leave += (_, _) => Close(commit: true);
        return list;
    }
}
