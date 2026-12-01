using Broadside.Annotations;
using Broadside.Diagnostics;
using Broadside.Graphics;
using Broadside.Structure;

namespace Broadside.Layout.Flow;

/// <summary>
/// The paginator one <see cref="FlowDocument.Render"/> call runs: the current page, its canvas and content area, and a cursor moving
/// down from the top margin. Blocks ask it for room (<see cref="EnsureRoom"/>) before drawing a line and move the cursor
/// (<see cref="Advance"/>); it starts a page when a line would cross the bottom margin. Each page follows the current section's
/// <see cref="PageTemplate"/> (<see cref="StartSection"/>): <see cref="StartPage"/> paints its background and sets the body area,
/// and headers and footers are drawn at <see cref="Dispose"/> once the page count is known; tables (#177) use the same room and cursor calls per row.
/// Blocks nest (a list item holds paragraphs and lists): open blocks and parts form a stack that a page break ends innermost first
/// and begins again outermost first, and <see cref="PushIndent"/> narrows the content area for nested content on every page.
/// </summary>
internal sealed class FlowContext : IDisposable
{
    /// <summary>Slack for rounding when a line ends exactly at the bottom margin.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The height of a virtual page that never breaks.</summary>
    private const double Unbounded = 1e9;

    private readonly PdfDocument _document;
    private readonly FlowDocument _flow;
    private readonly List<PdfPage> _pages = [];
    private readonly List<object> _open = [];
    private readonly Stack<double> _indents = new();
    private Stack<double>? _rightIndents;
    private readonly List<ListMarker> _markers = [];
    private readonly FlowContext? _parent;
    private readonly double[]? _heights;
    private readonly int _drawPage;
    private readonly double _regionLeft;
    private readonly List<DecoratedPage> _templated = [];
    private List<PlacedFloat>? _floats;
    private List<FloatBlock>? _pendingFloats;
    private List<PageNote>? _pageNotes;
    private List<CarriedNote>? _carriedNotes;
    private List<double>? _usedHeights;
    private double _pageLeft;
    private double _bodyBottom;
    private double _pageRight;
    private readonly List<Diagnostic> _diagnostics;
    private readonly bool _measuring;
    private readonly FlowReferences? _references;
    private readonly FlowServices _services;
    private readonly bool _horizontalRegion;
    private FlowServices? _verticalServices;
    private bool _rotated;
    private PageTemplate _template;
    private bool _sectionStart = true;
    private bool _sectionHasContent;
    private int _section;
    private int _advancePage = -1;
    private int _measuredPages;
    private bool _measuredPageOpen;
    private PdfPage? _page;
    private PdfCanvas? _canvas;
    private int _virtualPage;
    private double _wordSpacing;
    private double _left;
    private double _right;
    private double _rightIndent;

    public FlowContext(PdfDocument document, FlowDocument flow)
        : this(document, flow, flow.Services, [])
    {
    }

    public FlowContext(PdfDocument document, FlowDocument flow, FlowServices services, List<Diagnostic> diagnostics)
    {
        _document = document;
        _flow = flow;
        _template = flow.Template;
        _services = services;
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// A paginator that resolves <paramref name="references"/> (anchors, links, page references): when <paramref name="measuring"/>, it
    /// only counts pages and places blocks, adding no page and drawing nothing, so a layout pass finds where the anchors land.
    /// </summary>
    public FlowContext(PdfDocument document, FlowDocument flow, FlowServices services, List<Diagnostic> diagnostics, FlowReferences? references, bool measuring)
        : this(document, flow, services, diagnostics)
    {
        _references = references;
        _measuring = measuring;
    }

    /// <summary>
    /// A region of <paramref name="parent"/> (a table cell): content laid out between <paramref name="left"/> and
    /// <paramref name="right"/> from <paramref name="top"/> down, on virtual pages whose content heights are
    /// <paramref name="heights"/> (the last repeating). Only virtual page <paramref name="drawPage"/> draws, on the parent's canvas
    /// at <paramref name="top"/>, and only while the parent draws; -1 draws nothing (measuring). A break moves to the next virtual
    /// page, never the parent's. A <paramref name="horizontal"/> region (a table cell, a column) lays its content out in horizontal
    /// lines even in a vertical section, where it turns with the page as a block; other regions write as their parent does.
    /// </summary>
    public FlowContext(FlowContext parent, double left, double right, double top, double[] heights, int drawPage, bool horizontal = false)
    {
        _parent = parent;
        _document = parent._document;
        _flow = parent._flow;
        _template = parent._template;
        _services = parent._services;
        _horizontalRegion = horizontal;
        _diagnostics = parent._diagnostics;
        _references = parent._references;
        _heights = heights;
        _drawPage = drawPage;
        _regionLeft = left;
        Left = left;
        Right = right;
        Top = top;
        Bottom = top - heights[0];
        CursorY = top;
        ContentBottom = top;
    }

    /// <summary>
    /// The replaceable layout steps. In vertical writing (<see cref="Vertical"/>) the shaper measures upright East Asian text by its
    /// vertical advances (<see cref="VerticalTextShaper"/>).
    /// </summary>
    public FlowServices Services => Vertical ? _verticalServices ??= _services with { Shaper = new VerticalTextShaper(_services.Shaper) } : _services;

    /// <summary>
    /// True when lines are written as vertical columns: in a section whose template is vertical, outside horizontal regions (table cells,
    /// columns). The content area is then in the turned space of <see cref="Rotated"/>.
    /// </summary>
    public bool Vertical => _parent is null ? _template.IsVertical : !_horizontalRegion && _parent.Vertical;

    /// <summary>
    /// True when the current page's body is drawn in turned space: x runs down the page (x = −y on the page) and y runs from the right edge
    /// leftward (y = x on the page), so horizontal layout there writes top-to-bottom columns placed right to left (ISO 32000-2 §8.3.4,
    /// a <c>cm</c> of <c>[0 −1 1 0 0 0]</c>). <see cref="ToPage(PdfRectangle)"/> maps its coordinates back to default user space.
    /// </summary>
    public bool Rotated => _parent?.Rotated ?? _rotated;

    /// <summary>A rectangle of the content area's space in default user space, for annotations, destinations and bounding boxes.</summary>
    public PdfRectangle ToPage(PdfRectangle area) => Rotated ? new PdfRectangle(area.Bottom, -area.Right, area.Top, -area.Left) : area;

    /// <summary>A point of the content area's space in default user space.</summary>
    public (double X, double Y) ToPage(double x, double y) => Rotated ? (y, -x) : (x, y);

    /// <summary>What the layout found worth reporting, shared by a context and its regions.</summary>
    public List<Diagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// The natural language content inherits here (ISO 32000-2 §14.9.2): the innermost open block or part that has one, then the
    /// region's parent, then the flow's tagging language.
    /// </summary>
    public string? Language
    {
        get
        {
            for (int index = _open.Count - 1; index >= 0; index--)
            {
                string? language = _open[index] switch
                {
                    FlowBlock block => block.Language,
                    FlowPart part => part.Language,
                    _ => null,
                };
                if (language is not null)
                {
                    return language;
                }
            }

            return _parent is not null ? _parent.Language : _flow.Tagging?.Language;
        }
    }

    /// <summary>Adds a diagnostic unless one with the same code and message is already recorded (layout passes repeat).</summary>
    public void ReportOnce(DiagnosticCode code, string message)
    {
        foreach (Diagnostic diagnostic in _diagnostics)
        {
            if (diagnostic.Code == code.Name && diagnostic.Message == message)
            {
                return;
            }
        }

        _diagnostics.Add(new Diagnostic(code.Name, code.DefaultSeverity, message));
    }

    /// <summary>The lowest the cursor has been after placed content (<see cref="Advance"/>); <see cref="Top"/> before any.</summary>
    public double ContentBottom { get; private set; }

    /// <summary>The virtual page of the first <see cref="Advance"/> since <see cref="WatchAdvance"/>, or -1 when none happened yet.</summary>
    public int FirstAdvancePage => _advancePage;

    /// <summary>The pages created so far, in order.</summary>
    public IReadOnlyList<PdfPage> Pages => _parent?.Pages ?? _pages;

    /// <summary>The number of pages started so far (virtual pages in a region): changes exactly when a page breaks.</summary>
    public int PageCount => _parent is null ? (_measuring ? _measuredPages : _pages.Count) : _virtualPage + 1;

    /// <summary>True when what blocks draw now lands on a page: at the root unless measuring, on its drawn virtual page in a region.</summary>
    public bool Drawing => _parent is null ? !_measuring : _virtualPage == _drawPage && _parent.Drawing;

    /// <summary>True when what blocks place now is where it lands on the page (drawn or, in a measuring pass, would be drawn).</summary>
    public bool Placing => _parent is null || (_virtualPage == _drawPage && _parent.Placing);

    /// <summary>The anchors, links and page references of the flow, or null when it has none.</summary>
    public FlowReferences? References => _references;

    /// <summary>The number of the flow's page that content placed now lands on, from 1.</summary>
    public int PageNumber => _parent?.PageNumber ?? PageCount;

    /// <summary>The content height of the page a break would start next.</summary>
    public double NextPageHeight
    {
        get
        {
            if (_parent is not null)
            {
                return HeightOf(_virtualPage + 1);
            }

            if (_template.IsVertical)
            {
                PageSetup setup = _template.Setup;
                return setup.Width - setup.Margins.Right - setup.Margins.Left;
            }

            (double bottom, double top) = _template.BodyFor(PageCount + 1, !PageOpen && _sectionStart);
            return top - bottom;
        }
    }

    /// <summary>True when content placed on the first page of a region crossed its bottom (it did not fit there).</summary>
    public bool OverflowedFirstPage { get; private set; }

    /// <summary>The canvas of the current page; starts the first page when none is open.</summary>
    public PdfCanvas Canvas
    {
        get
        {
            if (_parent is not null)
            {
                return _parent.Canvas;
            }

            EnsurePage();
            return _canvas!;
        }
    }

    /// <summary>The current page; starts the first page when none is open.</summary>
    public PdfPage Page
    {
        get
        {
            if (_parent is not null)
            {
                return _parent.Page;
            }

            EnsurePage();
            return _page!;
        }
    }

    /// <summary>The top edge of the content area.</summary>
    public double Top { get; private set; }

    /// <summary>The sum of the open indents (<see cref="PushIndent"/>): how far <see cref="Left"/> is inside the left margin.</summary>
    public double Indent { get; private set; }

    /// <summary>True while a list marker waits for the first line of its item.</summary>
    public bool HasPendingMarkers => _markers.Count > 0;

    /// <summary>The left edge of the content area, moved right past a left float beside the cursor (<see cref="AddFloat"/>).</summary>
    public double Left
    {
        get => _floats is not { Count: > 0 } ? _left : _left + FloatInset(FloatSide.Left);
        private set => _left = value;
    }

    /// <summary>The right edge of the content area, moved left past a right float beside the cursor (<see cref="AddFloat"/>).</summary>
    public double Right
    {
        get => _floats is not { Count: > 0 } ? _right : _right - FloatInset(FloatSide.Right);
        private set => _right = value;
    }

    /// <summary>The bottom edge of the content area.</summary>
    public double Bottom { get; private set; }

    /// <summary>The width of the content area.</summary>
    public double Width => Right - Left;

    /// <summary>The y coordinate of the cursor: the top of the next line.</summary>
    public double CursorY { get; private set; }

    /// <summary>True when nothing has been placed on the current page yet (or no page is open), so space above is dropped.</summary>
    public bool AtPageTop { get; private set; } = true;

    /// <summary>The word spacing (<c>Tw</c>) the current page's content stream has set; 0 at the start of each page.</summary>
    public double WordSpacing
    {
        get => _parent?.WordSpacing ?? _wordSpacing;
        set
        {
            if (_parent is not null)
            {
                _parent.WordSpacing = value;
            }
            else
            {
                _wordSpacing = value;
            }
        }
    }

    /// <summary>
    /// Starts a block: its portions on each page are reported to the structure sink, and where it starts is recorded when it is an
    /// anchor (<see cref="FlowReferences"/>). Blocks nest inside open blocks and parts.
    /// </summary>
    public void BeginBlock(FlowBlock block)
    {
        if (_references is not null && Placing && _references.Tracks(block))
        {
            // An anchor needs a page, even for a block that has drawn nothing yet (a list before its first line).
            EnsurePage();
            (double x, double y) = ToPage(Left, CursorY);
            _references.Place(block, PageNumber, Drawing ? Page : null, x, y);
        }

        if (Vertical && block is Table or GridBlock or ColumnsBlock or ImageBlock or DrawingBlock)
        {
            ReportVerticalBlock();
        }

        _open.Add(block);
        if (Live)
        {
            Begin(block);
        }
    }

    /// <summary>Records that a block of a vertical section is laid out horizontally and turned with the page as a block (Information).</summary>
    public void ReportVerticalBlock() =>
        ReportOnce(Broadside.Diagnostics.LayoutDiagnostics.VerticalBlockRotated, "A table, grid, columns, image or drawing in a vertical section was laid out horizontally and turned with the columns as a block.");

    /// <summary>Ends the innermost open block.</summary>
    public void EndBlock()
    {
        if (_open.Count > 0 && _open[^1] is FlowBlock)
        {
            if (Live)
            {
                End(_open[^1]);
            }

            _open.RemoveAt(_open.Count - 1);
        }
    }

    /// <summary>Starts a part inside the innermost open block or part (a list item, label or body, or an inline element).</summary>
    public void BeginPart(FlowPart part)
    {
        _open.Add(part);
        if (Live)
        {
            Begin(part);
        }
    }

    /// <summary>Ends the innermost open part.</summary>
    public void EndPart()
    {
        if (_open.Count > 0 && _open[^1] is FlowPart)
        {
            if (Live)
            {
                End(_open[^1]);
            }

            _open.RemoveAt(_open.Count - 1);
        }
    }

    /// <summary>Reports an annotation added for <paramref name="part"/> to the structure sink.</summary>
    public void AddAnnotation(FlowPart part, PdfAnnotation annotation) => Services.Structure?.AddAnnotation(part, annotation, null);

    /// <summary>
    /// Reports an annotation on <paramref name="page"/> for <paramref name="part"/> to the structure sink: the open block or part itself
    /// (a form field's widget), or its child (a link over a run).
    /// </summary>
    public void AddAnnotation(FlowPart part, PdfAnnotation annotation, PdfPage page) => Services.Structure?.AddAnnotation(part, annotation, page);

    /// <summary>The document the flow renders into.</summary>
    public PdfDocument Document => _document;

    /// <summary>Narrows the content area by <paramref name="amount"/> on the left, on this page and the next, until <see cref="PopIndent"/>.</summary>
    public void PushIndent(double amount)
    {
        _indents.Push(amount);
        Indent += amount;
        _left += amount;
    }

    /// <summary>Narrows the content area by <paramref name="amount"/> on the right, on this page and the next, until <see cref="PopRightIndent"/>.</summary>
    public void PushRightIndent(double amount)
    {
        (_rightIndents ??= new()).Push(amount);
        _rightIndent += amount;
        _right -= amount;
    }

    /// <summary>Undoes the last <see cref="PushRightIndent"/>.</summary>
    public void PopRightIndent()
    {
        double amount = _rightIndents!.Pop();
        _rightIndent -= amount;
        _right += amount;
    }

    /// <summary>Gets whether this is a region of another context (a table cell, a column, a float or a footnote).</summary>
    public bool IsRegion => _parent is not null;

    /// <summary>Undoes the last <see cref="PushIndent"/>.</summary>
    public void PopIndent()
    {
        double amount = _indents.Pop();
        Indent -= amount;
        _left -= amount;
    }

    /// <summary>Queues a list marker to be drawn on the first line placed from now on (<see cref="PlaceMarkers"/>).</summary>
    public void AddMarker(ListMarker marker) => _markers.Add(marker);

    /// <summary>
    /// Draws the queued list markers on the line whose baseline is <paramref name="baseline"/>: each right-aligned to its gap before
    /// the content edge of its item, as a <c>Lbl</c> part. Blocks call it before beginning themselves at their first line.
    /// </summary>
    public void PlaceMarkers(double baseline)
    {
        if (_markers.Count == 0)
        {
            return;
        }

        if (!Drawing)
        {
            _markers.Clear();
            return;
        }

        PdfCanvas canvas = Canvas;
        double margin = Left - Indent;
        foreach (ListMarker marker in _markers)
        {
            TextStyle style = marker.Style;
            ShapedRun shaped = Services.Shaper.Shape(marker.Text, style);
            double right = margin + marker.Indent - marker.Gap;
            BeginPart(new FlowPart("Lbl", marker.Item, null));
            canvas.BeginText();
            canvas.SetFont(style.Font, style.FontSize);
            if (WordSpacing != 0)
            {
                canvas.SetWordSpacing(0);
                WordSpacing = 0;
            }

            if (style.Color is { } color)
            {
                canvas.SetFillColor(color);
            }

            canvas.SetTextMatrix(new Matrix(1, 0, 0, 1, right - Services.Shaper.Measure(marker.Text, style), baseline));
            canvas.ShowText(shaped.Glyphs, shaped.Adjustments);
            canvas.EndText();
            if (style.Color is not null)
            {
                canvas.SetFillColor(PdfColor.FromGray(0));
            }

            EndPart();
        }

        _markers.Clear();
    }

    /// <summary>Draws the queued list markers beside content whose top is at the cursor (an image), baselines at their ascent below it.</summary>
    public void PlaceMarkersAtTop()
    {
        if (_markers.Count == 0)
        {
            return;
        }

        double ascent = 0;
        foreach (ListMarker marker in _markers)
        {
            ascent = Math.Max(ascent, marker.Style.Ascent);
        }

        PlaceMarkers(CursorY - ascent);
    }

    /// <summary>Moves the cursor down by <paramref name="space"/> unless at the top of a page, where space is dropped.</summary>
    public void AddSpace(double space)
    {
        if (!AtPageTop)
        {
            CursorY -= space;
        }
    }

    /// <summary>Starts a new page when <paramref name="height"/> below the cursor would cross the bottom margin (never on an empty page).</summary>
    public void EnsureRoom(double height)
    {
        EnsurePage();
        if (!AtPageTop && CursorY - height < Bottom - Tolerance)
        {
            BreakPage();
        }
    }

    /// <summary>Moves the cursor down past placed content.</summary>
    public void Advance(double height)
    {
        EnsurePage();
        CursorY -= height;
        AtPageTop = false;
        _sectionHasContent = true;
        ContentBottom = Math.Min(ContentBottom, CursorY);
        if (_advancePage == -2)
        {
            _advancePage = _virtualPage;
        }

        if (_parent is not null && _virtualPage == 0 && CursorY < Bottom - Tolerance)
        {
            OverflowedFirstPage = true;
        }
    }

    /// <summary>Finishes the current page and starts the next, carrying the open block over.</summary>
    public void BreakPage()
    {
        if (_parent is not null)
        {
            if (Drawing)
            {
                for (int index = _open.Count - 1; index >= 0; index--)
                {
                    End(_open[index]);
                }
            }

            (_usedHeights ??= []).Add(Top - ContentBottom);
            _virtualPage++;
            _floats?.Clear();
            Left = _regionLeft + Indent;
            Bottom = Top - HeightOf(_virtualPage);
            CursorY = Top;
            ContentBottom = Top;
            AtPageTop = true;
            if (Drawing)
            {
                BeginOpen();
            }

            return;
        }

        if (Live)
        {
            for (int index = _open.Count - 1; index >= 0; index--)
            {
                End(_open[index]);
            }
        }

        FinishPage();
        StartPage();
        PlacePendingFloats();
        BeginOpen();
    }

    /// <summary>
    /// Records a float placed from <paramref name="top"/> down to <paramref name="bottom"/> on the current page: until the cursor passes its
    /// bottom, <see cref="Left"/> (a left float) or <see cref="Right"/> (a right float) is moved in by <paramref name="inset"/>, so the
    /// lines that follow flow beside it.
    /// </summary>
    public void AddFloat(FloatSide side, double inset, double top, double bottom)
    {
        (_floats ??= []).Add(new PlacedFloat(side, inset, top, bottom));
        _sectionHasContent = true;
        ContentBottom = Math.Min(ContentBottom, bottom);
        if (_parent is not null && _virtualPage == 0 && bottom < Bottom - Tolerance)
        {
            OverflowedFirstPage = true;
        }
    }

    /// <summary>The lowest bottom of the floats on <paramref name="side"/> (either side when null) still beside the cursor, or the cursor when there are none.</summary>
    public double FloatBottom(FloatSide? side)
    {
        double bottom = CursorY;
        if (_floats is null)
        {
            return bottom;
        }

        foreach (PlacedFloat placed in _floats)
        {
            if ((side is null || placed.Side == side) && placed.Bottom < bottom - Tolerance)
            {
                bottom = placed.Bottom;
            }
        }

        return bottom;
    }

    /// <summary>Moves the cursor below the floats on <paramref name="side"/> (either side when null) still beside it.</summary>
    public void ClearFloats(FloatSide? side = null)
    {
        double bottom = FloatBottom(side);
        if (bottom < CursorY - Tolerance)
        {
            Advance(CursorY - bottom);
        }
    }

    /// <summary>Gets whether a float waits for the next page (<see cref="DeferFloat"/>).</summary>
    public bool HasPendingFloats => _pendingFloats is { Count: > 0 };

    /// <summary>
    /// Moves <paramref name="block"/> to the top of the next page, where it is placed when the page starts: what follows it fills the
    /// rest of this page. Its structure element is reserved here, so tagged output reads it where it was declared.
    /// </summary>
    public void DeferFloat(FloatBlock block)
    {
        (_pendingFloats ??= []).Add(block);
        if (Live)
        {
            Services.Structure?.Reserve(block.StructureType, block, block.Language);
        }
    }

    /// <summary>The inset of the floats on <paramref name="side"/> beside the cursor: the widest whose top is at or below it and whose bottom is below it.</summary>
    private double FloatInset(FloatSide side)
    {
        double inset = 0;
        if (_floats is null)
        {
            return inset;
        }

        foreach (PlacedFloat placed in _floats)
        {
            if (placed.Side == side && CursorY > placed.Bottom + Tolerance && CursorY <= placed.Top + Tolerance)
            {
                inset = Math.Max(inset, placed.Inset);
            }
        }

        return inset;
    }

    /// <summary>
    /// Reserves room at the foot of the page for the notes <paramref name="notes"/> of a line <paramref name="lineAdvance"/> tall about to be
    /// placed at the cursor. Returns false when the page broke first because they do not fit below it but fit on the next page (the line
    /// moves there with them). Notes that fit nowhere start here and continue on the next pages. In a region (a table cell, a column, a
    /// float) the notes go to the foot of the root's page without moving anything.
    /// </summary>
    public bool ReserveFootnotes(List<Footnote> notes, double lineAdvance)
    {
        if (_references is null)
        {
            return true;
        }

        if (_parent is not null)
        {
            if (Placing)
            {
                Root.AddNotes(notes);
            }

            return true;
        }

        EnsurePage();
        double separator = _pageNotes is not { Count: > 0 } ? NoteSeparatorHeight : 0;
        var heights = new double[notes.Count];
        double total = separator;
        for (int index = 0; index < notes.Count; index++)
        {
            heights[index] = MeasureNote(_references.NoteOf(notes[index]), [Unbounded]).Parts[0];
            total += heights[index];
        }

        // The notes of a page take at most half its body, so a long note leaves room for the text that cites it.
        double limit = (Top - _bodyBottom) / 2;
        double area = limit - (Bottom - _bodyBottom);
        if (CursorY - lineAdvance - total >= Bottom - Tolerance && total <= area + Tolerance && _carriedNotes is not { Count: > 0 })
        {
            for (int index = 0; index < notes.Count; index++)
            {
                AddPageNote(new PageNote(_references.NoteOf(notes[index]), [Unbounded], 0, heights[index]));
            }

            return true;
        }

        if (!AtPageTop && total <= (NextPageHeight / 2) + Tolerance)
        {
            BreakPage();
            return false;
        }

        // Too long for the foot of any page: as much as fits here, the rest at the foot of the next pages.
        double room = Math.Min(CursorY - lineAdvance - Bottom, area) - separator;
        limit = NextPageHeight / 2;
        for (int index = 0; index < notes.Count; index++)
        {
            FootnoteBody body = _references.NoteOf(notes[index]);
            if (_carriedNotes is not { Count: > 0 } && heights[index] <= room + Tolerance)
            {
                AddPageNote(new PageNote(body, [Unbounded], 0, heights[index]));
                room -= heights[index];
                continue;
            }

            NoteMeasure split = _carriedNotes is not { Count: > 0 } && room > Tolerance ? MeasureNote(body, [room, limit]) : default;
            if (split.Parts is null || split.Overflowed || split.Parts[0] <= Tolerance)
            {
                // Not one line of it fits here: all of it goes to the next page.
                NoteMeasure whole = MeasureNote(body, [limit]);
                (_carriedNotes ??= []).Add(new CarriedNote(body, [limit], whole.Parts));
                continue;
            }

            double[] regions = [room, limit];
            AddPageNote(new PageNote(body, regions, 0, split.Parts[0]));
            room = 0;
            if (split.Parts.Length > 1)
            {
                (_carriedNotes ??= []).Add(new CarriedNote(body, regions, split.Parts) { Next = 1 });
                if (Drawing)
                {
                    Diagnostics.Add(new Diagnostic(
                        LayoutDiagnostics.FootnoteSplit.Name,
                        LayoutDiagnostics.FootnoteSplit.DefaultSeverity,
                        $"Footnote {_references.FootnoteNumber(notes[index])} on page {PageNumber} is too long for the foot of the page; it continues at the foot of the next page."));
                }
            }
        }

        return true;
    }

    /// <summary>
    /// After the line citing <paramref name="notes"/> is placed (its left edge at <paramref name="left"/>): records the markers' anchors, and
    /// adds the notes' <c>FENote</c> elements to the structure right after the citing paragraph.
    /// </summary>
    public void CiteFootnotes(List<Footnote> notes, double left)
    {
        if (_references is null || !Placing)
        {
            return;
        }

        foreach (Footnote footnote in notes)
        {
            _references.PlaceFootnoteReference(footnote, PageNumber, Drawing ? Page : null, left, CursorY);
            if (Drawing)
            {
                FootnoteBody body = _references.NoteOf(footnote);
                Services.Structure?.Reserve(body.StructureType, body, body.Language);
            }
        }
    }

    /// <summary>The context at the root of this one: the one with pages.</summary>
    private FlowContext Root => _parent?.Root ?? this;

    /// <summary>The space above the notes of a page: a gap, the separator rule in its middle.</summary>
    private const double NoteSeparatorHeight = 12;

    /// <summary>Adds notes cited from a region to the foot of the current page, whether or not they fit.</summary>
    private void AddNotes(List<Footnote> notes)
    {
        EnsurePage();
        foreach (Footnote footnote in notes)
        {
            FootnoteBody body = _references!.NoteOf(footnote);
            AddPageNote(new PageNote(body, [Unbounded], 0, MeasureNote(body, [Unbounded]).Parts[0]));
        }
    }

    /// <summary>Adds a note to the foot of the current page and raises the bottom of the content area above it (and the separator, for the first).</summary>
    private void AddPageNote(PageNote note)
    {
        Bottom += (_pageNotes is not { Count: > 0 } ? NoteSeparatorHeight : 0) + note.Height;
        (_pageNotes ??= []).Add(note);
    }

    /// <summary>Places the next part of each note continued from the page before at the foot of the page just started.</summary>
    private void PlaceCarriedNotes()
    {
        if (_carriedNotes is null)
        {
            return;
        }

        for (int index = 0; index < _carriedNotes.Count; index++)
        {
            CarriedNote carried = _carriedNotes[index];
            AddPageNote(new PageNote(carried.Body, carried.Heights, carried.Next, carried.Parts[carried.Next]));
            if (++carried.Next >= carried.Parts.Length)
            {
                _carriedNotes.RemoveAt(index--);
            }
        }
    }

    /// <summary>Lays a note out without drawing, the width of the page's content area, on virtual pages of <paramref name="heights"/>: the height of each part, and whether its first line overflowed.</summary>
    private NoteMeasure MeasureNote(FootnoteBody body, double[] heights)
    {
        using var region = new FlowContext(this, _pageLeft, _pageRight, 0, heights, -1);
        body.LayOut(region);
        region.ClearFloats();
        List<double> parts = region._usedHeights ?? [];
        parts.Add(region.Top - region.ContentBottom);
        return new NoteMeasure([.. parts], region.OverflowedFirstPage);
    }

    /// <summary>Draws (or, measuring, places) the notes at the foot of the current page below the separator rule, and forgets them.</summary>
    private void LayOutPageNotes()
    {
        if (_pageNotes is not { Count: > 0 })
        {
            return;
        }

        // The bottom was raised by the separator and the notes: their area starts there.
        double y = Bottom;
        double rule = _references?.FootnoteStyle.Separator.ToPoints() ?? 0;
        if (Drawing && rule > 0)
        {
            BeginPart(new FlowPart("Artifact", PdfArtifactType.Layout, null));
            PdfCanvas canvas = Canvas;
            canvas.SaveState();
            canvas.SetLineWidth(0.5);
            canvas.SetStrokeColor(PdfColor.FromGray(0));
            canvas.MoveTo(_pageLeft, y - (NoteSeparatorHeight / 2));
            canvas.LineTo(Math.Min(_pageRight, _pageLeft + rule), y - (NoteSeparatorHeight / 2));
            canvas.Stroke();
            canvas.RestoreState();
            EndPart();
        }

        y -= NoteSeparatorHeight;
        PageNote[] notes = [.. _pageNotes];
        _pageNotes.Clear();
        foreach (PageNote note in notes)
        {
            using (var region = new FlowContext(this, _pageLeft, _pageRight, y, note.Heights, note.Fragment))
            {
                note.Body.LayOut(region);
            }

            y -= note.Height;
        }
    }

    /// <summary>Gives the floats moved past the last line of the flow their page; the flow calls it after its last block.</summary>
    public void FlushPendingFloats()
    {
        while (PageOpen && (_pendingFloats is { Count: > 0 } || _carriedNotes is { Count: > 0 }))
        {
            BreakPage();
        }
    }

    /// <summary>Places the floats moved to this page at its top, in the order they were declared.</summary>
    private void PlacePendingFloats()
    {
        if (_pendingFloats is not { Count: > 0 })
        {
            return;
        }

        FloatBlock[] pending = [.. _pendingFloats];
        _pendingFloats.Clear();
        foreach (FloatBlock block in pending)
        {
            block.PlaceAtTop(this);
        }
    }

    /// <summary>Makes <paramref name="template"/> the template of the pages from here on, breaking to a new page when one is open.</summary>
    public void StartSection(PageTemplate template)
    {
        _template = template;
        _sectionStart = true;
        _sectionHasContent = false;
        _section++;
        if (PageOpen)
        {
            BreakPage();
        }
    }

    /// <summary>Finishes the last page, then draws every page's header and footer now that the page count is known.</summary>
    public void Dispose()
    {
        if (_parent is not null)
        {
            return;
        }

        while (_open.Count > 0)
        {
            if (_open[^1] is FlowBlock)
            {
                EndBlock();
            }
            else
            {
                EndPart();
            }
        }

        FinishPage();
        PageDecorations.DrawHeadersAndFooters(_templated, _services.Shaper, _diagnostics, _document);
    }

    /// <summary>
    /// A <see cref="PageBreak"/>: ends the page, so what follows starts on a new one. Nothing happens before the first content of the
    /// flow or of a section (which starts on a new page anyway) or inside a region (a table cell or a column); a break right after
    /// another leaves a blank page.
    /// </summary>
    public void BreakPageExplicitly()
    {
        if (_parent is not null || !_sectionHasContent)
        {
            return;
        }

        BreakPage();
    }

    /// <summary>Starts recording the virtual page of the next <see cref="Advance"/> in <see cref="FirstAdvancePage"/>.</summary>
    public void WatchAdvance() => _advancePage = -2;

    /// <summary>
    /// Lays <paramref name="blocks"/> out in order, honouring <see cref="FlowBlock.KeepWithNext"/>: before each chain of blocks kept with
    /// the next, the page breaks when the chain and the first line of the block after it do not fit below the cursor but fit on a new page.
    /// </summary>
    public void LayOutBlocks(IReadOnlyList<FlowBlock> blocks)
    {
        int kept = 0;
        for (int index = 0; index < blocks.Count; index++)
        {
            if (index >= kept && blocks[index].KeepWithNext)
            {
                kept = KeepWithNext(blocks, index, blocks.Count);
            }

            blocks[index].LayOut(this);
        }
    }

    /// <summary>
    /// Breaks the page before the chain of blocks kept with the next that starts at <paramref name="start"/> when the chain and the first
    /// line of the block after it do not fit below the cursor but fit on a new page. Returns the index after the chain.
    /// </summary>
    public int KeepWithNext(IReadOnlyList<FlowBlock> blocks, int start, int end)
    {
        int next = start;
        while (next < end && blocks[next].KeepWithNext)
        {
            next++;
        }

        if (next >= end || AtPageTop)
        {
            return next;
        }

        double fresh = NextPageHeight;
        if (!ChainFits(blocks, start, next, [CursorY - Bottom, fresh], continuing: true) && ChainFits(blocks, start, next, [fresh, fresh], continuing: false))
        {
            BreakPage();
        }

        return next;
    }

    /// <summary>
    /// Lays <paramref name="blocks"/> out without drawing and returns the height they take from the cursor on one page, whatever its
    /// size: from the top of a page (space before the first block dropped) when <paramref name="continuing"/> is false, else below content.
    /// </summary>
    public double MeasureHeight(IReadOnlyList<FlowBlock> blocks, bool continuing)
    {
        using var region = new FlowContext(this, Left, Right, 0, [Unbounded], -1);
        if (continuing)
        {
            region.Advance(0);
        }

        foreach (FlowBlock block in blocks)
        {
            block.LayOut(region);
        }

        return -region.ContentBottom;
    }

    /// <summary>
    /// Lays blocks out without drawing from the cursor on virtual pages of <paramref name="heights"/>: true when every block from
    /// <paramref name="start"/> to <paramref name="next"/> stays on the first page and the first line of the block at <paramref name="next"/>
    /// lands there too.
    /// </summary>
    private bool ChainFits(IReadOnlyList<FlowBlock> blocks, int start, int next, double[] heights, bool continuing)
    {
        using var region = new FlowContext(this, Left, Right, 0, heights, -1);
        if (continuing)
        {
            region.Advance(0);
        }

        for (int index = start; index < next; index++)
        {
            blocks[index].LayOut(region);
            if (region.PageCount > 1 || region.OverflowedFirstPage)
            {
                return false;
            }
        }

        region.WatchAdvance();
        blocks[next].LayOut(region);
        // A next block that places nothing (a spacer) cannot be separated from.
        return region.FirstAdvancePage <= 0 && !region.OverflowedFirstPage;
    }

    /// <summary>True when structure hooks fire now: a page is open at the root, or this region draws.</summary>
    private bool Live => _parent is null ? _page is not null : Drawing;

    /// <summary>True when a page (a counted one, when measuring) is open at the root.</summary>
    private bool PageOpen => _page is not null || _measuredPageOpen;

    private double HeightOf(int virtualPage) => _heights![Math.Min(virtualPage, _heights.Length - 1)];

    private void EnsurePage()
    {
        if (_parent is null && !PageOpen)
        {
            StartPage();
            BeginOpen();
        }
    }

    private void BeginOpen()
    {
        foreach (object open in _open)
        {
            Begin(open);
        }
    }

    private void Begin(object open)
    {
        if (open is FlowBlock block)
        {
            Services.Structure?.BeginBlock(block, Page, Canvas);
        }
        else
        {
            Services.Structure?.BeginPart((FlowPart)open, Page, Canvas);
        }
    }

    private void End(object open)
    {
        if (open is FlowBlock block)
        {
            Services.Structure?.EndBlock(block, Page, Canvas);
        }
        else
        {
            Services.Structure?.EndPart((FlowPart)open, Page, Canvas);
        }
    }

    /// <summary>
    /// Appends a page of the current template, opens its canvas and paints the template's background and watermark first; the body
    /// area is the margins moved in past the page's header and footer, which are drawn after the last page.
    /// </summary>
    private void StartPage()
    {
        PageSetup setup = _template.Setup;
        bool first = _sectionStart;
        _sectionStart = false;
        if (_measuring)
        {
            _measuredPages++;
            _measuredPageOpen = true;
        }
        else
        {
            _page = _document.Pages.Add(new PdfRectangle(0, 0, setup.Width, setup.Height));
            _pages.Add(_page);
            _templated.Add(new DecoratedPage(_page, _template, first, _section));
            _canvas = _page.CreateCanvas();
            PageDecorations.DrawBackground(_canvas, _template, _services.Shaper);
        }

        (double bottom, double top) = _template.BodyFor(PageCount, first);
        _floats?.Clear();
        _rotated = _template.IsVertical;
        if (_rotated)
        {
            // Vertical writing: the body is laid out in turned space (ToPage), columns down the page from its right edge leftward.
            _canvas?.SaveState();
            _canvas?.Transform(new Matrix(0, -1, 1, 0, 0, 0));
            Left = -top + Indent;
            Right = -bottom - _rightIndent;
            Top = setup.Width - setup.Margins.Right;
            Bottom = setup.Margins.Left;
        }
        else
        {
            Left = setup.Margins.Left + Indent;
            Right = setup.Width - setup.Margins.Right - _rightIndent;
            Bottom = bottom;
            Top = top;
        }

        CursorY = Top;
        ContentBottom = Top;
        AtPageTop = true;
        WordSpacing = 0;
        _pageLeft = setup.Margins.Left;
        _bodyBottom = Bottom;
        _pageRight = setup.Width - setup.Margins.Right;
        PlaceCarriedNotes();
    }

    /// <summary>Lays out the notes at the foot of the current page, then closes its canvas.</summary>
    private void FinishPage()
    {
        if (PageOpen)
        {
            LayOutPageNotes();
        }

        if (_rotated)
        {
            _canvas?.RestoreState();
            _rotated = false;
        }

        _canvas?.Dispose();
        _canvas = null;
        _page = null;
        _measuredPageOpen = false;
    }
}

/// <summary>
/// A label waiting for the first line of its owner (a list item, or a footnote at the page foot): its text and style, the indent of the
/// owner's content from the left margin, and the gap between the label's right edge and that content edge.
/// </summary>
internal readonly record struct ListMarker(object Item, string Text, TextStyle Style, double Indent, double Gap);

/// <summary>What laying a note out without drawing found: the height of each part (one per virtual page), and whether its first line overflowed.</summary>
internal readonly record struct NoteMeasure(double[] Parts, bool Overflowed);

/// <summary>A float on the current page: its side, how far it moves the content edge in (its width and gap), and its top and bottom.</summary>
internal readonly record struct PlacedFloat(FloatSide Side, double Inset, double Top, double Bottom);

/// <summary>A page a template decorates once the page count is known: the template, whether it is the first page of its section, and the section's index.</summary>
internal readonly record struct DecoratedPage(PdfPage Page, PageTemplate Template, bool First, int Section);
