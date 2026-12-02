using System.ComponentModel;
using Broadside.Annotations;
using Broadside.Content;
using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Rendering;
using Broadside.Text;

namespace Broadside.Viewer;

/// <summary>
/// A content-editing mode ("Edit PDF"): a page's text blocks, images and paths become items the user selects, moves, resizes, deletes
/// and, for text, edits in place, each change one step of the edit history.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.8.2 (content streams), §8.3.4 (<c>cm</c>), §8.9.1 (images), §9.4.1 (text objects), §9.10.1 (extraction of text
/// content) and §14.6.1 (marked content). <see cref="ReadPageAsync"/> reads a page's items once per edit: the content's top-level images
/// (<c>Do</c> and inline images), paths and form XObjects, and its text grouped into blocks (lines of <see cref="PdfPage.ExtractText()"/>
/// that follow one another down a column). <see cref="HitTest"/> then looks them up without allocating.
/// </para>
/// <para>
/// Moving and resizing rewrite the <c>cm</c> of a <c>q cm</c> … <c>Q</c> that wraps exactly the item, or wrap the item in one; deleting
/// removes its operators; inserting draws new content after the page's own in a <c>q</c> … <c>Q</c> group (<see cref="PdfPage.CreateCanvas"/>).
/// Text is replaced through <see cref="PdfPage.ReplaceText"/>, which keeps the original font where it can show the new characters and
/// falls back to another font otherwise (<see cref="ContentEditResult.FontSubstituted"/>). Edits stay within the item: a text block's
/// replacement is shown on its first line, and the page is never reflowed. Items inside a form XObject, which other pages may share,
/// are locked (<see cref="ContentItem.IsLocked"/>).
/// </para>
/// <para>
/// Each change is one step of the layer's <see cref="AnnotationLayer.History"/> that keeps the page's previous <c>Contents</c> and
/// resources by reference, so an undo puts back the stream objects, not a diff. The view shows a change only through a
/// rebuilt display list: every change invalidates all the page's layers. Single-threaded: call it from the shell's UI
/// thread; changes run inside the session's edit (<see cref="DocumentSession.BeginEdit"/>).
/// </para>
/// </remarks>
public sealed partial class ContentEditing
{
    private const string MoveName = "history.contentMove";
    private const string ResizeName = "history.contentResize";
    private const string DeleteName = "history.contentDelete";
    private const string EditTextName = "history.contentEditText";
    private const string InsertTextName = "history.contentInsertText";
    private const string InsertImageName = "history.contentInsertImage";

    private static readonly CosName XObjectKey = new("XObject");
    private static readonly CosName FontKey = new("Font");
    private static readonly CosName ExtGStateKey = new("ExtGState");
    private static readonly CosName PropertiesKey = new("Properties");
    private static readonly ContentEditResult NotApplied = new(false, false, []);

    private readonly AnnotationLayer _layer;
    private readonly Dictionary<int, PageItems> _pages = [];
    private bool _isEditing;
    private bool _signedConfirmed;
    private bool _signedPending;
    private ContentItem? _selected;
    private ContentItem? _textEdit;
    private string _editText = string.Empty;
    private bool _pressed;
    private bool _dragging;
    private PagePoint _pressPoint;
    private double _dragX;
    private double _dragY;

    /// <summary>Initializes a new instance of the <see cref="ContentEditing"/> class over a session's annotation layer, which redraws the tiles each change touches.</summary>
    /// <param name="layer">The layer: its session, its scheduler and its history.</param>
    /// <param name="history">
    /// The history to record in: set as the layer's <see cref="AnnotationLayer.History"/> when it has none; <see langword="null"/>
    /// uses the layer's own (or records nothing).
    /// </param>
    /// <exception cref="ArgumentException">The history belongs to another session, or the layer already records into another history.</exception>
    /// <remarks>ISO 32000-2 §7.8.2.</remarks>
    public ContentEditing(AnnotationLayer layer, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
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
        layer.HistoryRestored += OnHistoryRestored;
        layer.Session.PagesChanged += OnPagesChanged;
    }

    /// <summary>Raised when the mode, the selection, a drag, the items of a page or <see cref="Notice"/> changed: the shell redraws its overlay.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when a text edit in place begins or ends (<see cref="Editing"/>): the shell opens or closes its text editor over the block.</summary>
    public event EventHandler? EditingChanged;

    /// <summary>
    /// Raised before the first change to a signed document: changing the content invalidates its signatures. Set
    /// <see cref="CancelEventArgs.Cancel"/> to refuse the change, or <see cref="SignedDocumentEditingEventArgs.PendingConfirmation"/>
    /// to hold it until a dialog answers (other changes are refused meanwhile); once a change is allowed, later changes do not ask
    /// again. The shells show a dialog with the event's text unless the app handles their own event.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    public event EventHandler<SignedDocumentEditingEventArgs>? SignedDocumentEditing;

    /// <summary>
    /// Raised once for each page the mode starts on (the first press on it, or <see cref="ReadPageAsync"/> while <see cref="IsEditing"/>)
    /// when the reader repaired the page's objects: an edit saves the repaired content. <see cref="Notice"/> says so too.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5 and §7.8.2.</remarks>
    public event EventHandler<ContentRepairsEventArgs>? RepairsFound;

    /// <summary>Gets the session.</summary>
    public DocumentSession Session => _layer.Session;

    /// <summary>Gets the history the changes are recorded in (the layer's), or <see langword="null"/> when none records them.</summary>
    public EditHistory? History => _layer.History;

    /// <summary>
    /// Gets or sets a value indicating whether the mode is on: the shell routes presses on pages to <see cref="PointerDown"/> instead of
    /// selecting text and following links. Turning it off ends a text edit (committing it) and clears the selection.
    /// </summary>
    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (value == _isEditing)
            {
                return;
            }

            if (!value)
            {
                _ = CommitTextEdit();
                PointerCancel();
                _selected = null;
                Notice = null;
            }

            _isEditing = value;
            Changed?.Invoke(this, EventArgs.Empty);
            if (value)
            {
                foreach (int pageIndex in (int[])[.. _pages.Keys])
                {
                    ReportRepairs(pageIndex);
                }
            }
        }
    }

    /// <summary>Gets the selected item, or <see langword="null"/>.</summary>
    public ContentItem? Selected => _selected;

    /// <summary>Gets the text block being edited in place, or <see langword="null"/>.</summary>
    public ContentItem? Editing => _textEdit;

    /// <summary>Gets the text typed so far in the edit in place (<see cref="SetEditText"/>); nothing changes until <see cref="CommitTextEdit"/>.</summary>
    public string EditText => _textEdit is null ? string.Empty : _editText;

    /// <summary>Gets a one-line notice for the shell to show after a change, such as a font substituted for missing glyphs; <see langword="null"/> when there is none.</summary>
    public string? Notice { get; private set; }

    /// <summary>Gets a value indicating whether the selected item is being dragged; <see cref="DragOffset"/> holds how far.</summary>
    public bool IsDragging => _dragging && _handle < 0;

    /// <summary>Gets how far the selected item has been dragged, in default user space units; zero when it is not being dragged.</summary>
    public PathPoint DragOffset => IsDragging ? new PathPoint(_dragX, _dragY) : default;

    /// <summary>Gets a value indicating whether the document carries a signature that a change of its content invalidates.</summary>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    public bool IsSigned => Session.Document.AcroForm?.TerminalFields.Any(static terminal => terminal is PdfSignatureField { IsSigned: true }) == true;

    /// <summary>Reads a page's items, off the UI thread, and keeps them for <see cref="HitTest"/> until the document changes.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The items: images, paths and forms in content order, then text blocks in reading order.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not a page.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled or the session closed.</exception>
    /// <remarks>ISO 32000-2 §7.8.2, §8.9.1, §9.4.1 and §9.10.</remarks>
    public async ValueTask<IReadOnlyList<ContentItem>> ReadPageAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, Session.PageCount);
        if (TryGetCurrent(pageIndex, out PageItems? current))
        {
            return current.Items;
        }

        PdfPage page = await Session.ReadPageAsync(pageIndex, cancellationToken).ConfigureAwait(true);
        long version = Session.EditCount;
        PageItems read = await Session.ReadAsync(_ => Read(page, pageIndex, version), cancellationToken).ConfigureAwait(true);
        if (read.Version == Session.EditCount)
        {
            _pages[pageIndex] = read;
            Changed?.Invoke(this, EventArgs.Empty);
            ReportRepairs(pageIndex);
        }

        return read.Items;
    }

    /// <summary>Gets the items of a page that <see cref="ReadPageAsync"/> read, read again when the document changed since.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <returns>The items; empty when the page was not read.</returns>
    public IReadOnlyList<ContentItem> GetItems(int pageIndex) => Current(pageIndex)?.Items ?? [];

    /// <summary>Finds the item at a point: a text block first, else the topmost image, path or form.</summary>
    /// <param name="point">The point, from <see cref="PageLayout.TryGetPageAt"/>.</param>
    /// <returns>The item, or <see langword="null"/> (also when the page was not read).</returns>
    /// <remarks>ISO 32000-2 §8.2. Allocates nothing while the document is unchanged: the page's items are indexed once per edit.</remarks>
    public ContentItem? HitTest(in PagePoint point)
    {
        if (Current(point.PageIndex) is not { } page)
        {
            return null;
        }

        ContentItem[] items = page.Items;
        for (int i = items.Length - 1; i >= 0 && items[i].Kind == ContentItemKind.TextBlock; i--)
        {
            if (Contains(items[i].Bounds, point.X, point.Y))
            {
                return items[i];
            }
        }

        for (int i = page.FirstText - 1; i >= 0; i--)
        {
            if (Contains(items[i].Bounds, point.X, point.Y))
            {
                return items[i];
            }
        }

        return null;
    }

    /// <summary>Selects an item, or clears the selection.</summary>
    /// <param name="item">The item, or <see langword="null"/>.</param>
    public void Select(ContentItem? item)
    {
        if (ReferenceEquals(item, _selected))
        {
            return;
        }

        _selected = item;
        _dragging = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Replaces a text block's text, keeping its font, size and color where the font can show the new text.</summary>
    /// <param name="block">The text block, from this page's current items.</param>
    /// <param name="text">The new text; line breaks become spaces (no reflow). Empty deletes the block's text.</param>
    /// <param name="style">The font for characters the original font cannot show (<see cref="TextEditStyle.Font"/>); <see langword="null"/> for the original font's fallback chain.</param>
    /// <returns>Whether the text changed, whether a font was substituted, and the diagnostics recorded.</returns>
    /// <exception cref="DiagnosticException">In strict mode, for the first text edit diagnostic; the page is then unchanged.</exception>
    /// <remarks>
    /// ISO 32000-2 §9.4.3, §9.9.2, §9.10.3 and §14.9.4, through <see cref="PdfPage.ReplaceText"/>: the replacement is shown where the
    /// block's first glyph was, the block's other glyphs are removed, and marked-content identifiers are kept. A block that is locked,
    /// that cannot be edited (<see cref="ContentItem.CanEditText"/>) or that is no longer current is left as it is.
    /// </remarks>
    public ContentEditResult ReplaceText(ContentItem block, string text, TextEditStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(text);
        string replacement = text.ReplaceLineEndings(" ");
        if (block.Kind != ContentItemKind.TextBlock || !block.CanEditText || block.IsLocked || !IsCurrent(block)
            || string.Equals(replacement, block.Text?.ReplaceLineEndings(" "), StringComparison.Ordinal))
        {
            return NotApplied;
        }

        PdfTextReplaceOptions options = new PdfTextReplaceOptions().WithFallbackFont(style?.Font);
        PdfTextEditResult? result = null;
        bool applied = Change(block.PageIndex, EditTextName, page =>
        {
            if (FindMatch(page, block) is not { } match)
            {
                return false;
            }

            result = replacement.Length == 0 ? page.DeleteText(match, options) : page.ReplaceText(match, replacement, options);
            return result.Replaced > 0;
        }, () => ReplaceText(block, text, style).Applied);

        bool substituted = applied && result!.UsedFallbackFont > 0;
        Notice = substituted ? Session.Text("contentEditing.fontSubstituted") : null;
        if (applied)
        {
            Reselect(block.PageIndex, ContentItemKind.TextBlock, block.Bounds);
        }

        return new ContentEditResult(applied, substituted, result?.Diagnostics ?? []);
    }

    /// <summary>Moves an item by a distance in default user space.</summary>
    /// <param name="item">The item, from its page's current items; not locked, and movable (<see cref="ContentItem.CanMove"/>).</param>
    /// <param name="dx">The horizontal distance.</param>
    /// <param name="dy">The vertical distance (y up).</param>
    /// <returns>Whether it moved.</returns>
    /// <remarks>ISO 32000-2 §8.3.4: the <c>cm</c> before the item, inside the <c>q</c> … <c>Q</c> that wraps it, is rewritten (or one is added).</remarks>
    public bool Move(ContentItem item, double dx, double dy)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!double.IsFinite(dx) || !double.IsFinite(dy) || (dx == 0 && dy == 0))
        {
            return false;
        }

        PdfRectangle moved = new(item.Bounds.Left + dx, item.Bounds.Bottom + dy, item.Bounds.Right + dx, item.Bounds.Top + dy);
        return Transform(item, Matrix.CreateTranslation(dx, dy), MoveName, moved, () => Move(item, dx, dy));
    }

    /// <summary>Resizes an image (or a path) to fill an area, keeping its orientation.</summary>
    /// <param name="image">The image, from its page's current items.</param>
    /// <param name="area">The new bounds in default user space; not empty.</param>
    /// <returns>Whether it was resized.</returns>
    /// <remarks>ISO 32000-2 §8.3.4 and §8.9.4 (the image's unit square is mapped through the CTM).</remarks>
    public bool Resize(ContentItem image, PdfRectangle area)
    {
        ArgumentNullException.ThrowIfNull(image);
        PdfRectangle bounds = image.Bounds;
        if (image.Kind is not (ContentItemKind.Image or ContentItemKind.Path) || !(area.Width > 0) || !(area.Height > 0)
            || !(bounds.Width > 0) || !(bounds.Height > 0) || !double.IsFinite(area.Width) || !double.IsFinite(area.Height))
        {
            return false;
        }

        Matrix scale = Matrix.CreateTranslation(-bounds.Left, -bounds.Bottom)
            * Matrix.CreateScale(area.Width / bounds.Width, area.Height / bounds.Height)
            * Matrix.CreateTranslation(area.Left, area.Bottom);
        return Transform(image, scale, ResizeName, area, () => Resize(image, area));
    }

    /// <summary>Deletes an item: its operators are removed (with the <c>q cm</c> … <c>Q</c> that wraps exactly it).</summary>
    /// <param name="item">The item, from its page's current items; not locked.</param>
    /// <returns>Whether it was deleted.</returns>
    /// <remarks>
    /// ISO 32000-2 §7.8.2 and §8.2. A text block that shares its text objects with other text has its text deleted through
    /// <see cref="PdfPage.DeleteText"/> instead (§9.4.3). In a tagged document an image goes through <see cref="PdfPage.RemoveImage"/>:
    /// a marked-content sequence it is alone in goes with it, and so do the structure tree's reference to the sequence and a
    /// <c>Figure</c> element left with no content (§14.6, §14.7.5).
    /// </remarks>
    public bool Delete(ContentItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsLocked || !IsCurrent(item) || Current(item.PageIndex) is not { } page)
        {
            return false;
        }

        bool deleted;
        if (item.Segments.Length == 0)
        {
            if (item.Kind != ContentItemKind.TextBlock || !item.CanEditText)
            {
                return false;
            }

            deleted = Change(item.PageIndex, DeleteName, p => FindMatch(p, item) is { } match && p.DeleteText(match).Replaced > 0, () => Delete(item));
        }
        else
        {
            ContentSegment[] segments = item.Segments;
            deleted = Change(item.PageIndex, DeleteName, p => RemoveTaggedImage(p, item, page) || Rewrite(p, page.OperatorCount, editor =>
            {
                foreach (ContentSegment segment in segments)
                {
                    int first = segment.IsWrapped ? segment.Save : segment.First;
                    int last = segment.IsWrapped ? segment.Last + 1 : segment.Last;
                    for (int i = first; i <= last; i++)
                    {
                        editor.Remove(i);
                    }
                }
            }), () => Delete(item), structure: IsTagged(item));
        }

        if (deleted)
        {
            Select(null);
        }

        return deleted;
    }

    /// <summary>Writes new text on a page, after its content, in a <c>q</c> … <c>Q</c> group.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="origin">Where the text's baseline starts, in default user space.</param>
    /// <param name="text">The text, on one line.</param>
    /// <param name="style">The font (Helvetica by default), size (12) and color (black).</param>
    /// <returns>The new text block, or <see langword="null"/> when the font cannot show the text.</returns>
    /// <remarks>ISO 32000-2 §9.4.1, §9.3 and §8.6.8, through <see cref="PdfPage.CreateCanvas"/>.</remarks>
    public ContentItem? InsertText(int pageIndex, PathPoint origin, string text, TextEditStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        CheckPage(pageIndex);
        string line = text.ReplaceLineEndings(" ");
        PdfCanvasFont font = style.Font ?? Session.Document.GetStandard14Font(Standard14Font.Helvetica);
        double size = style.FontSize is > 0 and var given ? given : 12;
        if (line.Length == 0 || !font.CanEncode(line) || !double.IsFinite(origin.X) || !double.IsFinite(origin.Y))
        {
            return null;
        }

        bool inserted = Change(pageIndex, InsertTextName, page =>
        {
            using PdfCanvas canvas = page.CreateCanvas();
            canvas.BeginText();
            canvas.SetFont(font, size);
            if (style.Color is { } color)
            {
                canvas.SetFillColor(ToColor(color));
            }

            canvas.MoveText(origin.X, origin.Y);
            canvas.ShowText(line);
            canvas.EndText();
            return true;
        }, () => InsertText(pageIndex, origin, text, style) is not null);

        return inserted ? SelectLast(pageIndex, ContentItemKind.TextBlock) : null;
    }

    /// <summary>Draws a PNG or JPEG image on a page, after its content, filling an area.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">Where the image goes, in default user space; not empty.</param>
    /// <param name="pngOrJpeg">The image file's bytes.</param>
    /// <returns>The new image item, or <see langword="null"/> when the area is empty.</returns>
    /// <exception cref="Diagnostics.DiagnosticException">The bytes are not a PNG or JPEG image the document can read.</exception>
    /// <remarks>ISO 32000-2 §8.9.5 and §8.3.4, through <see cref="PdfDocument.CreateImageFromPng"/>, <see cref="PdfDocument.CreateImageFromJpeg"/> and <see cref="PdfPage.CreateCanvas"/>.</remarks>
    public ContentItem? InsertImage(int pageIndex, PdfRectangle area, ReadOnlyMemory<byte> pngOrJpeg)
    {
        CheckPage(pageIndex);
        if (!(area.Width > 0) || !(area.Height > 0) || pngOrJpeg.IsEmpty)
        {
            return null;
        }

        bool inserted = Change(pageIndex, InsertImageName, page =>
        {
            ReadOnlySpan<byte> bytes = pngOrJpeg.Span;
            Images.PdfImage image = bytes is [0xFF, 0xD8, ..]
                ? Session.Document.CreateImageFromJpeg(bytes)
                : Session.Document.CreateImageFromPng(bytes);
            using PdfCanvas canvas = page.CreateCanvas();
            canvas.DrawImage(image, area.Left, area.Bottom, area.Width, area.Height);
            return true;
        }, () => InsertImage(pageIndex, area, pngOrJpeg) is not null);

        return inserted ? SelectLast(pageIndex, ContentItemKind.Image) : null;
    }

    // ---- Gestures ----

    /// <summary>
    /// A press on a page in the mode: on a resize handle of the selected item (<see cref="GetHandles"/>), starts a resize; otherwise
    /// selects the item there (clearing the selection over nothing), starts a drag of a movable one, and on a double click edits a
    /// text block in place (<see cref="BeginTextEdit"/>).
    /// </summary>
    /// <param name="point">The point, from <see cref="PageLayout.TryGetPageAt"/>.</param>
    /// <param name="clicks">The click count: 2 for a double click.</param>
    /// <returns>Whether the mode took the press: always while <see cref="IsEditing"/>.</returns>
    public bool PointerDown(in PagePoint point, int clicks = 1)
    {
        if (!_isEditing)
        {
            return false;
        }

        if (_textEdit is not null)
        {
            _ = CommitTextEdit();
        }

        EnsureRead(point.PageIndex);
        ReportRepairs(point.PageIndex);
        _handle = -1;
        if (_selected is { CanResize: true } selected && selected.PageIndex == point.PageIndex && IsCurrent(selected)
            && HitHandle(selected.Bounds, point) is int handle and >= 0)
        {
            _handle = handle;
            _pressed = true;
            _pressPoint = point;
            _dragX = _dragY = 0;
            return true;
        }

        ContentItem? hit = HitTest(point);
        if (clicks >= 2 && hit is { Kind: ContentItemKind.TextBlock } && BeginTextEdit(hit))
        {
            return true;
        }

        Select(hit);
        _pressed = hit is { CanMove: true, IsLocked: false };
        _pressPoint = point;
        _dragX = _dragY = 0;
        return true;
    }

    /// <summary>
    /// A move of the pointer while pressed: drags the selected item, or the handle being dragged (a preview; nothing changes until
    /// <see cref="PointerUp"/>).
    /// </summary>
    /// <param name="point">The point on the page the press began on.</param>
    /// <returns>Whether a drag is in progress.</returns>
    /// <remarks>Allocates nothing.</remarks>
    public bool PointerMove(in PagePoint point)
    {
        if (!_pressed || point.PageIndex != _pressPoint.PageIndex)
        {
            return false;
        }

        _dragX = point.X - _pressPoint.X;
        _dragY = point.Y - _pressPoint.Y;
        _dragging = _dragging || Math.Abs(_dragX) > 0.5 || Math.Abs(_dragY) > 0.5;
        if (_dragging)
        {
            if (_handle >= 0 && _selected is { } item)
            {
                _resized = ResizeArea(item.Bounds, _handle, point);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        return _dragging;
    }

    /// <summary>The release: a drag moves the selected item (<see cref="Move"/>), and a drag of a handle resizes it (<see cref="Resize"/>).</summary>
    /// <param name="point">The point on the page the press began on.</param>
    /// <returns>Whether the item moved or was resized.</returns>
    public bool PointerUp(in PagePoint point)
    {
        bool dragged = _pressed && PointerMove(point);
        int handle = _handle;
        _pressed = false;
        _handle = -1;
        if (!dragged || _selected is not { } item)
        {
            _dragging = false;
            return false;
        }

        double dx = _dragX, dy = _dragY;
        _dragging = false;
        bool moved = handle >= 0 ? Resize(item, _resized) : Move(item, dx, dy);
        Changed?.Invoke(this, EventArgs.Empty);
        return moved;
    }

    /// <summary>Abandons a drag or a resize in progress.</summary>
    public void PointerCancel()
    {
        bool was = _dragging;
        _pressed = false;
        _handle = -1;
        _dragging = false;
        _dragX = _dragY = 0;
        if (was)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Deletes the selected item (the Delete key).</summary>
    /// <returns>Whether it was deleted.</returns>
    public bool DeleteSelected() => _isEditing && _textEdit is null && _selected is { } item && Delete(item);

    /// <summary>Gets an item's bounds on screen, moved by the drag or resized by the handle in progress when it is the selected item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="layout">The view's layout.</param>
    /// <param name="viewport">The view's viewport.</param>
    /// <returns>The rectangle in viewport pixels.</returns>
    public LayoutRectangle GetScreenRectangle(ContentItem item, PageLayout layout, in Viewport viewport)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(layout);
        return layout.PageToViewport(viewport, item.PageIndex, Displayed(item));
    }

    // ---- Text edit in place ----

    /// <summary>Begins editing a text block in place: the shell opens its text editor over the block with <see cref="EditText"/>.</summary>
    /// <param name="block">A current text block that can be edited (<see cref="ContentItem.CanEditText"/>).</param>
    /// <returns>Whether the edit began.</returns>
    public bool BeginTextEdit(ContentItem block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (!_isEditing || block.Kind != ContentItemKind.TextBlock || !block.CanEditText || block.IsLocked || !IsCurrent(block))
        {
            return false;
        }

        if (_textEdit is not null)
        {
            _ = CommitTextEdit();
        }

        _selected = block;
        _textEdit = block;
        _editText = (block.Text ?? string.Empty).ReplaceLineEndings(" "); // one line: an edit does not reflow
        EditingChanged?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Sets the text typed in the editor; nothing changes until <see cref="CommitTextEdit"/>.</summary>
    /// <param name="text">The editor's text.</param>
    /// <returns>Whether a text edit is in progress.</returns>
    public bool SetEditText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_textEdit is null)
        {
            return false;
        }

        _editText = text;
        return true;
    }

    /// <summary>Ends the text edit in place and replaces the block's text with what was typed (<see cref="ReplaceText"/>).</summary>
    /// <returns>The edit's result, or <see langword="null"/> when no edit was in progress.</returns>
    public ContentEditResult? CommitTextEdit()
    {
        if (_textEdit is not { } block)
        {
            return null;
        }

        string text = _editText;
        _textEdit = null;
        _editText = string.Empty;
        EditingChanged?.Invoke(this, EventArgs.Empty);
        ContentEditResult result = ReplaceText(block, text);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <summary>Abandons the text edit in place: the block keeps its text.</summary>
    /// <returns>Whether an edit was in progress.</returns>
    public bool CancelTextEdit()
    {
        if (_textEdit is null)
        {
            return false;
        }

        _textEdit = null;
        _editText = string.Empty;
        EditingChanged?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // ---- Changes ----

    private bool Transform(ContentItem item, Matrix change, string name, PdfRectangle reselect, Func<bool> retry)
    {
        if (item.IsLocked || !item.CanMove || item.Segments.Length == 0 || !IsCurrent(item) || Current(item.PageIndex) is not { } page)
        {
            return false;
        }

        var edits = new List<(int Index, bool Wrap, int Last, byte[] Concat)>(item.Segments.Length);
        foreach (ContentSegment segment in item.Segments)
        {
            // The content runs under C; it should run under C × change (change applied in default user space).
            Matrix wanted = segment.Ctm * change;
            if (segment.IsWrapped && segment.Outer.TryInvert(out Matrix outer))
            {
                edits.Add((segment.Save + 1, false, 0, ConcatOperator(wanted * outer)));
            }
            else if (segment.Ctm.TryInvert(out Matrix inverse))
            {
                edits.Add((segment.First, true, segment.Last, ConcatOperator(wanted * inverse)));
            }
            else
            {
                return false;
            }
        }

        bool changed = Change(item.PageIndex, name, p => Rewrite(p, page.OperatorCount, editor =>
        {
            foreach ((int index, bool wrap, int last, byte[] concat) in edits)
            {
                if (wrap)
                {
                    editor.Wrap(index, last, [.. "q "u8, .. concat], "Q"u8);
                }
                else
                {
                    editor.Replace(index, concat);
                }
            }
        }), retry);

        if (changed)
        {
            Reselect(item.PageIndex, item.Kind, reselect);
        }

        return changed;
    }

    private static bool Rewrite(PdfPage page, int operatorCount, Action<ContentEditor> edit)
    {
        var rewriter = new Rewriter(operatorCount, edit);
        return page.RewriteContent(rewriter) && !rewriter.Mismatch;
    }

    /// <summary>
    /// Runs one change of a page inside the session's edit, records it, re-reads the page and redraws it. <paramref name="retry"/>
    /// makes the whole change again once a held warning about a signed document is confirmed.
    /// </summary>
    private bool Change(int pageIndex, string name, Func<PdfPage, bool> change, Func<bool> retry, bool structure = false)
    {
        if (!ConfirmSigned(retry))
        {
            return false;
        }

        PdfDocument document = Session.Document;
        PdfPage page = document.Pages[pageIndex];
        bool changed;
        using (Session.BeginEdit())
        {
            EditHistory? history = _layer.History;
            CosSnapshot? before = history is { IsRestoring: false } ? Capture(document, page, structure) : null;
            changed = change(page);
            if (changed && before is not null)
            {
                history!.Record(new StateEditStep(Session.Text(name), before, Capture(document, page, structure), [new StepArea(page, null, DisplayLayers.All, Required: true)]));
            }
        }

        if (!changed)
        {
            return false;
        }

        _pages.Remove(pageIndex);
        _pages[pageIndex] = Read(page, pageIndex, Session.EditCount);
        _layer.InvalidatePage(pageIndex, null, DisplayLayers.All);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // The page's dictionary keeps its Contents by reference; its resources and their subdictionaries are copied, and with
    // structure, the structure tree's containers too.
    private static CosSnapshot Capture(PdfDocument document, PdfPage page, bool structure)
    {
        var more = new List<CosDictionary>();
        if (page.Resources is { } resources)
        {
            more.Add(resources);
            foreach (CosName key in (CosName[])[XObjectKey, FontKey, ExtGStateKey, PropertiesKey])
            {
                if (resources.TryGetValue(key, out CosObject? value) && document.Resolve(value) is CosDictionary dictionary)
                {
                    more.Add(dictionary);
                }
            }
        }

        CosSnapshot snapshot = StateEditStep.CapturePage(document, page, [.. more]);
        return structure ? CosSnapshot.Capture([.. snapshot.Containers, .. StructureContainers(document)]) : snapshot;
    }

    private bool ConfirmSigned(Func<bool> retry)
    {
        if (_signedConfirmed || !IsSigned)
        {
            return true;
        }

        if (_signedPending)
        {
            return false; // the warning is still open: no other change until it is answered
        }

        var e = new SignedDocumentEditingEventArgs(
            Session.Text("contentEditing.signed.title"), Session.Text("contentEditing.signed.message"), Session.Text("contentEditing.signed.confirm"));
        SignedDocumentEditing?.Invoke(this, e);
        if (e.Cancel)
        {
            return false;
        }

        if (e.PendingConfirmation is not { } pending)
        {
            _signedConfirmed = true;
            return true;
        }

        if (pending.IsCompleted)
        {
            _signedConfirmed = pending.IsCompletedSuccessfully && pending.Result;
            return _signedConfirmed;
        }

        _signedPending = true;
        _ = AwaitSignedAsync(pending, retry);
        return false;
    }

    /// <summary>Waits for the answer to the warning about a signed document, then makes the held change when it is yes.</summary>
    private async Task AwaitSignedAsync(Task<bool> pending, Func<bool> retry)
    {
        bool confirmed;
        try
        {
            confirmed = await pending.ConfigureAwait(true); // the UI thread's context: the change runs where every change runs
        }
#pragma warning disable CA1031 // a failed dialog is a no: the change is not made
        catch (Exception)
#pragma warning restore CA1031
        {
            confirmed = false;
        }
        finally
        {
            _signedPending = false;
        }

        if (confirmed && !Session.IsClosed)
        {
            _signedConfirmed = true;
            _ = retry();
        }
    }

    private static TextMatch? FindMatch(PdfPage page, ContentItem block)
    {
        TextPage text = page.ExtractText();
        SearchableText searchable = SearchableText.Create(text);
        if (block.TextStart < 0 || block.TextLength <= 0 || block.TextStart + block.TextLength > searchable.Text.Length)
        {
            return null;
        }

        string query = searchable.Text.Substring(block.TextStart, block.TextLength);
        foreach (TextMatch match in searchable.Find(new TextQuery(query).WithMatchCase().WithMatchDiacritics(), block.PageIndex))
        {
            if (match.TextStart == block.TextStart)
            {
                return match;
            }
        }

        return null;
    }

    private void Reselect(int pageIndex, ContentItemKind kind, PdfRectangle near)
    {
        ContentItem? best = null;
        double distance = double.MaxValue;
        foreach (ContentItem candidate in GetItems(pageIndex))
        {
            if (candidate.Kind != kind)
            {
                continue;
            }

            double d = Math.Abs(candidate.Bounds.Left - near.Left) + Math.Abs(candidate.Bounds.Bottom - near.Bottom)
                + Math.Abs(candidate.Bounds.Right - near.Right) + Math.Abs(candidate.Bounds.Top - near.Top);
            if (d < distance)
            {
                distance = d;
                best = candidate;
            }
        }

        _selected = best;
    }

    private ContentItem? SelectLast(int pageIndex, ContentItemKind kind)
    {
        ContentItem? last = null;
        foreach (ContentItem item in GetItems(pageIndex))
        {
            if (item.Kind == kind && (last is null || item.FirstOperator > last.FirstOperator))
            {
                last = item;
            }
        }

        _selected = last;
        return last;
    }

    private static PdfColor ToColor(PdfDeviceColor color) => color.Components switch
    {
        [double gray] => PdfColor.FromGray((float)gray),
        [double red, double green, double blue] => PdfColor.FromRgb((float)red, (float)green, (float)blue),
        [double cyan, double magenta, double yellow, double black] => PdfColor.FromCmyk((float)cyan, (float)magenta, (float)yellow, (float)black),
        _ => PdfColor.FromGray(0),
    };

    // ---- The pages' items ----

    private static PageItems Read(PdfPage page, int pageIndex, long version)
    {
        (ContentItem[] items, int operators) = Scan(page, pageIndex, version);
        int firstText = items.Length;
        while (firstText > 0 && items[firstText - 1].Kind == ContentItemKind.TextBlock)
        {
            firstText--;
        }

        return new PageItems(items, firstText, operators, version);
    }

    private bool IsCurrent(ContentItem item) =>
        Current(item.PageIndex) is { } page && item.Version == page.Version && Array.IndexOf(page.Items, item) >= 0;

    private PageItems? Current(int pageIndex) => TryGetCurrent(pageIndex, out PageItems? page) ? page : null;

    private bool TryGetCurrent(int pageIndex, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PageItems? page)
    {
        if (!_pages.TryGetValue(pageIndex, out page))
        {
            return false;
        }

        if (page.Version == Session.EditCount)
        {
            return true;
        }

        // The document changed (an annotation edit, an undo): the page is read again here, once.
        if (Session.IsClosed || (uint)pageIndex >= (uint)Session.Document.Pages.Count)
        {
            _pages.Remove(pageIndex);
            page = null;
            return false;
        }

        page = Read(Session.Document.Pages[pageIndex], pageIndex, Session.EditCount);
        _pages[pageIndex] = page;
        return true;
    }

    /// <summary>Reads a page the shell has not read yet, on the first press on it in the mode (a remote document's page needs <see cref="ReadPageAsync"/>).</summary>
    private void EnsureRead(int pageIndex)
    {
        if (!_pages.ContainsKey(pageIndex) && (uint)pageIndex < (uint)Session.PageCount && !Session.IsRemote && !Session.IsClosed)
        {
            _pages[pageIndex] = Read(Session.Document.Pages[pageIndex], pageIndex, Session.EditCount);
        }
    }

    private void CheckPage(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, Session.PageCount);
    }

    private static bool Contains(PdfRectangle rect, double x, double y) =>
        x >= rect.Left && x <= rect.Right && y >= rect.Bottom && y <= rect.Top;

    private void OnHistoryRestored()
    {
        // An undo or redo put back other content: the selection and an edit in place refer to what is gone.
        bool editing = _textEdit is not null;
        _textEdit = null;
        _editText = string.Empty;
        _selected = null;
        PointerCancel();
        if (editing)
        {
            EditingChanged?.Invoke(this, EventArgs.Empty);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        _pages.Clear();
        OnHistoryRestored();
    }

    private sealed record PageItems(ContentItem[] Items, int FirstText, int OperatorCount, long Version);
}
