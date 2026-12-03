using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// The viewer's model of the annotations, links and form fields on its pages, independent of any UI framework: hit-testing, hover,
/// selection and keyboard focus with page rectangles for the shell to draw; link activation (raised as
/// <see cref="ActionRequested"/>, never performed); notes and popups; field editing through the form API; and annotation creation,
/// moving and deletion through the annotation API. Every edit redraws only the tiles it touches (<see cref="TileScheduler.Invalidate(int, PdfRectangle, DisplayLayers)"/>).
/// </summary>
/// <remarks>
/// <para>
/// Spec #33 viewer capability 6; ISO 32000-2 §12.5 (annotations), §12.6 (actions), §12.7 (interactive forms). The shell maps pointer
/// positions with <see cref="PageLayout.TryGetPageAt"/>, sends <see cref="PointerDown"/>, <see cref="PointerMove"/> and
/// <see cref="PointerUp"/> before its own panning or text selection (a press that returns <see langword="true"/> is the layer's), and
/// draws hover, selection and focus from <see cref="GetScreenRectangle"/> when <see cref="Changed"/> fires.
/// </para>
/// <para>
/// Like the document, the layer is single-threaded: call it from the shell's UI thread. A page takes part once
/// <see cref="ReadPageAsync"/> has loaded it. Pointer moves allocate nothing.
/// </para>
/// </remarks>
public sealed class AnnotationLayer : IAccessibleElementSource
{
    /// <summary>How far, in default user space units, a press must travel on a selected annotation before it drags it.</summary>
    public const double DragThreshold = 2;

    private readonly PageLoads<AnnotationPage> _loads = new();
    private static readonly CosName TabsKey = new("Tabs");
    private static readonly CosName RowOrder = new("R");
    private static readonly CosName ColumnOrder = new("C");

    private readonly TileScheduler? _scheduler;
    private AnnotationPage?[] _pages;

    // A remote document's named destinations, resolved off the UI thread when a page's links load (issue #420): the Dests tree of a
    // linearized file lies after its pages (Annex F, F.3.10), so resolving a name at activation would need a synchronous fetch.
    private readonly ConcurrentDictionary<CosObject, PdfExplicitDestination?> _namedDestinations = new();
    private AnnotationTarget? _pressed;
    private volatile XfaFormEventArgs? _xfaForm;
    private int _xfaChecked;
    private bool _xfaRaised;
    private PagePoint _pressPoint;
    private bool _dragging;
    private double _dragX;
    private double _dragY;
    private EditHistory? _history;

    /// <summary>Initializes a new instance of the <see cref="AnnotationLayer"/> class.</summary>
    /// <param name="session">The session whose document the layer works on.</param>
    /// <param name="scheduler">The scheduler whose tiles edits invalidate, or <see langword="null"/> (then only <see cref="Invalidated"/> says so).</param>
    /// <remarks>Spec #33 viewer capability 6.</remarks>
    public AnnotationLayer(DocumentSession session, TileScheduler? scheduler = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        Session = session;
        _scheduler = scheduler;
        _pages = new AnnotationPage?[session.PageCount];
        session.OptionalContentChanged += OnOptionalContentChanged;
        session.PagesChanging += OnPagesChanging;
    }

    /// <summary>Raised when the hovered, selected or focused annotation changes, or a dragged annotation moves: redraw the chrome.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised for each action of an activated link or widget, in execution order. The viewer performs none: go-tos are navigated by the
    /// shell, URIs and other files opened only after asking the user, and scripts never run (<see cref="ViewerActionEventArgs.IsScript"/>).
    /// </summary>
    public event EventHandler<ViewerActionEventArgs>? ActionRequested;

    /// <summary>
    /// Raised once, after the first page load, when the document's interactive form carries an XFA form: the viewer neither renders
    /// nor runs XFA, so the shell explains (<see cref="XfaFormEventArgs.Explanation"/>) that only the AcroForm fields are shown and
    /// filled. Raised on the caller's synchronization context.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.3 (Table 224, XFA) and Annex K (XFA forms, deprecated in PDF 2.0); spec #33 viewer capability 12.</remarks>
    public event EventHandler<XfaFormEventArgs>? XfaFormDetected;

    /// <summary>Gets the XFA notice of the document once a page has loaded (see <see cref="XfaFormDetected"/>), or <see langword="null"/>.</summary>
    public XfaFormEventArgs? XfaForm => _xfaForm;

    /// <summary>Raised after an edit changed what part of a page draws (also passed to the scheduler, when there is one).</summary>
    public event EventHandler<PageInvalidatedEventArgs>? Invalidated;

    /// <summary>Gets the session.</summary>
    public DocumentSession Session { get; }

    /// <summary>
    /// Gets or sets the undo and redo history the layer's edits are recorded in, or <see langword="null"/> (the default) to record
    /// nothing. While it is set, <see cref="Add"/>, <see cref="Edit(AnnotationTarget, Action{PdfAnnotation}, bool)"/>, <see cref="Move"/> (and so a drag), <see cref="Remove"/>,
    /// <see cref="SetFieldText(AnnotationTarget, string?)"/>, <see cref="SetFieldChoice(AnnotationTarget, string?)"/>,
    /// <see cref="SetFieldSelection(AnnotationTarget, IEnumerable{int})"/>, <see cref="ToggleField"/>, <see cref="ResetFields"/> and
    /// so <see cref="FormFilling.Commit"/> each record one step; an undo or redo re-reads the pages it touched (the
    /// <see cref="AnnotationTarget"/> indexes may shift) and raises <see cref="Invalidated"/> for the areas it changed.
    /// </summary>
    /// <exception cref="ArgumentException">The history is for another session.</exception>
    /// <remarks>Not a spec feature; the steps capture annotation dictionaries (ISO 32000-2 §12.5.2) and field dictionaries (§12.7.4.1).</remarks>
    public EditHistory? History
    {
        get => _history;
        set
        {
            if (value is not null && !ReferenceEquals(value.Session, Session))
            {
                throw new ArgumentException("The history belongs to another session.", nameof(value));
            }

            if (ReferenceEquals(value, _history))
            {
                return;
            }

            if (_history is { } old)
            {
                old.Restoring -= OnHistoryRestoring;
                old.Restored -= OnHistoryRestored;
            }

            _history = value;
            if (value is not null)
            {
                value.Restoring += OnHistoryRestoring;
                value.Restored += OnHistoryRestored;
            }
        }
    }

    /// <summary>Raised before the history undoes or redoes a step (the form filling abandons its uncommitted edit).</summary>
    internal event Action? HistoryRestoring;

    /// <summary>Gets or sets the redaction session over this layer (#653): the last one made, shared by the tools and the sidebar's search.</summary>
    internal RedactionSession? Redaction { get; set; }

    /// <summary>Raised when a widget is activated (a click or Enter): a <see cref="SigningFlow"/> opens the dialog of an unsigned signature field (#639).</summary>
    internal event Action<AnnotationTarget, PdfWidgetAnnotation>? WidgetActivated;

    /// <summary>Raised after the history undid or redid a step and the layer re-read the pages it touched.</summary>
    internal event Action? HistoryRestored;

    /// <summary>
    /// Gets or sets the accessibility bridge built over this layer (<c>new AccessibilityBridge(session, layer)</c>), so the layer keeps
    /// it current: a value or annotation edit rebuilds the page's accessible nodes, and the layer's keyboard focus moves the bridge's.
    /// </summary>
    /// <remarks>Spec #33 viewer capabilities 6 and 7.</remarks>
    public AccessibilityBridge? Accessibility { get; set; }

    /// <summary>
    /// Lists a page's links, form fields and markup annotations (comments) as accessible elements in keyboard focus order
    /// (<see cref="GetFocusOrder"/>), each named by <see cref="GetAccessibleName"/>, with a field's value and its checked, read-only
    /// and required states; the source is the annotation's dictionary (stable across edits). Links with a structure parent are left
    /// out: a tagged page's content already has them as <see cref="AccessibleRole.Link"/> nodes.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="pageIndex">The zero-based page; loaded into the layer when it is not yet.</param>
    /// <param name="destination">Receives the elements.</param>
    /// <remarks>ISO 32000-2 §12.5.1 (Tabs), §12.7.4 (field values and flags), §14.9.3 (alternate descriptions); spec #33 viewer capability 7.</remarks>
    public void GetElements(PdfPage page, int pageIndex, ICollection<AccessibleElement> destination)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, _pages.Length);
        AnnotationPage model = _pages[pageIndex] ??= AnnotationPage.Create(Session.Document, page, Session.OptionalContentState);
        foreach (int index in model.Order)
        {
            PdfAnnotation annotation = model.Entries[index].Annotation;
            if (annotation is PdfLinkAnnotation { StructParent: not null } || annotation is not (PdfLinkAnnotation or PdfWidgetAnnotation or PdfMarkupAnnotation))
            {
                continue;
            }

            (AccessibleRole role, string? value, AccessibleStates states) = Describe(annotation);
            destination.Add(new AccessibleElement(role, model.Entries[index].Rect)
            {
                Name = GetAccessibleName(new AnnotationTarget(pageIndex, index)),
                Value = value,
                States = states,
                Source = annotation.Dictionary,
            });
        }
    }

    /// <summary>Gets the annotation under the pointer, or <see langword="null"/>.</summary>
    public AnnotationTarget? Hovered { get; private set; }

    /// <summary>
    /// Gets the annotation a pointer is pressing (from <see cref="PointerDown"/> until <see cref="PointerUp"/> or
    /// <see cref="PointerCancel"/>), or <see langword="null"/>: a shell draws it pressed, so a tap on a link or field shows at once.
    /// <see cref="Changed"/> is raised when it changes.
    /// </summary>
    public AnnotationTarget? Pressed => _pressed;

    /// <summary>Gets the selected annotation (one of role <see cref="AnnotationRole.Annotation"/>), or <see langword="null"/>.</summary>
    public AnnotationTarget? Selected { get; private set; }

    /// <summary>Gets the annotation with keyboard focus (any role), or <see langword="null"/>.</summary>
    public AnnotationTarget? Focused { get; private set; }

    /// <summary>Gets the field of the focused widget, or <see langword="null"/>: the shell opens its editor over the widget.</summary>
    public PdfTerminalField? FocusedField => Focused is { } focused && TryGet(focused, out Entry entry) && entry.Annotation is PdfWidgetAnnotation widget ? widget.Field : null;

    /// <summary>Gets whether a press is dragging the selected annotation.</summary>
    public bool IsDragging => _dragging;

    /// <summary>Loads (once) a page's annotations into the layer.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="cancellationToken">Cancels the load (a remote page's fetch).</param>
    /// <returns>How many annotations of the page take part (see <see cref="AnnotationTarget.Index"/>).</returns>
    public async ValueTask<int> ReadPageAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        AnnotationPage?[] pages = _pages; // a load the pages changed under fills the old array, which is dropped (issue #654)
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, pages.Length);
        if (pages[pageIndex] is { } loaded)
        {
            return loaded.Count;
        }

        // Off the UI thread in background mode, one load per page however many ask (#357); installed back on the caller's context.
        AnnotationPage created = await _loads.LoadAsync(
            pageIndex,
            async () =>
            {
                PdfPage page = await Session.ReadPageAsync(pageIndex, CancellationToken.None).ConfigureAwait(false);
                return await Session.ReadAsync(
                    _ =>
                    {
                        AnnotationPage model = AnnotationPage.Create(Session.Document, page, Session.OptionalContentState);
                        if (Interlocked.Exchange(ref _xfaChecked, 1) == 0)
                        {
                            _xfaForm = XfaFormEventArgs.For(Session.Document);
                        }

                        if (Session.IsRemote)
                        {
                            ResolveNamedDestinations(model.Entries);
                        }

                        return model;
                    },
                    CancellationToken.None).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(true);
        pages[pageIndex] ??= created;
        if (_xfaForm is { } xfa && !_xfaRaised)
        {
            _xfaRaised = true;
            XfaFormDetected?.Invoke(this, xfa);
        }

        return pages[pageIndex]!.Count;
    }

    /// <summary>
    /// The document's pages changed (issue #654): every page's annotations are read again when next needed, and the hovered, pressed,
    /// selected and focused annotations are let go (their page indices name other pages now).
    /// </summary>
    private void OnPagesChanging(object? sender, PagesChangedEventArgs e)
    {
        _pages = new AnnotationPage?[e.PageCount];
        _loads.Reset();
        _pressed = null;
        _dragging = false;
        Hovered = null;
        Selected = null;
        Focused = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Finds the annotation of a loaded page whose dictionary is <paramref name="dictionary"/>, such as an
    /// <see cref="AccessibleNode.Source"/> the accessibility bridge focused, so the shell can move the layer's focus with it.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="dictionary">The annotation dictionary.</param>
    /// <returns>The annotation, or <see langword="null"/> when the page is not loaded or has no such annotation.</returns>
    /// <remarks>Spec #33 viewer capabilities 7 and 12.</remarks>
    public AnnotationTarget? FindTarget(int pageIndex, CosDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        return (uint)pageIndex < (uint)_pages.Length && _pages[pageIndex] is not null ? Find(pageIndex, dictionary) : null;
    }

    /// <summary>Gets whether <see cref="ReadPageAsync"/> has loaded a page.</summary>
    internal bool IsLoaded(int pageIndex) => (uint)pageIndex < (uint)_pages.Length && _pages[pageIndex] is not null;

    /// <summary>Gets how many annotations of a page take part: 0 until <see cref="ReadPageAsync"/> loaded it.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <returns>The count.</returns>
    public int GetCount(int pageIndex) => (uint)pageIndex < (uint)_pages.Length && _pages[pageIndex] is { } page ? page.Count : 0;

    /// <summary>Gets an annotation.</summary>
    /// <param name="target">The annotation.</param>
    /// <returns>The annotation's view.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    public PdfAnnotation GetAnnotation(AnnotationTarget target) => Get(target).Annotation;

    /// <summary>Gets what an annotation does when activated.</summary>
    /// <param name="target">The annotation.</param>
    /// <returns>The role.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    public AnnotationRole GetRole(AnnotationTarget target) => Get(target).Role;

    /// <summary>Gets an annotation's rectangle (<c>Rect</c>) in its page's default user space.</summary>
    /// <param name="target">The annotation.</param>
    /// <returns>The rectangle.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.2, Table 166.</remarks>
    public PdfRectangle GetRectangle(AnnotationTarget target) => Get(target).Rect;

    /// <summary>
    /// Gets where to draw an annotation's hover, selection or focus chrome, in viewport pixels: its rectangle, moved along while it is
    /// dragged.
    /// </summary>
    /// <param name="target">The annotation.</param>
    /// <param name="layout">The layout the viewport looks at.</param>
    /// <param name="viewport">The viewport.</param>
    /// <returns>The rectangle in viewport pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    public LayoutRectangle GetScreenRectangle(AnnotationTarget target, PageLayout layout, in Viewport viewport)
    {
        ArgumentNullException.ThrowIfNull(layout);
        PdfRectangle rect = Get(target).Rect;
        if (_dragging && Selected == target)
        {
            rect = new PdfRectangle(rect.Left + _dragX, rect.Bottom + _dragY, rect.Right + _dragX, rect.Top + _dragY);
        }

        return layout.PageToViewport(viewport, target.PageIndex, rect);
    }

    /// <summary>
    /// Finds the topmost annotation at a point: links by their activation region (<c>QuadPoints</c>, else <c>Rect</c>), others by
    /// <c>Rect</c>, edges included.
    /// </summary>
    /// <param name="point">The point, from <see cref="PageLayout.TryGetPageAt"/>.</param>
    /// <returns>The annotation, or <see langword="null"/> (also when the page is not loaded).</returns>
    /// <remarks>ISO 32000-2 §12.5.2 and §12.5.6.5 (Table 176, QuadPoints). Allocates nothing.</remarks>
    public AnnotationTarget? HitTest(in PagePoint point)
    {
        if ((uint)point.PageIndex >= (uint)_pages.Length || _pages[point.PageIndex] is not { } page)
        {
            return null;
        }

        int index = page.HitTest(point.X, point.Y);
        return index < 0 ? null : new AnnotationTarget(point.PageIndex, index);
    }

    // ---- Pointer ----

    /// <summary>
    /// A press: on an annotation, selects it (and may start dragging it); on a widget, focuses its field. Links and widgets activate on
    /// <see cref="PointerUp"/> over the same annotation.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns>Whether the press is the layer's (the shell then neither pans nor selects text).</returns>
    public bool PointerDown(in PagePoint point)
    {
        _dragging = false;
        _dragX = _dragY = 0;
        _pressPoint = point;
        _pressed = HitTest(point);
        if (_pressed is not { } target)
        {
            Select(null);
            return false;
        }

        Changed?.Invoke(this, EventArgs.Empty);

        switch (Get(target).Role)
        {
            case AnnotationRole.Annotation:
                Select(target);
                Focus(target);
                break;
            case AnnotationRole.Field:
                Select(null);
                Focus(target);
                break;
            default:
                Select(null);
                break;
        }

        return true;
    }

    /// <summary>
    /// A pointer move: drags the selected annotation while a press on it lasts, otherwise updates <see cref="Hovered"/>.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns>The hovered annotation (the shell picks its cursor from <see cref="GetRole"/>), or <see langword="null"/>.</returns>
    /// <remarks>Allocates nothing.</remarks>
    public AnnotationTarget? PointerMove(in PagePoint point)
    {
        if (_pressed is { } pressed && Selected == pressed && point.PageIndex == pressed.PageIndex && CanEdit(Get(pressed)))
        {
            double dx = point.X - _pressPoint.X;
            double dy = point.Y - _pressPoint.Y;
            if (_dragging || Math.Abs(dx) >= DragThreshold || Math.Abs(dy) >= DragThreshold)
            {
                _dragging = true;
                _dragX = dx;
                _dragY = dy;
                Changed?.Invoke(this, EventArgs.Empty);
                return pressed;
            }
        }

        AnnotationTarget? hovered = HitTest(point);
        if (hovered != Hovered)
        {
            Hovered = hovered;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return hovered;
    }

    /// <summary>
    /// A release: ends a drag by moving the annotation (<see cref="PdfAnnotation.Move"/>), or activates the pressed link or widget when
    /// released over it (<see cref="Activate"/>).
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns>Whether the press was the layer's.</returns>
    public bool PointerUp(in PagePoint point)
    {
        AnnotationTarget? pressed = _pressed;
        _pressed = null;
        if (pressed is not { } target)
        {
            return false;
        }

        Changed?.Invoke(this, EventArgs.Empty);

        if (_dragging)
        {
            _dragging = false;
            (double dx, double dy) = point.PageIndex == target.PageIndex ? (point.X - _pressPoint.X, point.Y - _pressPoint.Y) : (_dragX, _dragY);
            _dragX = _dragY = 0;
            Move(target, dx, dy);
            return true;
        }

        if (HitTest(point) == target && Get(target).Role != AnnotationRole.Annotation)
        {
            Activate(target);
        }

        return true;
    }

    /// <summary>Abandons a press: a drag in progress snaps back.</summary>
    public void PointerCancel()
    {
        if (_pressed is not null)
        {
            _pressed = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        if (_dragging)
        {
            _dragging = false;
            _dragX = _dragY = 0;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---- Selection, focus and activation ----

    /// <summary>Selects an annotation, or clears the selection.</summary>
    /// <param name="target">The annotation, or <see langword="null"/>.</param>
    public void Select(AnnotationTarget? target)
    {
        if (target is { } t)
        {
            _ = Get(t);
        }

        if (Selected != target)
        {
            Selected = target;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gives an annotation keyboard focus, or clears it.</summary>
    /// <param name="target">The annotation, or <see langword="null"/>.</param>
    public void Focus(AnnotationTarget? target)
    {
        if (target is { } t)
        {
            _ = Get(t);
        }

        if (Focused != target)
        {
            Focused = target;
            Changed?.Invoke(this, EventArgs.Empty);
            if (target is { } focused && Accessibility is { } bridge && bridge.IsPageLoaded(focused.PageIndex)
                && bridge.FindNode(focused.PageIndex, Get(focused).Annotation.Dictionary) is { } node && !ReferenceEquals(node, bridge.Focus))
            {
                bridge.SetFocus(node);
            }
        }
    }

    /// <summary>
    /// Moves keyboard focus to the next annotation in tab order (Tab): within a page in its <c>Tabs</c> order, then on to the next loaded
    /// page. The accessibility seam: a screen-reader shell follows <see cref="Focused"/> and reads <see cref="GetAccessibleName"/>.
    /// </summary>
    /// <returns>Whether focus moved (false past the last annotation of the last loaded page; focus is then cleared).</returns>
    /// <remarks>ISO 32000-2 §12.5.1 and Table 31 (<c>Tabs</c>: R row order, C column order, A annotation order; S structure order
    /// falls back to annotation order).</remarks>
    public bool FocusNext() => MoveFocus(forward: true);

    /// <summary>Moves keyboard focus to the previous annotation in tab order (Shift+Tab), as <see cref="FocusNext"/> describes.</summary>
    /// <returns>Whether focus moved.</returns>
    public bool FocusPrevious() => MoveFocus(forward: false);

    /// <summary>Lists a loaded page's annotations in tab order.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="destination">Receives the annotations.</param>
    /// <returns>How many there are; when more than fit, call again with a larger span.</returns>
    /// <remarks>ISO 32000-2 §12.5.1 and Table 31 (<c>Tabs</c>).</remarks>
    public int GetFocusOrder(int pageIndex, Span<AnnotationTarget> destination)
    {
        if ((uint)pageIndex >= (uint)_pages.Length || _pages[pageIndex] is not { } page)
        {
            return 0;
        }

        for (int i = 0; i < page.Order.Length && i < destination.Length; i++)
        {
            destination[i] = new AnnotationTarget(pageIndex, page.Order[i]);
        }

        return page.Order.Length;
    }

    /// <summary>
    /// Gets a short text naming an annotation for assistive technology: a field's alternate name (<c>TU</c>) or name, else the
    /// annotation's <c>Contents</c>, else a link's URI, else its subtype.
    /// </summary>
    /// <param name="target">The annotation.</param>
    /// <returns>The name.</returns>
    /// <remarks>ISO 32000-2 §12.7.4.1 (Table 226, TU), §12.5.2 (Contents), §14.9.3 (alternate descriptions).</remarks>
    public string GetAccessibleName(AnnotationTarget target)
    {
        PdfAnnotation annotation = Get(target).Annotation;
        if (annotation is PdfWidgetAnnotation { Field: { } field })
        {
            return field.AlternateName ?? field.PartialName;
        }

        if (!string.IsNullOrEmpty(annotation.Contents))
        {
            return annotation.Contents;
        }

        if (annotation is PdfLinkAnnotation { Action: PdfUriAction { Uri: { } uri } })
        {
            return uri;
        }

        return KindName(Session, annotation);
    }

    /// <summary>The localized name of an annotation's kind: its subtype's text (<c>annotations.kind.&lt;Subtype&gt;</c>), or the subtype itself.</summary>
    internal static string KindName(DocumentSession session, PdfAnnotation annotation)
    {
        // A measurement is listed by what it measures (#667); its Contents is the reading.
        if (Measurement.IsMeasurement(annotation))
        {
            return session.Text(annotation switch
            {
                PdfLineAnnotation => "measure.distance",
                PdfPolyLineAnnotation => "measure.perimeter",
                _ => "measure.area",
            });
        }

        string subtype = annotation.Subtype?.Value ?? annotation.Kind.ToString();
        string key = "annotations.kind." + subtype;
        string text = session.Text(key);
        return ReferenceEquals(text, key) || string.Equals(text, key, StringComparison.Ordinal) ? subtype : text;
    }

    /// <summary>
    /// Activates an annotation (a click, or Enter on the focused one): a link raises <see cref="ActionRequested"/> for its destination
    /// or each action of its action tree; a widget gets focus, a check box toggles and a radio button turns on (unless read-only), and
    /// its own action, if any, is raised; any other annotation is selected. A remote document's named destinations are resolved when
    /// the page's annotations load; one that was not (an edit named another) is looked up asynchronously, and the actions are raised,
    /// in order, once it is known, on the caller's synchronization context.
    /// </summary>
    /// <param name="target">The annotation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.5 (Dest, A), §12.6.2 (Next), §12.7.5.2.3-12.7.5.2.4 (check boxes, radio buttons).</remarks>
    public void Activate(AnnotationTarget target)
    {
        Entry entry = Get(target);
        switch (entry.Annotation)
        {
            case PdfLinkAnnotation link:
                Focus(target);
                if (link.Action is { } action)
                {
                    RaiseActions(link, action);
                }
                else if (link.Destination is { } destination)
                {
                    RaiseActions(link, [(null, destination)]);
                }

                break;
            case PdfWidgetAnnotation widget:
                Focus(target);
                if (widget.Field is PdfToggleButtonField { IsReadOnly: false } toggle)
                {
                    Toggle(toggle, widget);
                }

                if (widget.Action is { } widgetAction)
                {
                    RaiseActions(widget, widgetAction);
                }

                WidgetActivated?.Invoke(target, widget);
                break;
            default:
                Select(target);
                Focus(target);
                break;
        }
    }

    /// <summary>
    /// Works out the viewport that shows a destination: its page scrolled to, then its left and top edge (<c>XYZ</c>, <c>FitH</c>,
    /// <c>FitV</c>, <c>FitR</c> and the bounding-box forms) at the viewport's top-left corner when it has them. The zoom is kept.
    /// </summary>
    /// <param name="destination">The destination, from <see cref="ViewerActionEventArgs.Destination"/>.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="viewport">The current viewport.</param>
    /// <returns>The viewport to set (<see cref="ProgressiveZoom.SetViewport"/>); <paramref name="viewport"/> when the destination has no page here.</returns>
    /// <remarks>ISO 32000-2 §12.3.2.2, Table 149.</remarks>
    public static Viewport GetDestinationViewport(PdfExplicitDestination destination, PageLayout layout, in Viewport viewport)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(layout);
        if (destination.PageIndex is not int pageIndex || pageIndex >= layout.PageCount)
        {
            return viewport;
        }

        Viewport scrolled = layout.ScrollTo(viewport, pageIndex);
        double? left = destination.Left;
        double? top = destination.Top;
        if (left is null && top is null)
        {
            return scrolled;
        }

        PathPoint corner = layout.PageToViewport(scrolled, pageIndex, left ?? 0, top ?? 0);
        return layout.Clamp(scrolled with
        {
            X = left is null ? scrolled.X : scrolled.X + corner.X,
            Y = top is null ? scrolled.Y : scrolled.Y + corner.Y,
        });
    }

    /// <summary>Gets an annotation's note: its text, author, popup and replies.</summary>
    /// <param name="target">The annotation.</param>
    /// <returns>The note.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.2 (Table 172) and §12.5.6.14.</remarks>
    public AnnotationNote GetNote(AnnotationTarget target)
    {
        PdfAnnotation annotation = Get(target).Annotation;
        if (annotation is not PdfMarkupAnnotation markup)
        {
            return new AnnotationNote(annotation, annotation.Contents, null, null, null, annotation.ModifiedText, null, false, []);
        }

        List<PdfMarkupAnnotation> replies = [];
        if (annotation.Page is { } page)
        {
            foreach (PdfAnnotation other in page.Annotations)
            {
                if (other is PdfMarkupAnnotation { ReplyType: PdfReplyType.Reply, InReplyTo: { } parent } reply
                    && ReferenceEquals(parent.Dictionary, annotation.Dictionary))
                {
                    replies.Add(reply);
                }
            }
        }

        PdfPopupAnnotation? popup = markup.Popup;
        return new AnnotationNote(
            annotation,
            annotation.Contents,
            markup.RichText,
            markup.Title,
            markup.Subject,
            annotation.ModifiedText,
            popup?.Rect,
            popup?.IsOpen ?? false,
            replies);
    }

    // ---- Form fields ----

    /// <summary>Sets the focused text field's value and redraws its widgets.</summary>
    /// <param name="value">The text, or <see langword="null"/> to clear it.</param>
    /// <returns>Whether a writable text field has focus (nothing changes otherwise).</returns>
    /// <remarks>ISO 32000-2 §12.7.5.3, through <see cref="PdfTextField.SetValue"/> (which regenerates the appearances).</remarks>
    public bool SetFieldText(string? value) => Focused is { } focused && SetFieldText(focused, value);

    /// <summary>Sets a text field's value through one of its widgets, focused or not, and redraws its widgets.</summary>
    /// <param name="target">A widget of the field, on a loaded page.</param>
    /// <param name="value">The text, or <see langword="null"/> to clear it.</param>
    /// <returns>Whether the widget belongs to a writable text field (nothing changes otherwise).</returns>
    /// <remarks>ISO 32000-2 §12.7.5.3, through <see cref="PdfTextField.SetValue"/>; spec #33 viewer capability 12.</remarks>
    public bool SetFieldText(AnnotationTarget target, string? value) => SetFieldText(target, value, recalculate: false);

    /// <summary>Sets a text field's value as <see cref="SetFieldText(AnnotationTarget, string?)"/> does, then recalculates the form when asked, in one undo step.</summary>
    internal bool SetFieldText(AnnotationTarget target, string? value, bool recalculate)
    {
        if (FieldOf(target) is not PdfTextField { IsReadOnly: false } field)
        {
            return false;
        }

        EditField(field, () => field.SetValue(value), recalculate);
        return true;
    }

    /// <summary>Sets the focused choice field's value (an option's export value or text; any text in an editable combo box).</summary>
    /// <param name="value">The value, or <see langword="null"/> to select nothing.</param>
    /// <returns>Whether a writable choice field has focus.</returns>
    /// <remarks>ISO 32000-2 §12.7.5.4, through <see cref="PdfChoiceField.SetValue"/>.</remarks>
    public bool SetFieldChoice(string? value) => Focused is { } focused && SetFieldChoice(focused, value);

    /// <summary>Sets a choice field's value through one of its widgets, focused or not.</summary>
    /// <param name="target">A widget of the field, on a loaded page.</param>
    /// <param name="value">An option's export value or text, any text in an editable combo box, or <see langword="null"/> to select nothing.</param>
    /// <returns>Whether the widget belongs to a writable choice field.</returns>
    /// <remarks>ISO 32000-2 §12.7.5.4, through <see cref="PdfChoiceField.SetValue"/>; spec #33 viewer capability 12.</remarks>
    public bool SetFieldChoice(AnnotationTarget target, string? value) => SetFieldChoice(target, value, recalculate: false);

    /// <summary>Sets a choice field's value as <see cref="SetFieldChoice(AnnotationTarget, string?)"/> does, then recalculates the form when asked, in one undo step.</summary>
    internal bool SetFieldChoice(AnnotationTarget target, string? value, bool recalculate)
    {
        if (FieldOf(target) is not PdfChoiceField { IsReadOnly: false } field)
        {
            return false;
        }

        EditField(field, () => field.SetValue(value), recalculate);
        return true;
    }

    /// <summary>Selects options of the focused choice field by index (several in a multi-select list box).</summary>
    /// <param name="indices">The option indices.</param>
    /// <returns>Whether a writable choice field has focus.</returns>
    /// <remarks>ISO 32000-2 §12.7.5.4, through <see cref="PdfChoiceField.SetSelectedIndices"/>.</remarks>
    public bool SetFieldSelection(IEnumerable<int> indices) => Focused is { } focused ? SetFieldSelection(focused, indices) : ThrowIfNull(indices);

    /// <summary>Selects options of a choice field by index through one of its widgets, focused or not.</summary>
    /// <param name="target">A widget of the field, on a loaded page.</param>
    /// <param name="indices">The option indices (several in a multi-select list box).</param>
    /// <returns>Whether the widget belongs to a writable choice field.</returns>
    /// <remarks>ISO 32000-2 §12.7.5.4, through <see cref="PdfChoiceField.SetSelectedIndices"/>; spec #33 viewer capability 12.</remarks>
    public bool SetFieldSelection(AnnotationTarget target, IEnumerable<int> indices) => SetFieldSelection(target, indices, recalculate: false);

    /// <summary>Selects options as <see cref="SetFieldSelection(AnnotationTarget, IEnumerable{int})"/> does, then recalculates the form when asked, in one undo step.</summary>
    internal bool SetFieldSelection(AnnotationTarget target, IEnumerable<int> indices, bool recalculate)
    {
        ArgumentNullException.ThrowIfNull(indices);
        if (FieldOf(target) is not PdfChoiceField { IsReadOnly: false } field)
        {
            return false;
        }

        EditField(field, () => field.SetSelectedIndices(indices), recalculate);
        return true;
    }

    /// <summary>
    /// Edits one field through the form API in one undo step; with <paramref name="recalculate"/>, then runs
    /// <see cref="PdfAcroForm.Recalculate"/> in the same step and redraws every field it calculated or formatted.
    /// </summary>
    private void EditField(PdfTerminalField field, Action edit, bool recalculate)
    {
        PdfTerminalField[] captured = recalculate ? [field, .. RecalculatedFields(field.Form, field)] : [field];
        PdfFormCalculation? calculation = null;
        using (Session.BeginEdit())
        {
            CosSnapshot? before = CaptureFields(captured);
            edit();
            if (recalculate)
            {
                calculation = field.Form.Recalculate();
            }

            RecordFields(Session.Text(FieldEditName), before, captured, mergeKey: field.Dictionary);
        }

        InvalidateField(field);
        if (calculation is not null)
        {
            foreach (PdfField changed in calculation.Calculated.Concat(calculation.Formatted).Distinct())
            {
                if (changed is PdfTerminalField terminal && !ReferenceEquals(terminal, field))
                {
                    InvalidateField(terminal);
                }
            }
        }
    }

    /// <summary>The fields a recalculation may write: those in the calculation order and the text fields with a format action.</summary>
    private static IEnumerable<PdfTerminalField> RecalculatedFields(PdfAcroForm form, PdfTerminalField edited)
    {
        var seen = new HashSet<PdfTerminalField>(ReferenceEqualityComparer.Instance) { edited };
        foreach (PdfField field in form.CalculationOrder)
        {
            if (field is PdfTerminalField terminal && seen.Add(terminal))
            {
                yield return terminal;
            }
        }

        foreach (PdfTerminalField field in form.TerminalFields)
        {
            if (field is PdfTextField { AdditionalActions.Format: not null } && seen.Add(field))
            {
                yield return field;
            }
        }
    }

    /// <summary>Toggles the focused check box, or turns on the focused radio button (Space).</summary>
    /// <returns>Whether a writable check box or radio button has focus.</returns>
    /// <remarks>ISO 32000-2 §12.7.5.2.3 and §12.7.5.2.4.</remarks>
    public bool ToggleField()
    {
        if (Focused is not { } focused || Get(focused).Annotation is not PdfWidgetAnnotation { Field: PdfToggleButtonField { IsReadOnly: false } field } widget)
        {
            return false;
        }

        Toggle(field, widget);
        return true;
    }

    /// <summary>
    /// Resets fields to their default values (<c>DV</c>) through the form API and redraws their widgets: a text field gets its default
    /// text, a choice field its default options, a check box or radio button its default state (off without one). Read-only fields
    /// are reset too: the flag restricts the user, and a reset-form action is the document's own.
    /// </summary>
    /// <param name="fields">The fields, such as a reset-form action's <see cref="PdfResetFormAction.SelectFields"/>.</param>
    /// <returns>How many fields changed value.</returns>
    /// <remarks>ISO 32000-2 §12.7.6.3 (reset-form action), §12.7.4.1 (Table 226, <c>DV</c>); spec #33 viewer capability 12.</remarks>
    public int ResetFields(IEnumerable<PdfTerminalField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        PdfTerminalField[] all = [.. fields];
        var changed = new List<PdfTerminalField>();
        using (Session.BeginEdit())
        {
            CosSnapshot? before = CaptureFields(all);
            foreach (PdfTerminalField field in all)
            {
                if (Reset(field))
                {
                    changed.Add(field);
                }
            }

            if (changed.Count > 0)
            {
                RecordFields(Session.Text("history.resetForm"), before, all, mergeKey: null);
            }
        }

        foreach (PdfTerminalField field in changed)
        {
            InvalidateField(field);
        }

        return changed.Count;
    }

    // ---- Annotation editing ----

    /// <summary>
    /// Adds an annotation to a loaded page through the annotation API (for example
    /// <c>layer.Add(0, page =&gt; page.AddSquareAnnotation(rect, options))</c>), redraws its area and selects it.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="create">Creates the annotation on the page it is given.</param>
    /// <returns>The new annotation, or <see langword="null"/> when it does not take part (a popup, or hidden).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page is not loaded.</exception>
    /// <remarks>ISO 32000-2 §12.5; spec #33 viewer capability 6.</remarks>
    public AnnotationTarget? Add(int pageIndex, Func<PdfPage, PdfAnnotation> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        PdfPage page = PageOf(pageIndex);
        PdfAnnotation annotation;
        using (Session.BeginEdit())
        {
            CosSnapshot? before = CapturePage(page);
            annotation = create(page);
            RecordPage(Session.Text("history.addAnnotation"), before, page, AreaOf(annotation, annotation.Rect), annotation.Dictionary);
        }

        Reload(pageIndex, page);
        InvalidateAnnotation(pageIndex, annotation, annotation.Rect);
        AnnotationTarget? added = Find(pageIndex, annotation.Dictionary);
        Select(added);
        return added;
    }

    /// <summary>Moves an annotation (not a widget or a locked one) and redraws where it was and where it is.</summary>
    /// <param name="target">The annotation.</param>
    /// <param name="dx">The horizontal distance in default user space.</param>
    /// <param name="dy">The vertical distance in default user space.</param>
    /// <returns>Whether it moved.</returns>
    /// <remarks>ISO 32000-2 §12.5.2, through <see cref="PdfAnnotation.Move"/> (the appearance is kept).</remarks>
    public bool Move(AnnotationTarget target, double dx, double dy) =>
        Edit(target, annotation => annotation.Move(dx, dy), regenerateAppearance: false, Session.Text("history.moveAnnotation"));

    /// <summary>
    /// Edits an annotation (not a widget or a locked one) through its setters and redraws it; the appearance is regenerated after a
    /// visual edit (colour, border width, interior colour) unless <paramref name="regenerateAppearance"/> is <see langword="false"/>.
    /// </summary>
    /// <param name="target">The annotation.</param>
    /// <param name="edit">The edit.</param>
    /// <param name="regenerateAppearance">Whether to call <see cref="PdfAnnotation.RegenerateAppearance"/> afterwards.</param>
    /// <returns>Whether the annotation could be edited.</returns>
    /// <remarks>ISO 32000-2 §12.5.2 and §12.5.5.</remarks>
    public bool Edit(AnnotationTarget target, Action<PdfAnnotation> edit, bool regenerateAppearance = true) =>
        Edit(target, edit, regenerateAppearance, Session.Text("history.editAnnotation"));

    private bool Edit(AnnotationTarget target, Action<PdfAnnotation> edit, bool regenerateAppearance, string stepName)
    {
        ArgumentNullException.ThrowIfNull(edit);
        Entry entry = Get(target);
        if (!CanEdit(entry))
        {
            return false;
        }

        PdfAnnotation annotation = entry.Annotation;
        PdfRectangle before = entry.Rect;
        PdfPage page = PageOf(target.PageIndex);
        using (Session.BeginEdit())
        {
            CosSnapshot? state = CapturePage(page);
            edit(annotation);
            if (regenerateAppearance)
            {
                // A measurement whose vertices moved is measured again and its caption rewritten before it is drawn (#667).
                Measurement.Refresh(annotation);
                annotation.RegenerateAppearance();
            }

            RecordPage(stepName, state, page, AreaOf(annotation, Union(before, annotation.Rect)));
        }

        Reload(target.PageIndex, PageOf(target.PageIndex));
        PdfRectangle after = annotation.Rect;
        InvalidateAnnotation(target.PageIndex, annotation, Union(before, after));
        return true;
    }

    /// <summary>Removes an annotation (not a widget or a locked one), with its popup and replies, and redraws the page's annotations.</summary>
    /// <param name="target">The annotation.</param>
    /// <returns>Whether it was removed.</returns>
    /// <remarks>ISO 32000-2 §12.5, through <see cref="PdfPage.RemoveAnnotation"/>.</remarks>
    public bool Remove(AnnotationTarget target)
    {
        Entry entry = Get(target);
        if (!CanEdit(entry))
        {
            return false;
        }

        PdfPage page = PageOf(target.PageIndex);
        using (Session.BeginEdit())
        {
            CosSnapshot? before = CapturePage(page);
            page.RemoveAnnotation(entry.Annotation);
            RecordPage(Session.Text("history.deleteAnnotation"), before, page, area: null);
        }

        Reload(target.PageIndex, page);
        Invalidate(new PageInvalidatedEventArgs(target.PageIndex, null, DisplayLayers.Annotations));
        return true;
    }

    /// <summary>
    /// Changes a loaded page's comments (replies, states, their text) through <paramref name="change"/>, recorded in <see cref="History"/>
    /// as one step named <paramref name="stepName"/>; re-reads the page and redraws <paramref name="area"/>. Returns what the change
    /// returns: an annotation it added, or <see langword="null"/>.
    /// </summary>
    internal PdfAnnotation? EditComments(int pageIndex, string stepName, PdfRectangle? area, Func<PdfPage, PdfAnnotation?> change)
    {
        PdfPage page = PageOf(pageIndex);
        PdfAnnotation? added;
        using (Session.BeginEdit())
        {
            CosSnapshot? before = CapturePage(page);
            added = change(page);
            RecordPage(stepName, before, page, area, added is null ? [] : [added.Dictionary]);
        }

        Reload(pageIndex, page);
        Invalidate(new PageInvalidatedEventArgs(pageIndex, area, DisplayLayers.Annotations));
        return added;
    }

    // ---- Internals ----

    private static bool CanEdit(in Entry entry) =>
        entry.Role != AnnotationRole.Field && (entry.Annotation.Flags & PdfAnnotationFlags.Locked) == 0;

    private static (AccessibleRole Role, string? Value, AccessibleStates States) Describe(PdfAnnotation annotation)
    {
        if (annotation is PdfLinkAnnotation)
        {
            return (AccessibleRole.Link, null, AccessibleStates.None);
        }

        if (annotation is not PdfWidgetAnnotation widget)
        {
            return (AccessibleRole.Annotation, annotation.Contents, AccessibleStates.None);
        }

        PdfTerminalField? field = widget.Field;
        AccessibleStates states = (field is { IsReadOnly: true } ? AccessibleStates.ReadOnly : AccessibleStates.None)
            | (field is { IsRequired: true } ? AccessibleStates.Required : AccessibleStates.None);
        switch (field)
        {
            case PdfTextField text:
                return (AccessibleRole.TextBox, text.Value, states);
            case PdfToggleButtonField toggle:
                bool on = toggle.SelectedWidgets.Any(w => ReferenceEquals(w.Dictionary, widget.Dictionary));
                AccessibleRole role = toggle is PdfRadioButtonField ? AccessibleRole.RadioButton : AccessibleRole.CheckBox;
                return (role, null, states | (on ? AccessibleStates.Checked : AccessibleStates.None));
            case PdfChoiceField choice:
                IReadOnlyList<PdfChoiceOption> options = choice.Options;
                string value = string.Join(", ", choice.SelectedIndices.Where(i => i < options.Count).Select(i => options[i].DisplayText));
                return (choice is PdfComboBoxField ? AccessibleRole.ComboBox : AccessibleRole.ListBox, value, states);
            default:
                return (AccessibleRole.Button, null, states);
        }
    }

    private static PdfRectangle Union(PdfRectangle a, PdfRectangle b) =>
        new(Math.Min(a.Left, b.Left), Math.Min(a.Bottom, b.Bottom), Math.Max(a.Right, b.Right), Math.Max(a.Top, b.Top));

    private void RaiseActions(PdfAnnotation annotation, PdfAction action) =>
        RaiseActions(annotation, [.. action.EnumerateActionTree().Select(step => (step, step is PdfGoToAction goTo ? goTo.Destination : null))]);

    /// <summary>
    /// Raises <see cref="ActionRequested"/> for each step with its destination resolved. A remote document's named destination that no
    /// page load resolved (the page was modeled by a synchronous path, or an edit named another destination) is looked up through the
    /// session's asynchronous read first, and the steps are raised, in order, once it is known (issue #420).
    /// </summary>
    private void RaiseActions(PdfAnnotation annotation, (PdfAction? Action, PdfDestination? Destination)[] steps)
    {
        if (Session.IsRemote && steps.Any(step => step.Destination is PdfNamedDestination { IsRemote: false } named && !_namedDestinations.ContainsKey(named.Name)))
        {
            _ = RaiseActionsLaterAsync(annotation, steps);
            return;
        }

        foreach ((PdfAction? action, PdfDestination? destination) in steps)
        {
            ActionRequested?.Invoke(this, new ViewerActionEventArgs(annotation, action, Resolve(destination)));
        }
    }

    private async Task RaiseActionsLaterAsync(PdfAnnotation annotation, (PdfAction? Action, PdfDestination? Destination)[] steps)
    {
        try
        {
            await Session.ReadAsync(
                _ =>
                {
                    foreach ((PdfAction? Action, PdfDestination? Destination) step in steps)
                    {
                        ResolveNamedDestination(step.Destination);
                    }

                    return true;
                },
                CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The session closed before the name was found: there is nothing left to navigate.
            return;
        }

        foreach ((PdfAction? action, PdfDestination? destination) in steps)
        {
            ActionRequested?.Invoke(this, new ViewerActionEventArgs(annotation, action, Resolve(destination)));
        }
    }

    private PdfExplicitDestination? Resolve(PdfDestination? destination) => destination switch
    {
        PdfExplicitDestination { IsRemote: false } explicitDestination => explicitDestination,
        PdfNamedDestination { IsRemote: false } named when _namedDestinations.TryGetValue(named.Name, out PdfExplicitDestination? resolved) => resolved,
        PdfNamedDestination named => named.Resolve(),
        _ => null,
    };

    /// <summary>Resolves the named destinations of a page's links and go-to actions into the layer's cache (inside a read).</summary>
    private void ResolveNamedDestinations(Entry[] entries)
    {
        foreach (Entry entry in entries)
        {
            PdfAction? action = entry.Annotation switch
            {
                PdfLinkAnnotation link => link.Action,
                PdfWidgetAnnotation widget => widget.Action,
                _ => null,
            };
            if (action is not null)
            {
                foreach (PdfAction step in action.EnumerateActionTree())
                {
                    ResolveNamedDestination((step as PdfGoToAction)?.Destination);
                }
            }
            else if (entry.Annotation is PdfLinkAnnotation link)
            {
                ResolveNamedDestination(link.Destination);
            }
        }
    }

    private void ResolveNamedDestination(PdfDestination? destination)
    {
        if (destination is PdfNamedDestination { IsRemote: false } named && !_namedDestinations.ContainsKey(named.Name))
        {
            PdfExplicitDestination? resolved = named.Resolve();

            // The page index comes from the hints without I/O (issue #417); asking for it here keeps any read off the UI thread.
            _ = resolved?.PageIndex;
            _namedDestinations.TryAdd(named.Name, resolved);
        }
    }

    private static bool ThrowIfNull(IEnumerable<int> indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        return false;
    }

    private PdfTerminalField? FieldOf(AnnotationTarget target) => Get(target).Annotation is PdfWidgetAnnotation widget ? widget.Field : null;

    /// <summary>Sets one field to its default value when it has another; whether it changed.</summary>
    private static bool Reset(PdfTerminalField field)
    {
        switch (field)
        {
            case PdfTextField text when text.Value != text.DefaultValue:
                text.SetValue(text.DefaultValue);
                return true;
            case PdfChoiceField choice when !choice.Values.SequenceEqual(choice.DefaultValues):
                IReadOnlyList<PdfChoiceOption> options = choice.Options;
                int[] indices = [.. choice.DefaultValues.Select(v => IndexOf(options, v)).Where(i => i >= 0).Distinct().Order()];
                if (indices.Length == 0 && choice.DefaultValues is [var typed, ..])
                {
                    choice.SetValue(typed);
                }
                else
                {
                    choice.SetSelectedIndices(indices);
                }

                return true;
            case PdfToggleButtonField toggle when !toggle.Value.Equals(toggle.DefaultValue ?? new CosName("Off")):
                toggle.SetValue(toggle.DefaultValue ?? new CosName("Off"));
                return true;
            default:
                return false;
        }

        static int IndexOf(IReadOnlyList<PdfChoiceOption> options, string value)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].ExportValue == value)
                {
                    return i;
                }
            }

            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].DisplayText == value)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    private void Toggle(PdfToggleButtonField field, PdfWidgetAnnotation widget)
    {
        using (Session.BeginEdit())
        {
            CosSnapshot? before = CaptureFields(field);
            if (field is PdfCheckBoxField checkBox && checkBox.IsChecked)
            {
                checkBox.SetChecked(false);
            }
            else
            {
                field.Select(widget);
            }

            RecordFields(Session.Text("history.toggleField"), before, [field], mergeKey: null);
        }

        InvalidateField(field);
    }

    private void InvalidateField(PdfTerminalField field)
    {
        foreach (PdfWidgetAnnotation widget in field.Widgets)
        {
            if (widget.Page is { } page && Session.Document.Pages.IndexOf(page) is int index and >= 0)
            {
                InvalidateAnnotation(index, widget, widget.Rect, DisplayLayers.FormFields);
            }
        }
    }

    private void InvalidateAnnotation(int pageIndex, PdfAnnotation annotation, PdfRectangle area, DisplayLayers layers = DisplayLayers.Annotations) =>
        Invalidate(new PageInvalidatedEventArgs(pageIndex, AreaOf(annotation, area), layers));

    // NoZoom and NoRotate appearances leave their rectangle (ISO 32000-2 §12.5.3): the whole page's layer redraws.
    private static PdfRectangle? AreaOf(PdfAnnotation annotation, PdfRectangle area) =>
        (annotation.Flags & (PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate)) != 0 || annotation.Kind == PdfAnnotationKind.Text ? null : area;

    // ---- History ----

    private const string FieldEditName = "history.editField";

    private bool Records => _history is { IsRestoring: false };

    private CosSnapshot? CapturePage(PdfPage page) => Records ? StateEditStep.CapturePage(Session.Document, page) : null;

    private CosSnapshot? CaptureFields(params PdfTerminalField[] fields) => Records ? StateEditStep.CaptureFields(Session.Document, fields) : null;

    private void RecordPage(string name, CosSnapshot? before, PdfPage page, PdfRectangle? area, params CosDictionary[] added)
    {
        if (before is not null && _history is { } history)
        {
            CosSnapshot after = StateEditStep.CapturePage(Session.Document, page, added);
            history.Record(new StateEditStep(name, before, after, [new StepArea(page, area, DisplayLayers.Annotations, Required: true)]));
        }
    }

    private void RecordFields(string name, CosSnapshot? before, PdfTerminalField[] fields, object? mergeKey)
    {
        if (before is null || _history is not { } history)
        {
            return;
        }

        var areas = new List<StepArea>();
        foreach (PdfTerminalField field in fields)
        {
            foreach (PdfWidgetAnnotation widget in field.Widgets)
            {
                if (widget.Page is { } page)
                {
                    areas.Add(new StepArea(page, AreaOf(widget, widget.Rect), DisplayLayers.FormFields, Required: false));
                }
            }
        }

        history.Record(new StateEditStep(name, before, StateEditStep.CaptureFields(Session.Document, fields), areas, mergeKey));
    }

    private void OnHistoryRestoring() => HistoryRestoring?.Invoke();

    private void OnHistoryRestored(IReadOnlyList<PageInvalidation> invalidations)
    {
        var reloaded = new HashSet<int>();
        foreach (PageInvalidation invalidation in invalidations)
        {
            if (reloaded.Add(invalidation.PageIndex))
            {
                ReloadPage(invalidation.PageIndex);
            }
        }

        foreach (PageInvalidation invalidation in invalidations)
        {
            if ((uint)invalidation.PageIndex < (uint)_pages.Length)
            {
                Invalidate(new PageInvalidatedEventArgs(invalidation.PageIndex, invalidation.Area, invalidation.Layers));
            }
        }

        HistoryRestored?.Invoke();
    }

    /// <summary>Re-reads a loaded page's annotation list after an undo or redo changed it (the targets' indexes may shift).</summary>
    /// <summary>Redraws layers of a page (a whole page when <paramref name="area"/> is null), as an edit does: a redaction preview or an apply (#653).</summary>
    internal void InvalidatePage(int pageIndex, PdfRectangle? area, DisplayLayers layers) =>
        Invalidate(new PageInvalidatedEventArgs(pageIndex, area, layers));

    internal void ReloadPage(int pageIndex)
    {
        if ((uint)pageIndex < (uint)_pages.Length && _pages[pageIndex] is not null)
        {
            Reload(pageIndex, Session.Document.Pages[pageIndex]);
        }
    }

    private void Invalidate(PageInvalidatedEventArgs invalidation)
    {
        if (_scheduler is not null)
        {
            if (invalidation.Area is { } area)
            {
                _scheduler.Invalidate(invalidation.PageIndex, area, invalidation.Layers);
            }
            else
            {
                _scheduler.Invalidate(invalidation.PageIndex, invalidation.Layers);
            }
        }

        Invalidated?.Invoke(this, invalidation);
        Accessibility?.InvalidatePage(invalidation.PageIndex);
    }

    private bool MoveFocus(bool forward)
    {
        int pageIndex = Focused?.PageIndex ?? (forward ? -1 : _pages.Length);
        int position = -1;
        if (Focused is { } focused && _pages[focused.PageIndex] is { } current)
        {
            position = Array.IndexOf(current.Order, focused.Index);
            int next = position + (forward ? 1 : -1);
            if (next >= 0 && next < current.Order.Length)
            {
                Focus(new AnnotationTarget(focused.PageIndex, current.Order[next]));
                return true;
            }
        }

        for (int p = pageIndex + (forward ? 1 : -1); p >= 0 && p < _pages.Length; p += forward ? 1 : -1)
        {
            if (_pages[p] is { Order.Length: > 0 } page)
            {
                Focus(new AnnotationTarget(p, page.Order[forward ? 0 : page.Order.Length - 1]));
                return true;
            }
        }

        Focus(null);
        return false;
    }

    private PdfPage PageOf(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, _pages.Length);
        if (_pages[pageIndex] is null)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, "The page is not loaded (ReadPageAsync).");
        }

        return Session.Document.Pages[pageIndex];
    }

    // The session's layers changed (ISO 32000-2 §8.11.3.3): an annotation whose OC is now hidden stops taking part, one now shown joins.
    private void OnOptionalContentChanged(object? sender, EventArgs e)
    {
        for (int pageIndex = 0; pageIndex < _pages.Length; pageIndex++)
        {
            if (_pages[pageIndex] is not null)
            {
                Reload(pageIndex, Session.Document.Pages[pageIndex]);
                Accessibility?.InvalidatePage(pageIndex);
            }
        }
    }

    private void Reload(int pageIndex, PdfPage page)
    {
        AnnotationPage old = _pages[pageIndex]!;
        AnnotationPage model = AnnotationPage.Create(Session.Document, page, Session.OptionalContentState);
        _pages[pageIndex] = model;
        Hovered = Remap(Hovered);
        Selected = Remap(Selected);
        Focused = Remap(Focused);
        _pressed = null;
        Changed?.Invoke(this, EventArgs.Empty);

        AnnotationTarget? Remap(AnnotationTarget? target) =>
            target is { } t && t.PageIndex == pageIndex
                ? Find(pageIndex, old.Entries[t.Index].Annotation.Dictionary)
                : target;
    }

    private AnnotationTarget? Find(int pageIndex, CosDictionary dictionary)
    {
        AnnotationPage page = _pages[pageIndex]!;
        for (int i = 0; i < page.Count; i++)
        {
            if (ReferenceEquals(page.Entries[i].Annotation.Dictionary, dictionary))
            {
                return new AnnotationTarget(pageIndex, i);
            }
        }

        return null;
    }

    private Entry Get(AnnotationTarget target)
    {
        if (!TryGet(target, out Entry entry))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The annotation is not on a loaded page.");
        }

        return entry;
    }

    /// <summary>Gets the annotation of a target when its page is loaded and the target is in range (the form designer, #678).</summary>
    internal bool TryGetAnnotation(AnnotationTarget target, [NotNullWhen(true)] out PdfAnnotation? annotation)
    {
        annotation = TryGet(target, out Entry entry) ? entry.Annotation : null;
        return annotation is not null;
    }

    private bool TryGet(AnnotationTarget target, out Entry entry)
    {
        if ((uint)target.PageIndex < (uint)_pages.Length && _pages[target.PageIndex] is { } page && (uint)target.Index < (uint)page.Count)
        {
            entry = page.Entries[target.Index];
            return true;
        }

        entry = default;
        return false;
    }

    /// <summary>One annotation of a page model: its view, rectangle, role, and activation quadrilaterals for a link.</summary>
    private readonly record struct Entry(PdfAnnotation Annotation, PdfRectangle Rect, AnnotationRole Role, int QuadStart, int QuadCount, int AnnotsIndex);

    /// <summary>A page's annotations in drawing order, their link quadrilaterals and their tab order.</summary>
    private sealed class AnnotationPage(Entry[] entries, PdfQuadrilateral[] quads, int[] order)
    {
        public Entry[] Entries { get; } = entries;

        public int Count => Entries.Length;

        public int[] Order { get; } = order;

        public static AnnotationPage Create(PdfDocument document, PdfPage page, PdfOptionalContentState? state)
        {
            IReadOnlyList<PdfAnnotation> annotations = page.Annotations;
            state ??= document.OptionalContent?.GetDefaultStates();
            var entries = new List<Entry>(annotations.Count);
            var quads = new List<PdfQuadrilateral>();

            // Drawing order (as the annotation layers draw): the other annotations, then the widgets, each in Annots order.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < annotations.Count; i++)
                {
                    PdfAnnotation annotation = annotations[i];
                    if ((annotation.Kind == PdfAnnotationKind.Widget) != (pass == 1) || !Shown(annotation, state))
                    {
                        continue;
                    }

                    int quadStart = quads.Count;
                    if (annotation is PdfLinkAnnotation link)
                    {
                        quads.AddRange(link.ActivationRegion);
                    }

                    AnnotationRole role = annotation.Kind switch
                    {
                        PdfAnnotationKind.Link => AnnotationRole.Link,
                        PdfAnnotationKind.Widget => AnnotationRole.Field,
                        _ => AnnotationRole.Annotation,
                    };
                    entries.Add(new Entry(annotation, annotation.Rect, role, quadStart, quads.Count - quadStart, i));
                }
            }

            Entry[] array = [.. entries];
            return new AnnotationPage(array, [.. quads], TabOrder(document, page, array));
        }

        /// <summary>The topmost annotation containing the point, or -1.</summary>
        public int HitTest(double x, double y)
        {
            Entry[] entries = Entries;
            for (int i = entries.Length - 1; i >= 0; i--)
            {
                ref readonly Entry entry = ref entries[i];
                if (entry.QuadCount > 0)
                {
                    for (int q = entry.QuadStart; q < entry.QuadStart + entry.QuadCount; q++)
                    {
                        if (Contains(quads[q], x, y))
                        {
                            return i;
                        }
                    }
                }
                else if (x >= entry.Rect.Left && x <= entry.Rect.Right && y >= entry.Rect.Bottom && y <= entry.Rect.Top
                    && entry.Rect.Width > 0 && entry.Rect.Height > 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool Shown(PdfAnnotation annotation, PdfOptionalContentState? state)
        {
            PdfAnnotationFlags flags = annotation.Flags;
            return annotation.Kind != PdfAnnotationKind.Popup
                && (flags & (PdfAnnotationFlags.Hidden | PdfAnnotationFlags.NoView)) == 0
                && !((flags & PdfAnnotationFlags.Invisible) != 0 && annotation.Kind == PdfAnnotationKind.Unknown)
                && (state is null || annotation.IsVisible(state));
        }

        // Any corner order: the quadrilateral is the convex hull of its points, the union of the four triangles they make.
        private static bool Contains(in PdfQuadrilateral quad, double x, double y) =>
            InTriangle(quad.Point1, quad.Point2, quad.Point3, x, y)
            || InTriangle(quad.Point1, quad.Point2, quad.Point4, x, y)
            || InTriangle(quad.Point1, quad.Point3, quad.Point4, x, y)
            || InTriangle(quad.Point2, quad.Point3, quad.Point4, x, y);

        private static bool InTriangle(PathPoint a, PathPoint b, PathPoint c, double x, double y)
        {
            double d1 = Cross(a, b, x, y);
            double d2 = Cross(b, c, x, y);
            double d3 = Cross(c, a, x, y);
            bool negative = d1 < 0 || d2 < 0 || d3 < 0;
            bool positive = d1 > 0 || d2 > 0 || d3 > 0;
            return !(negative && positive) && (d1 != 0 || d2 != 0 || d3 != 0 || (x == a.X && y == a.Y));

            static double Cross(PathPoint p, PathPoint q, double x, double y) => ((q.X - p.X) * (y - p.Y)) - ((q.Y - p.Y) * (x - p.X));
        }

        private static int[] TabOrder(PdfDocument document, PdfPage page, Entry[] entries)
        {
            int[] order = new int[entries.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            CosObject tabs = document.Resolve(page.Dictionary.GetValueOrDefault(TabsKey));
            Comparison<int> comparison = RowOrder.Equals(tabs)
                ? (a, b) => entries[b].Rect.Top.CompareTo(entries[a].Rect.Top) is int byTop and not 0 ? byTop : entries[a].Rect.Left.CompareTo(entries[b].Rect.Left) is int byLeft and not 0 ? byLeft : entries[a].AnnotsIndex.CompareTo(entries[b].AnnotsIndex)
                : ColumnOrder.Equals(tabs)
                    ? (a, b) => entries[a].Rect.Left.CompareTo(entries[b].Rect.Left) is int byLeft and not 0 ? byLeft : entries[b].Rect.Top.CompareTo(entries[a].Rect.Top) is int byTop and not 0 ? byTop : entries[a].AnnotsIndex.CompareTo(entries[b].AnnotsIndex)
                    : (a, b) => entries[a].AnnotsIndex.CompareTo(entries[b].AnnotsIndex);
            Array.Sort(order, comparison);
            return order;
        }
    }
}
