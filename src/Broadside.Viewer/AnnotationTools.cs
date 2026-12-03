using System.Buffers;
using Broadside.Annotations;
using Broadside.Graphics;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>
/// The interactive annotation tools of a view, independent of any UI framework: a pen, a highlighter, lines, arrows, rectangles,
/// ellipses, polygons and polylines drawn with the pointer, text markups over the selection, notes, free text and stamps placed with a
/// tap, and an eraser. It sits between the shell's pointer routing and the <see cref="AnnotationLayer"/>: while <see cref="Active"/>
/// is not <see cref="AnnotationToolKind.None"/>, the shell sends <see cref="PointerDown"/>, <see cref="PointerMove"/> and
/// <see cref="PointerUp"/> here before the annotation layer, the text selection and the input model, draws <see cref="Preview"/> as
/// an overlay when <see cref="PreviewChanged"/> fires, and leaves the committed annotation to the layer's overlay tiles.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.5.6.4 (text), §12.5.6.6 (free text), §12.5.6.7 (line), §12.5.6.8 (square and circle), §12.5.6.9 (polygon and
/// polyline), §12.5.6.10 (text markup), §12.5.6.12 (rubber stamp) and §12.5.6.13 (ink): every subtype exists in PDF 1.3 or earlier
/// (no version above PDF 1.3 is needed). Every edit goes through the layer's <see cref="AnnotationLayer.Add"/>, <see cref="AnnotationLayer.Edit(AnnotationTarget, Action{PdfAnnotation}, bool)"/>
/// and <see cref="AnnotationLayer.Remove"/>, so it is recorded in the layer's <see cref="AnnotationLayer.History"/>: ink strokes drawn
/// within 1.5 s of each other on one page join one ink annotation and undo as one step, and a drag of the eraser undoes as one step.
/// </para>
/// <para>
/// Points are in default user space of their page (from <see cref="PageLayout.TryGetPageAt"/>, or, during a gesture,
/// <see cref="PageLayout.ViewportToPage"/> on <see cref="GesturePage"/>, which handles the page's rotation); a point that leaves the
/// page is clamped to its crop box. Like the layer, the tools are single-threaded: call them from the shell's UI thread.
/// <see cref="PointerMove"/> allocates nothing.
/// </para>
/// </remarks>
public sealed partial class AnnotationTools
{
    /// <summary>How long after one ink stroke another on the same page joins the same ink annotation.</summary>
    public static readonly TimeSpan InkJoinWindow = TimeSpan.FromSeconds(1.5);

    private const string DrawInk = "history.drawInk";
    private const int EllipseSegments = 48;
    private const double Cos30 = 0.8660254037844386;
    private const double Sin30 = 0.5;
    private static readonly TimeSpan DoubleTapWindow = TimeSpan.FromSeconds(0.5);
    private static readonly CosName InkListKey = new("InkList");
    private static readonly CosName LineEndingsKey = new("LE");
    private static readonly CosName None = new("None");
    private static readonly CosName PermsKey = new("Perms");
    private static readonly CosName DocMdpKey = new("DocMDP");
    private static readonly CosName ReferenceKey = new("Reference");
    private static readonly CosName TransformMethodKey = new("TransformMethod");
    private static readonly CosName TransformParamsKey = new("TransformParams");
    private static readonly CosName PermissionKey = new("P");

    private readonly AnnotationLayer _layer;
    private readonly TextSelection _selection;
    private readonly Dictionary<AnnotationToolKind, AnnotationToolStyle> _styles = [];
    private readonly AnnotationToolPreview _preview = new();
    private readonly AnnotationToolPreviewEventArgs _previewArgs;
    private readonly AnnotationToolPreviewEventArgs _noPreviewArgs = new(null);
    private readonly PathPoint[] _shape = new PathPoint[EllipseSegments];
    private AnnotationToolKind _active;
    private double _zoom = 1;
    private string _stampName = "Approved";

    // The gesture in progress.
    private Gesture _gesture;
    private AnnotationToolKind _kind;
    private bool _pressed;
    private int _page = -1;
    private PathPoint _anchor;
    private PathPoint _current;
    private PathPoint[] _points = [];
    private int _count;
    private bool _previewShown;
    private IDisposable? _eraseGroup;
    private long _lastTap;

    // The ink annotation the next stroke may join.
    private CosDictionary? _ink;
    private int _inkPage;
    private AnnotationToolKind _inkKind;
    private AnnotationToolStyle? _inkStyle;
    private IEditStep? _inkStep;
    private long _inkTime;

    /// <summary>Initializes a new instance of the <see cref="AnnotationTools"/> class.</summary>
    /// <param name="layer">The layer the tools add annotations to.</param>
    /// <param name="selection">The text selection the markup tools apply to.</param>
    /// <param name="history">
    /// The history to record in: set as the layer's <see cref="AnnotationLayer.History"/> when it has none; <see langword="null"/>
    /// uses the layer's own (or records nothing).
    /// </param>
    /// <exception cref="ArgumentException">The selection or the history is for another session, or the layer already records into another history.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.</remarks>
    public AnnotationTools(AnnotationLayer layer, TextSelection selection, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(selection);
        if (!ReferenceEquals(selection.Session, layer.Session))
        {
            throw new ArgumentException("The selection belongs to another session.", nameof(selection));
        }

        if (history is not null)
        {
            if (layer.History is null)
            {
                layer.History = history;
            }
            else if (!ReferenceEquals(layer.History, history))
            {
                throw new ArgumentException("The layer already records into another history.", nameof(history));
            }
        }

        _layer = layer;
        _selection = selection;
        _previewArgs = new AnnotationToolPreviewEventArgs(_preview);
        layer.HistoryRestoring += OnHistoryRestoring; // an undo or redo ends a free text edit in progress (#752)
    }

    private enum Gesture
    {
        None,
        Freehand,
        Shape,
        Vertices,
        Markup,
        Place,
        Erase,
    }

    /// <summary>Raised when the active tool, a style or a setting changes, or a tool could not add its annotation (<see cref="LastError"/>).</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when the gesture's preview changes or ends: draw <see cref="AnnotationToolPreviewEventArgs.Preview"/> over the frame.</summary>
    public event EventHandler<AnnotationToolPreviewEventArgs>? PreviewChanged;

    /// <summary>Gets the layer the tools add annotations to.</summary>
    internal AnnotationLayer Layer => _layer;

    /// <summary>Gets or sets the measurement tools that take over the line, polyline, polygon and rectangle gestures while they measure (#667).</summary>
    internal MeasureTools? Measuring { get; set; }

    /// <summary>Gets the names of the standard rubber stamps (Table 184), for a stamp picker.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.12, Table 184 (<c>Name</c>).</remarks>
    public static IReadOnlyList<string> StandardStampNames { get; } =
    [
        "Approved", "Experimental", "NotApproved", "AsIs", "Expired", "NotForPublicRelease", "Confidential", "Final", "Sold",
        "Departmental", "ForComment", "TopSecret", "Draft", "ForPublicRelease",
    ];

    /// <summary>
    /// Gets or sets the tool. Setting a text markup tool while text is selected applies it at once (<see cref="ApplyToSelection"/>);
    /// changing the tool abandons the gesture in progress.
    /// </summary>
    public AnnotationToolKind Active
    {
        get => _active;
        set
        {
            if (value == _active)
            {
                return;
            }

            PointerCancel();
            _ink = null;
            _active = value;
            LastError = null;
            Changed?.Invoke(this, EventArgs.Empty);
            if ((IsMarkup(value) || value == AnnotationToolKind.Redact) && !_selection.IsEmpty)
            {
                ApplyToSelection();
            }
        }
    }

    /// <summary>Gets or sets the style of the active tool; each tool remembers its own (<see cref="AnnotationToolStyle.GetDefault"/> until set).</summary>
    public AnnotationToolStyle Style
    {
        get => GetToolStyle(_active);
        set => SetToolStyle(_active, value);
    }

    /// <summary>
    /// Gets or sets whether a tool stays active after it made one annotation (default <see langword="false"/>: the view returns to
    /// <see cref="AnnotationToolKind.None"/>). The pen, the highlighter and the eraser always stay.
    /// </summary>
    public bool IsSticky { get; set; }

    /// <summary>
    /// Gets or sets whether an annotation's author (<c>T</c>) is the signed-in user's name (<see cref="Environment.UserName"/>) when the
    /// style names none. Off by default, for privacy: an app opts in.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172 (<c>T</c>).</remarks>
    public bool UserNameAsAuthor { get; set; }

    /// <summary>Gets or sets the name of the stamp a tap of <see cref="AnnotationToolKind.Stamp"/> places (default <c>Approved</c>; see <see cref="StandardStampNames"/>).</summary>
    /// <remarks>ISO 32000-2 §12.5.6.12, Table 184 (<c>Name</c>).</remarks>
    public string StampName
    {
        get => _stampName;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _stampName = value;
        }
    }

    /// <summary>
    /// Gets or sets the view's zoom (device pixels per default user space unit, <see cref="Viewport.Zoom"/>): an ink stroke is simplified
    /// to within half a pixel, and taps and the eraser reach a few pixels, at this zoom. The shell sets it before a gesture.
    /// </summary>
    public double Zoom
    {
        get => _zoom;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _zoom = double.IsFinite(value) ? value : 1;
        }
    }

    /// <summary>
    /// Gets or sets whether shapes are constrained: a rectangle to a square, an ellipse to a circle, a line or a polygon edge to a
    /// multiple of 45°. The shell sets it from the Shift key.
    /// </summary>
    public bool Constrain { get; set; }

    /// <summary>
    /// Gets whether the document forbids adding annotations: its permissions withhold <see cref="PdfPermissions.Annotate"/>, or a
    /// certification signature's DocMDP permissions are below 3. The tools then add nothing.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.2 (Table 22, bit 6) and §12.8.2.2 (Table 257, <c>P</c>).</remarks>
    public bool IsReadOnly => ForbidsAnnotations(_layer.Session.Document);

    /// <summary>
    /// Gets the redaction session the <see cref="AnnotationToolKind.Redact"/> tool marks through (#653): the one made over the layer
    /// last, or a new one in the default style. Set its <see cref="RedactionSession.Style"/> for the marks' overlay.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public RedactionSession Redaction => _layer.Redaction ?? new RedactionSession(_layer, _selection);

    /// <summary>Gets why the last annotation could not be added, or <see langword="null"/> after one was.</summary>
    public string? LastError { get; private set; }

    /// <summary>Gets the page of the gesture in progress, or <see langword="null"/>: the shell maps a drag that leaves it onto this page.</summary>
    public int? GesturePage => _gesture == Gesture.None ? null : _page;

    /// <summary>Gets the gesture being drawn, or <see langword="null"/>.</summary>
    public AnnotationToolPreview? Preview => _previewShown ? _preview : null;

    /// <summary>Gets the clock that times ink joins and double taps (tests replace it).</summary>
    internal TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>Gets the style of a tool.</summary>
    /// <param name="kind">The tool.</param>
    /// <returns>Its style.</returns>
    public AnnotationToolStyle GetToolStyle(AnnotationToolKind kind)
    {
        if (!_styles.TryGetValue(kind, out AnnotationToolStyle? style))
        {
            // Remembered, so a stroke's preview reads the same instance on every move.
            style = AnnotationToolStyle.GetDefault(kind);
            _styles[kind] = style;
        }

        return style;
    }

    /// <summary>Sets the style of a tool.</summary>
    /// <param name="kind">The tool.</param>
    /// <param name="style">Its style.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width or font size is negative or not finite, or the opacity is outside 0 to 1.</exception>
    public void SetToolStyle(AnnotationToolKind kind, AnnotationToolStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (!double.IsFinite(style.Width) || style.Width < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(style), style.Width, "The width is a non-negative number.");
        }

        if (!(style.Opacity is >= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(style), style.Opacity, "The opacity is between 0 and 1.");
        }

        if (!double.IsFinite(style.FontSize) || style.FontSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(style), style.FontSize, "The font size is a positive number.");
        }

        _styles[kind] = style;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Pointer ----

    /// <summary>A press: starts the active tool's gesture on the page.</summary>
    /// <param name="point">The point, in default user space of its page.</param>
    /// <param name="kind">The pointer.</param>
    /// <param name="pressure">The pen's pressure, 0 to 1 (not used yet: strokes have one width).</param>
    /// <param name="eraser">Whether the pen's eraser end or barrel button is down: the press erases whatever the tool.</param>
    /// <returns>Whether the press is the tools' (the shell then neither pans, selects text nor works the annotation layer).</returns>
    /// <remarks>ISO 32000-2 §12.5.6.</remarks>
    public bool PointerDown(in PagePoint point, PointerKind kind, double pressure = 0.5, bool eraser = false)
    {
        _ = kind;
        _ = pressure;
        AnnotationToolKind tool = eraser ? AnnotationToolKind.Eraser : _active;
        if (tool == AnnotationToolKind.None || !_layer.IsLoaded(point.PageIndex))
        {
            return false;
        }

        if (IsReadOnly)
        {
            Fail(_layer.Session.Text("annotations.error.forbidden"));
            return false;
        }

        if (_pressed)
        {
            PointerCancel();
        }

        // A press elsewhere ends the free text edit in progress, keeping what was typed; the free text tool on a free text edits it (#752).
        CommitEdit();
        if (tool == AnnotationToolKind.FreeText && _layer.HitTest(point) is { } existing && BeginEdit(existing))
        {
            return true;
        }

        PathPoint at = Snap(tool, point.PageIndex, Clamp(point.PageIndex, point.X, point.Y));
        if (_gesture == Gesture.Vertices && (tool != _kind || point.PageIndex != _page))
        {
            PointerCancel();
        }

        // A measurement takes the scale of the viewport its first point is in (ISO 32000-2 §12.9.1, #667).
        if (Measuring is { } measuring && measuring.Handles(tool) && (_gesture != Gesture.Vertices || _count == 0))
        {
            measuring.BeginGesture(point.PageIndex, at);
        }

        _kind = tool;
        _page = point.PageIndex;
        _anchor = _current = at;
        _pressed = true;
        switch (tool)
        {
            case AnnotationToolKind.Ink or AnnotationToolKind.Highlighter:
                _gesture = Gesture.Freehand;
                _count = 0;
                Append(at);
                ShowPreview(_points, _count, closed: false);
                break;
            case AnnotationToolKind.Line or AnnotationToolKind.Arrow or AnnotationToolKind.Rectangle or AnnotationToolKind.Ellipse
                or AnnotationToolKind.FreeText or AnnotationToolKind.Redact:
                _gesture = Gesture.Shape;
                break;
            case AnnotationToolKind.Polygon or AnnotationToolKind.PolyLine:
                if (_gesture != Gesture.Vertices)
                {
                    _gesture = Gesture.Vertices;
                    _count = 0;
                }

                _current = Constrained(at);
                break;
            case AnnotationToolKind.Highlight or AnnotationToolKind.Underline or AnnotationToolKind.StrikeOut or AnnotationToolKind.Squiggly:
                _gesture = Gesture.Markup;
                _selection.Begin(point);
                break;
            case AnnotationToolKind.Eraser:
                _gesture = Gesture.Erase;
                _eraseGroup = _layer.History?.BeginGroup(_layer.Session.Text("history.erase"));
                EraseAt(at);
                break;
            default:
                _gesture = Gesture.Place;
                break;
        }

        return true;
    }

    /// <summary>A move: extends the stroke, the rubber band, the polygon's next edge, the markup's selection or the eraser's path.</summary>
    /// <param name="point">The point, in default user space of <see cref="GesturePage"/> (another page's point is ignored).</param>
    /// <param name="pressure">The pen's pressure (not used yet).</param>
    /// <returns>Whether the move is the tools'.</returns>
    /// <remarks>Allocates nothing (an ink stroke grows a pooled buffer).</remarks>
    public bool PointerMove(in PagePoint point, double pressure = 0.5)
    {
        _ = pressure;
        if (_gesture == Gesture.None || (!_pressed && _gesture != Gesture.Vertices))
        {
            return false;
        }

        if (point.PageIndex != _page)
        {
            return true;
        }

        PathPoint at = Snap(_kind, point.PageIndex, Clamp(point.PageIndex, point.X, point.Y));
        switch (_gesture)
        {
            case Gesture.Freehand:
                PathPoint last = _points[_count - 1];
                if (Distance(last, at) * _zoom >= 0.25)
                {
                    Append(at);
                    ShowPreview(_points, _count, closed: false);
                }

                break;
            case Gesture.Shape:
                _current = Constrained(at);
                ShowShape();
                break;
            case Gesture.Vertices:
                _current = Constrained(at);
                if (_count > 0)
                {
                    ShowVertices();
                }

                break;
            case Gesture.Markup:
                _selection.Extend(point);
                break;
            case Gesture.Erase:
                EraseAt(at);
                break;
            default:
                _current = at;
                break;
        }

        return true;
    }

    /// <summary>A release: commits the stroke, shape, markup, note, free text or stamp, or adds a polygon's vertex.</summary>
    /// <param name="point">The point, in default user space of <see cref="GesturePage"/>.</param>
    /// <returns>The annotation added or extended, or <see langword="null"/> (nothing made yet, a zero-length stroke, or an error in <see cref="LastError"/>).</returns>
    /// <remarks>ISO 32000-2 §12.5.6.</remarks>
    public AnnotationTarget? PointerUp(in PagePoint point)
    {
        if (!_pressed)
        {
            return null;
        }

        _pressed = false;
        PathPoint at = point.PageIndex == _page ? Snap(_kind, point.PageIndex, Clamp(point.PageIndex, point.X, point.Y)) : _current;
        AnnotationTarget? result = null;
        switch (_gesture)
        {
            case Gesture.Freehand:
                if (Distance(_points[_count - 1], at) > 0)
                {
                    Append(at);
                }

                result = CommitStroke();
                EndGesture();
                break;
            case Gesture.Shape:
                _current = Constrained(at);
                result = CommitShape();
                EndGesture();
                break;
            case Gesture.Vertices:
                _current = Constrained(at);
                long now = Time.GetTimestamp();
                if (_count > 0 && Time.GetElapsedTime(_lastTap, now) <= DoubleTapWindow && Distance(_points[_count - 1], _current) <= Slop)
                {
                    return Finish();
                }

                _lastTap = now;
                Append(_current);
                ShowVertices();
                return null;
            case Gesture.Markup:
                if (point.PageIndex == _page)
                {
                    _selection.Extend(point);
                }

                EndGesture();
                result = ApplyToSelection();
                return result;
            case Gesture.Place:
                result = _kind == AnnotationToolKind.Note ? PlaceNote(_page, _anchor) : PlaceStampAt(_page, _anchor);
                EndGesture();
                break;
            case Gesture.Erase:
                EraseAt(at);
                EndGesture();
                return null;
        }

        AfterCommit(result);
        return result;
    }

    /// <summary>Abandons the gesture in progress (a second finger landed for a pinch, the pointer was captured away, or Escape).</summary>
    public void PointerCancel()
    {
        if (_gesture == Gesture.Markup)
        {
            _selection.Clear();
        }

        _pressed = false;
        EndGesture();
    }

    /// <summary>Finishes the polygon or polyline in progress (Enter, or a double tap): it needs three vertices, or two for a polyline.</summary>
    /// <returns>The annotation, or <see langword="null"/> when there was none in progress or too few vertices.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.9, Table 181 (<c>Vertices</c>).</remarks>
    public AnnotationTarget? Finish()
    {
        if (_gesture != Gesture.Vertices)
        {
            return null;
        }

        AnnotationToolKind kind = _kind;
        int page = _page;
        PathPoint[] vertices = _points.AsSpan(0, _count).ToArray();
        EndGesture();
        _pressed = false;
        bool polygon = kind == AnnotationToolKind.Polygon;
        if (vertices.Length < (polygon ? 3 : 2))
        {
            return null;
        }

        if (Measuring is { } measuring && measuring.Handles(kind))
        {
            AnnotationTarget? measured = measuring.Commit(page, vertices);
            AfterCommit(measured);
            return measured;
        }

        PdfAnnotationOptions options = Options(kind, interior: polygon);
        AnnotationTarget? result = TryAdd(page, polygon
            ? p => p.AddPolygonAnnotation(vertices, options)
            : p => p.AddPolyLineAnnotation(vertices, options));
        if (result is { } target && !polygon)
        {
            ApplyLineEnding(target, kind);
        }

        AfterCommit(result);
        return result;
    }

    /// <summary>
    /// Applies the active text markup tool (or a highlight, when the active tool is not a markup) to the selected text: one annotation
    /// per page the selection spans, recorded as one step, and clears the selection.
    /// </summary>
    /// <returns>The first annotation added, or <see langword="null"/> when nothing is selected (or <see cref="LastError"/> says why).</returns>
    /// <remarks>ISO 32000-2 §12.5.6.10, Table 182 (<c>QuadPoints</c>).</remarks>
    public AnnotationTarget? ApplyToSelection()
    {
        if (_selection.IsEmpty)
        {
            return null;
        }

        if (_active == AnnotationToolKind.Redact)
        {
            RedactionSession redaction = Redaction;
            AnnotationTarget? marked = redaction.MarkSelection() is [var mark, ..] ? mark : null;
            if (marked is null)
            {
                Fail(redaction.LastError ?? _layer.Session.Text("redaction.error.selection"));
            }
            else
            {
                LastError = null;
            }

            AfterCommit(marked);
            return marked;
        }

        if (IsReadOnly)
        {
            Fail(_layer.Session.Text("annotations.error.forbidden"));
            return null;
        }

        AnnotationToolKind kind = IsMarkup(_active) ? _active : AnnotationToolKind.Highlight;
        PdfAnnotationOptions options = Options(kind, interior: false);
        int first = _selection.Start.PageIndex, last = _selection.End.PageIndex;
        AnnotationTarget? result = null;
        Quad[] quads = ArrayPool<Quad>.Shared.Rent(64);
        try
        {
            using IDisposable? group = last > first ? _layer.History?.BeginGroup(Name(kind)) : null;
            for (int page = first; page <= last; page++)
            {
                int count = _selection.GetQuads(page, quads);
                if (count > quads.Length)
                {
                    ArrayPool<Quad>.Shared.Return(quads);
                    quads = ArrayPool<Quad>.Shared.Rent(count);
                    count = _selection.GetQuads(page, quads);
                }

                if (count == 0 || !_layer.IsLoaded(page))
                {
                    continue;
                }

                var marks = new PdfQuadrilateral[count];
                for (int i = 0; i < count; i++)
                {
                    // The order most writers use (top-left, top-right, bottom-left, bottom-right), which every reader accepts.
                    Quad quad = quads[i];
                    marks[i] = new PdfQuadrilateral(quad.TopLeft, quad.TopRight, quad.BottomLeft, quad.BottomRight);
                }

                AnnotationTarget? added = TryAdd(page, kind switch
                {
                    AnnotationToolKind.Underline => p => p.AddUnderlineAnnotation(marks, options),
                    AnnotationToolKind.StrikeOut => p => p.AddStrikeOutAnnotation(marks, options),
                    AnnotationToolKind.Squiggly => p => p.AddSquigglyAnnotation(marks, options),
                    _ => p => p.AddHighlightAnnotation(marks, options),
                });
                result ??= added;
            }
        }
        finally
        {
            ArrayPool<Quad>.Shared.Return(quads);
        }

        if (result is not null)
        {
            _selection.Clear();
        }

        AfterCommit(result);
        return result;
    }

    /// <summary>Places a rubber stamp of a name (see <see cref="StandardStampNames"/>) in an area of a loaded page, in the stamp tool's style.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The stamp's rectangle in default user space.</param>
    /// <param name="name">The stamp's name.</param>
    /// <returns>The stamp, or <see langword="null"/> (<see cref="LastError"/> says why).</returns>
    /// <remarks>ISO 32000-2 §12.5.6.12, Table 184 (<c>Name</c>).</remarks>
    public AnnotationTarget? PlaceStamp(int pageIndex, PdfRectangle area, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (IsReadOnly)
        {
            Fail(_layer.Session.Text("annotations.error.forbidden"));
            return null;
        }

        PdfAnnotationOptions options = Options(AnnotationToolKind.Stamp, interior: false);
        return TryAdd(pageIndex, p => p.AddStampAnnotation(area, name, options));
    }

    // ---- Gestures ----

    private static bool IsMarkup(AnnotationToolKind kind) =>
        kind is AnnotationToolKind.Highlight or AnnotationToolKind.Underline or AnnotationToolKind.StrikeOut or AnnotationToolKind.Squiggly;

    private static double Distance(PathPoint a, PathPoint b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private string Name(AnnotationToolKind kind) => _layer.Session.Text(kind switch
    {
        AnnotationToolKind.Underline => "history.underline",
        AnnotationToolKind.StrikeOut => "history.strikeOut",
        AnnotationToolKind.Squiggly => "history.squiggly",
        _ => "history.highlight",
    });

    // How far a tap may wander, and the eraser reaches: four pixels at the current zoom.
    private double Slop => 4 / _zoom;

    private void Append(PathPoint point)
    {
        if (_count == _points.Length)
        {
            PathPoint[] grown = ArrayPool<PathPoint>.Shared.Rent(Math.Max(256, _points.Length * 2));
            _points.AsSpan(0, _count).CopyTo(grown);
            if (_points.Length > 0)
            {
                ArrayPool<PathPoint>.Shared.Return(_points);
            }

            _points = grown;
        }

        _points[_count++] = point;
    }

    private PathPoint Clamp(int pageIndex, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            return _current;
        }

        if (_layer.Session.TryGetPageMetrics(pageIndex, out PageMetrics metrics))
        {
            PdfRectangle crop = metrics.CropBox;
            x = Math.Clamp(x, Math.Min(crop.Left, crop.Right), Math.Max(crop.Left, crop.Right));
            y = Math.Clamp(y, Math.Min(crop.Bottom, crop.Top), Math.Max(crop.Bottom, crop.Top));
        }

        return new PathPoint(x, y);
    }

    private PathPoint Constrained(PathPoint point)
    {
        if (!Constrain)
        {
            return point;
        }

        PathPoint from = _gesture == Gesture.Vertices ? (_count > 0 ? _points[_count - 1] : point) : _anchor;
        double dx = point.X - from.X, dy = point.Y - from.Y;
        if (_kind is AnnotationToolKind.Rectangle or AnnotationToolKind.Ellipse or AnnotationToolKind.FreeText or AnnotationToolKind.Redact)
        {
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return Clamp(_page, from.X + (dx < 0 ? -side : side), from.Y + (dy < 0 ? -side : side));
        }

        double length = Math.Sqrt((dx * dx) + (dy * dy));
        double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
        return Clamp(_page, from.X + (length * Math.Cos(angle)), from.Y + (length * Math.Sin(angle)));
    }

    private void ShowShape()
    {
        PathPoint a = _anchor, b = _current;
        switch (_kind)
        {
            case AnnotationToolKind.Line:
                _shape[0] = a;
                _shape[1] = b;
                ShowPreview(_shape, 2, closed: false);
                break;
            case AnnotationToolKind.Arrow:
                {
                    // The line, then the arrowhead's two sides at 30° (drawn as one open path through the tip).
                    double length = Distance(a, b);
                    double side = Math.Max(3 * GetToolStyle(_kind).Width, 6);
                    double ux = length > 0 ? (b.X - a.X) / length : 0, uy = length > 0 ? (b.Y - a.Y) / length : 0;
                    _shape[0] = a;
                    _shape[1] = b;
                    _shape[2] = new PathPoint(b.X - (side * ((ux * Cos30) - (uy * Sin30))), b.Y - (side * ((uy * Cos30) + (ux * Sin30))));
                    _shape[3] = b;
                    _shape[4] = new PathPoint(b.X - (side * ((ux * Cos30) + (uy * Sin30))), b.Y - (side * ((uy * Cos30) - (ux * Sin30))));
                    ShowPreview(_shape, 5, closed: false);
                    break;
                }

            case AnnotationToolKind.Ellipse:
                {
                    double cx = (a.X + b.X) / 2, cy = (a.Y + b.Y) / 2, rx = Math.Abs(b.X - a.X) / 2, ry = Math.Abs(b.Y - a.Y) / 2;
                    for (int i = 0; i < EllipseSegments; i++)
                    {
                        double t = i * 2 * Math.PI / EllipseSegments;
                        _shape[i] = new PathPoint(cx + (rx * Math.Cos(t)), cy + (ry * Math.Sin(t)));
                    }

                    ShowPreview(_shape, EllipseSegments, closed: true);
                    break;
                }

            default:
                _shape[0] = a;
                _shape[1] = new PathPoint(b.X, a.Y);
                _shape[2] = b;
                _shape[3] = new PathPoint(a.X, b.Y);
                ShowPreview(_shape, 4, closed: true);
                break;
        }
    }

    private void ShowVertices()
    {
        if (_count == _points.Length)
        {
            Append(_current);
            _count--;
        }

        _points[_count] = _current;
        ShowPreview(_points, _count + 1, closed: _kind == AnnotationToolKind.Polygon);
    }

    private void ShowPreview(PathPoint[] points, int count, bool closed)
    {
        _preview.Set(_page, _kind, GetToolStyle(_kind), points, count, closed);
        if (Measuring is { } measuring && measuring.Handles(_kind))
        {
            measuring.Update(_preview, points.AsSpan(0, count));
        }

        _previewShown = true;
        PreviewChanged?.Invoke(this, _previewArgs);
    }

    private void EndGesture()
    {
        _gesture = Gesture.None;
        _pressed = false;
        _count = 0;
        Measuring?.EndGesture();
        if (Interlocked.Exchange(ref _eraseGroup, null) is { } group)
        {
            group.Dispose();
        }

        if (_previewShown)
        {
            _previewShown = false;
            PreviewChanged?.Invoke(this, _noPreviewArgs);
        }
    }

    private void AfterCommit(AnnotationTarget? result)
    {
        if (result is not null && !IsSticky && _active is not (AnnotationToolKind.None or AnnotationToolKind.Ink or AnnotationToolKind.Highlighter or AnnotationToolKind.Eraser))
        {
            Active = AnnotationToolKind.None;
        }
    }

    private void Fail(string message)
    {
        LastError = message;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Commits ----

    private AnnotationTarget? CommitStroke()
    {
        // A press without a drag, or a drag that never left its first point, is a zero-length stroke: dropped.
        int count = _count;
        double extent = 0;
        for (int i = 1; i < count; i++)
        {
            extent = Math.Max(extent, Distance(_points[0], _points[i]));
        }

        if (count < 2 || extent * _zoom < 0.5)
        {
            return null;
        }

        PathPoint[] stroke = Simplify(_points.AsSpan(0, count), 0.5 / _zoom);
        AnnotationToolKind kind = _kind;
        AnnotationToolStyle style = GetToolStyle(kind);
        long now = Time.GetTimestamp();
        int page = _page;
        if (_ink is { } ink && _inkPage == page && _inkKind == kind && Equals(_inkStyle, style)
            && Time.GetElapsedTime(_inkTime, now) <= InkJoinWindow && _layer.FindTarget(page, ink) is { } joined)
        {
            IEditStep? before = _layer.History?.LastStep;
            if (_layer.Edit(joined, annotation => AppendStroke(annotation, stroke)))
            {
                if (_layer.History is { } history)
                {
                    _inkStep = before is not null && ReferenceEquals(before, _inkStep) ? history.JoinLast(before, _layer.Session.Text(DrawInk)) ?? history.LastStep : history.LastStep;
                }

                _inkTime = now;
                LastError = null;
                return _layer.FindTarget(page, ink);
            }
        }

        PdfAnnotationOptions options = Options(kind, interior: false);
        AnnotationTarget? added = TryAdd(page, p => p.AddInkAnnotation([stroke], options));
        if (added is { } target)
        {
            _ink = _layer.GetAnnotation(target).Dictionary;
            _inkPage = page;
            _inkKind = kind;
            _inkStyle = style;
            _inkStep = _layer.History?.LastStep;
            _inkTime = now;
        }

        return added;
    }

    private void AppendStroke(PdfAnnotation annotation, PathPoint[] stroke)
    {
        var list = new CosArray();
        if (_layer.Session.Document.Resolve(annotation.Dictionary.GetValueOrDefault(InkListKey)) is CosArray existing)
        {
            foreach (CosObject path in existing)
            {
                list.Add(path);
            }
        }

        list.Add(ToCos(stroke));
        annotation.Dictionary[InkListKey] = list;
    }

    private static CosArray ToCos(ReadOnlySpan<PathPoint> points)
    {
        var array = new CosArray();
        foreach (PathPoint point in points)
        {
            array.Add(new CosReal(Math.Round(point.X, 3)));
            array.Add(new CosReal(Math.Round(point.Y, 3)));
        }

        return array;
    }

    private AnnotationTarget? CommitShape()
    {
        AnnotationToolKind kind = _kind;
        int page = _page;
        PathPoint a = _anchor, b = _current;
        double width = Math.Abs(b.X - a.X), height = Math.Abs(b.Y - a.Y);
        var rect = new PdfRectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        switch (kind)
        {
            case AnnotationToolKind.Line or AnnotationToolKind.Arrow:
                {
                    if (Distance(a, b) <= Slop)
                    {
                        return null;
                    }

                    if (Measuring is { } measuring && measuring.Handles(kind))
                    {
                        return measuring.Commit(page, [a, b]);
                    }

                    PdfAnnotationOptions options = Options(kind, interior: kind == AnnotationToolKind.Arrow);
                    AnnotationTarget? added = TryAdd(page, p => p.AddLineAnnotation(a, b, options));
                    if (added is { } target)
                    {
                        ApplyLineEnding(target, kind);
                    }

                    return added;
                }

            case AnnotationToolKind.FreeText:
                {
                    if (width <= Slop && height <= Slop)
                    {
                        // A tap: a box of a default size, its top left corner at the point, kept on the page.
                        PathPoint corner = Clamp(page, a.X + 180, a.Y - 40);
                        rect = new PdfRectangle(Math.Min(a.X, corner.X - 1), Math.Min(corner.Y, a.Y - 1), Math.Max(corner.X, a.X + 1), a.Y);
                    }

                    PdfAnnotationOptions options = Options(kind, interior: false);
                    PdfRectangle box = rect;
                    AnnotationTarget? placed = TryAdd(page, p => p.AddFreeTextAnnotation(box, string.Empty, options));
                    if (placed is { } target)
                    {
                        StartEdit(target, isNew: true); // type the text in place (#752)
                    }

                    return placed;
                }

            case AnnotationToolKind.Redact:
                {
                    if (width * _zoom < 1 || height * _zoom < 1)
                    {
                        return null;
                    }

                    RedactionSession redaction = Redaction;
                    AnnotationTarget? marked = redaction.MarkArea(page, rect);
                    if (marked is null)
                    {
                        Fail(redaction.LastError ?? _layer.Session.Text("redaction.error.area"));
                    }
                    else
                    {
                        LastError = null;
                    }

                    return marked;
                }

            default:
                {
                    if (width * _zoom < 1 || height * _zoom < 1)
                    {
                        return null;
                    }

                    if (Measuring is { } measuring && measuring.Handles(kind))
                    {
                        return measuring.Commit(page, [a, new PathPoint(b.X, a.Y), b, new PathPoint(a.X, b.Y)]);
                    }

                    PdfAnnotationOptions options = Options(kind, interior: true);
                    return kind == AnnotationToolKind.Ellipse
                        ? TryAdd(page, p => p.AddCircleAnnotation(rect, options))
                        : TryAdd(page, p => p.AddSquareAnnotation(rect, options));
                }
        }
    }

    private AnnotationTarget? PlaceNote(int page, PathPoint at)
    {
        // A 24-point icon, its top left corner at the tap, kept on the page.
        PathPoint corner = Clamp(page, at.X + 24, at.Y - 24);
        PathPoint origin = Clamp(page, corner.X - 24, corner.Y + 24);
        var rect = new PdfRectangle(origin.X, corner.Y, corner.X, origin.Y);
        PdfAnnotationOptions options = Options(AnnotationToolKind.Note, interior: false);
        return TryAdd(page, p => p.AddTextAnnotation(rect, string.Empty, options));
    }

    private AnnotationTarget? PlaceStampAt(int page, PathPoint at)
    {
        // A 150 x 50 stamp centered on the tap, kept on the page.
        PathPoint low = Clamp(page, at.X - 75, at.Y - 25);
        PathPoint high = Clamp(page, low.X + 150, low.Y + 50);
        low = Clamp(page, high.X - 150, high.Y - 50);
        return PlaceStamp(page, new PdfRectangle(low.X, low.Y, high.X, high.Y), _stampName);
    }

    private PdfLineEnding EndingOf(AnnotationToolKind kind)
    {
        PdfLineEnding ending = GetToolStyle(kind).LineEnd;
        return ending == PdfLineEnding.None && kind == AnnotationToolKind.Arrow ? PdfLineEnding.OpenArrow : ending;
    }

    // The line ending goes in after the annotation is made (the annotation API has no option for it), with the appearance redrawn.
    private void ApplyLineEnding(AnnotationTarget target, AnnotationToolKind kind)
    {
        PdfLineEnding ending = EndingOf(kind);
        if (ending == PdfLineEnding.None)
        {
            return;
        }

        CosDictionary dictionary = _layer.GetAnnotation(target).Dictionary;
        IEditStep? added = _layer.History?.LastStep;
        if (_layer.Edit(target, annotation => annotation.Dictionary[LineEndingsKey] = new CosArray { None, new CosName(ending.ToString()) })
            && added is not null && _layer.History is { } history)
        {
            history.JoinLast(added, _layer.Session.Text("history.addAnnotation"));
        }

        _layer.Select(_layer.FindTarget(target.PageIndex, dictionary));
    }

    private void EraseAt(PathPoint at)
    {
        if (_layer.HitTest(new PagePoint(_page, at.X, at.Y)) is not { } target || _layer.GetRole(target) != AnnotationRole.Annotation)
        {
            return;
        }

        PdfAnnotation annotation = _layer.GetAnnotation(target);
        if (annotation is not PdfInkAnnotation ink)
        {
            _layer.Remove(target);
            return;
        }

        // An ink annotation loses the stroke the eraser touched, not pixels; its last stroke takes the annotation with it.
        IReadOnlyList<IReadOnlyList<PathPoint>> strokes = ink.InkList;
        double reach = Slop + (ink.Border.Width / 2);
        int hit = -1;
        for (int i = 0; i < strokes.Count && hit < 0; i++)
        {
            IReadOnlyList<PathPoint> stroke = strokes[i];
            for (int j = 0; j < stroke.Count; j++)
            {
                if (DistanceToSegment(at, stroke[j], stroke[Math.Min(j + 1, stroke.Count - 1)]) <= reach)
                {
                    hit = i;
                    break;
                }
            }
        }

        if (hit < 0)
        {
            return;
        }

        if (strokes.Count == 1)
        {
            _layer.Remove(target);
            return;
        }

        _layer.Edit(target, edited =>
        {
            var list = new CosArray();
            for (int i = 0; i < strokes.Count; i++)
            {
                if (i != hit)
                {
                    list.Add(ToCos([.. strokes[i]]));
                }
            }

            edited.Dictionary[InkListKey] = list;
        });
    }

    private static double DistanceToSegment(PathPoint p, PathPoint a, PathPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared > 0 ? Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / lengthSquared, 0, 1) : 0;
        return Distance(p, new PathPoint(a.X + (t * dx), a.Y + (t * dy)));
    }

    private AnnotationTarget? TryAdd(int pageIndex, Func<PdfPage, PdfAnnotation> create)
    {
        if (!_layer.IsLoaded(pageIndex))
        {
            Fail(_layer.Session.Text("annotations.error.pageNotLoaded"));
            return null;
        }

        try
        {
            if (_layer.Add(pageIndex, create) is { } added)
            {
                LastError = null;
                return added;
            }

            Fail(_layer.Session.Text("annotations.error.pageCannotShow"));
            return null;
        }
        catch (InvalidOperationException exception)
        {
            Fail(exception.Message);
            return null;
        }
        catch (ArgumentException exception)
        {
            Fail(exception.Message);
            return null;
        }
    }

    private PdfAnnotationOptions Options(AnnotationToolKind kind, bool interior)
    {
        AnnotationToolStyle style = GetToolStyle(kind);
        var options = new PdfAnnotationOptions()
            .WithOpacity(style.Opacity)
            .WithTitle(style.Author ?? (UserNameAsAuthor ? Environment.UserName : null));
        if (kind == AnnotationToolKind.FreeText)
        {
            return options.WithTextColor(style.Color).WithFontSize(style.FontSize).WithBorderWidth(style.Width)
                .WithColor(style.Width > 0 ? style.Color : null).WithInteriorColor(style.Interior);
        }

        options.WithColor(style.Color).WithBorderWidth(style.Width);
        if (interior && style.Interior is { } fill)
        {
            options.WithInteriorColor(fill);
        }

        return options;
    }

    /// <summary>Adds a measurement through the layer, as the tools add their own annotations (#667).</summary>
    internal AnnotationTarget? AddMeasured(int pageIndex, Func<PdfPage, PdfAnnotation> create) => TryAdd(pageIndex, create);

    /// <summary>The options a measurement drawn with <paramref name="kind"/>'s gesture is made with: that tool's style.</summary>
    internal PdfAnnotationOptions MeasureOptions(AnnotationToolKind kind) => Options(kind, interior: kind is AnnotationToolKind.Polygon or AnnotationToolKind.Rectangle);

    /// <summary>
    /// A measured point moved onto the nearest corner of the page's path geometry within eight pixels, when
    /// <see cref="MeasureTools.SnapToContent"/> is on and the page's text is loaded (#667). Allocates nothing.
    /// </summary>
    private PathPoint Snap(AnnotationToolKind kind, int pageIndex, PathPoint at)
    {
        if (Measuring is not { SnapToContent: true } measuring || !measuring.Handles(kind) || !_selection.TryGetPage(pageIndex, out SelectableText? text))
        {
            return at;
        }

        double reach = 2 * Slop, best = reach * reach;
        PathPoint snapped = at;
        foreach (Broadside.Rendering.HitTestShape shape in text.Index.Paths)
        {
            PdfRectangle bounds = shape.Bounds;
            if (at.X < bounds.Left - reach || at.X > bounds.Right + reach || at.Y < bounds.Bottom - reach || at.Y > bounds.Top + reach)
            {
                continue;
            }

            Consider(shape.Quad.BottomLeft);
            Consider(shape.Quad.BottomRight);
            Consider(shape.Quad.TopRight);
            Consider(shape.Quad.TopLeft);
        }

        return snapped;

        void Consider(PathPoint corner)
        {
            double dx = corner.X - at.X, dy = corner.Y - at.Y, squared = (dx * dx) + (dy * dy);
            if (squared < best)
            {
                best = squared;
                snapped = corner;
            }
        }
    }

    /// <summary>The Ramer-Douglas-Peucker simplification of a stroke: the points within <paramref name="tolerance"/> of the line kept.</summary>
    internal static PathPoint[] Simplify(ReadOnlySpan<PathPoint> points, double tolerance)
    {
        int n = points.Length;
        if (n <= 2)
        {
            return points.ToArray();
        }

        bool[] keep = new bool[n];
        keep[0] = keep[n - 1] = true;
        var ranges = new Stack<(int First, int Last)>();
        ranges.Push((0, n - 1));
        while (ranges.Count > 0)
        {
            (int first, int last) = ranges.Pop();
            double worst = -1;
            int index = -1;
            for (int i = first + 1; i < last; i++)
            {
                double distance = DistanceToSegment(points[i], points[first], points[last]);
                if (distance > worst)
                {
                    worst = distance;
                    index = i;
                }
            }

            if (index > 0 && worst > tolerance)
            {
                keep[index] = true;
                ranges.Push((first, index));
                ranges.Push((index, last));
            }
        }

        var result = new List<PathPoint>(n);
        for (int i = 0; i < n; i++)
        {
            if (keep[i])
            {
                result.Add(points[i]);
            }
        }

        return [.. result];
    }

    /// <summary>Whether a document's permissions or certification signature forbid adding annotations (see <see cref="IsReadOnly"/>).</summary>
    internal static bool ForbidsAnnotations(PdfDocument document) =>
        (document.Permissions & PdfPermissions.Annotate) == 0 || CertificationForbidsAnnotations(document);

    internal static bool CertificationForbidsAnnotations(PdfDocument document)
    {
        // Table 263: a certification signature named by the catalog's Perms; Table 257: its DocMDP reference's P (default 2), where only
        // 3 permits annotations.
        if (document.Resolve(document.Catalog.GetValueOrDefault(PermsKey)) is not CosDictionary perms
            || document.Resolve(perms.GetValueOrDefault(DocMdpKey)) is not CosDictionary signature
            || document.Resolve(signature.GetValueOrDefault(ReferenceKey)) is not CosArray references)
        {
            return false;
        }

        foreach (CosObject element in references)
        {
            if (document.Resolve(element) is CosDictionary reference && document.Resolve(reference.GetValueOrDefault(TransformMethodKey)) is CosName { } method
                && method.Equals(DocMdpKey))
            {
                return document.Resolve(reference.GetValueOrDefault(TransformParamsKey)) is not CosDictionary parameters
                    || document.Resolve(parameters.GetValueOrDefault(PermissionKey)) is not CosInteger { Value: 3 };
            }
        }

        return false;
    }
}
