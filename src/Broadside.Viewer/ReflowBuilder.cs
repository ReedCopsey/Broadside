using System.Text;
using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Layout;
using Broadside.Text;

namespace Broadside.Viewer;

/// <summary>
/// Turns one page's layout tree into reading-mode blocks (issue #693): headings, paragraphs, list items, tables, figures, captions
/// and notes in the tree's order, each with its words, their emphasis and links.
/// </summary>
/// <remarks>
/// ISO 32000-2 §14.8.2.5.1 (logical content order), §14.8.4 (the standard structure types), §14.8.4.7 (inline-level elements: <c>Span</c>,
/// <c>Link</c>), §9.8 (font descriptors), §12.5.6.5 and §12.6.4.8 (links and URI actions), §14.9.2 and §14.9.3 (<c>Lang</c>, <c>Alt</c>).
/// Reads only the tree: the glyphs its page already holds, their fonts and the nodes' annotations. The inline walk follows the core's
/// serializers (<c>LayoutInlines</c>, which the viewer cannot see): a node's content is its children and the runs of its own glyphs
/// between them; a run's words come from the page text's words, cut where a child starts or ends. Not thread-safe: one per page.
/// </remarks>
internal sealed class ReflowBuilder
{
    private readonly int _pageIndex;
    private readonly ReflowOptions _options;
    private readonly List<ReflowBlock> _blocks = [];
    private readonly Dictionary<PdfFont, (bool Bold, bool Italic)> _fonts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<LayoutNode, Link?> _links = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfPage, List<(PdfRectangle Area, Link Link)>> _areas = new(ReferenceEqualityComparer.Instance);
    private readonly StringBuilder _text = new();
    private readonly List<ReflowSpan> _spans = [];
    private readonly List<LayoutNode> _pendingNotes = [];
    private readonly List<LayoutNode> _pendingFigures = [];

    // The block being written.
    private ReflowBlockKind _kind;
    private int _level;
    private string? _language;
    private PdfRectangle? _bounds;

    // The span being written.
    private bool _spanOpen;
    private int _spanStart;
    private bool _bold;
    private bool _italic;
    private Link? _link;

    // Where the last word ended, to tell a word break from a word cut by a child's edge.
    private LayoutPage? _lastPage;
    private int _lastGlyph = -1;
    private bool _joined;

    private ReflowBuilder(int pageIndex, ReflowOptions options)
    {
        _pageIndex = pageIndex;
        _options = options;
    }

    /// <summary>Builds the blocks of a page.</summary>
    /// <param name="tree">The page's layout tree (<see cref="PdfPage.ExtractLayout(LayoutOptions)"/>).</param>
    /// <param name="pageIndex">The page's index.</param>
    /// <param name="pageBox">The page's crop box, the bounds of a page image.</param>
    /// <param name="options">The options.</param>
    /// <returns>The blocks, in reading order; one <see cref="ReflowBlockKind.PageImage"/> block when the page has no text to reflow.</returns>
    public static IReadOnlyList<ReflowBlock> Build(LayoutTree tree, int pageIndex, PdfRectangle pageBox, ReflowOptions options)
    {
        if (IsMostlyVertical(tree))
        {
            // Vertical text does not reflow into horizontal lines: the page stays an image (issue #693).
            return [PageImage(pageIndex, pageBox, "vertical")];
        }

        var builder = new ReflowBuilder(pageIndex, options);
        builder.Node(tree.Root, depth: 0);
        builder.Flush();
        List<ReflowBlock> blocks = builder._blocks;
        bool hasText = blocks.Exists(static block => block.Text.Length > 0 || block.AlternateText is not null);
        if (!hasText)
        {
            // A scan or a page of images: the page is shown as it is, and the view says it has no text.
            return [PageImage(pageIndex, pageBox, null)];
        }

        for (int index = 0; index < blocks.Count; index++)
        {
            blocks[index] = blocks[index] with { Index = index };
        }

        return blocks;
    }

    /// <summary>The block that stands for a whole page shown as an image.</summary>
    /// <param name="pageIndex">The page.</param>
    /// <param name="pageBox">The page's crop box.</param>
    /// <param name="diagnostic">Why, or <see langword="null"/> when the page has no text.</param>
    /// <returns>The block.</returns>
    public static ReflowBlock PageImage(int pageIndex, PdfRectangle pageBox, string? diagnostic) =>
        new(pageIndex, ReflowBlockKind.PageImage, 0, string.Empty, [], pageBox, null, null, null) { Diagnostic = diagnostic };

    /// <summary>Gets the emphasis a font shows its text with, as the core's serializers read it.</summary>
    /// <param name="font">The font.</param>
    /// <returns>Bold when its descriptor forces bold or gives a weight of 600 or more, or its name says so; italic when the descriptor
    /// has the italic flag or a non-zero italic angle, or its name says so.</returns>
    /// <remarks>ISO 32000-2 §9.8.1 (Table 120, <c>FontWeight</c>, <c>ItalicAngle</c>) and §9.8.2 (Table 121, <c>Italic</c>, <c>ForceBold</c>).</remarks>
    internal static (bool Bold, bool Italic) EmphasisOf(PdfFont font)
    {
        bool bold = false;
        bool italic = false;
        if (font.Descriptor is { } descriptor)
        {
            PdfFontFlags flags = descriptor.Flags;
            bold = (flags & PdfFontFlags.ForceBold) != 0 || descriptor.FontWeight >= 600;
            italic = (flags & PdfFontFlags.Italic) != 0 || Math.Abs(descriptor.ItalicAngle) >= 1;
        }

        // Standard 14 and unembedded fonts often carry no descriptor flags for weight; their names do (Helvetica-Bold, Arial,BoldItalic).
        if (font.BaseFont is { } name)
        {
            ReadOnlySpan<char> family = name.Length > 7 && name[6] == '+' ? name.AsSpan(7) : name.AsSpan();
            bold |= family.Contains("Bold", StringComparison.OrdinalIgnoreCase) || family.Contains("Black", StringComparison.OrdinalIgnoreCase)
                || family.Contains("Heavy", StringComparison.OrdinalIgnoreCase) || family.Contains("Semibold", StringComparison.OrdinalIgnoreCase)
                || family.Contains("Demi", StringComparison.OrdinalIgnoreCase);
            italic |= family.Contains("Italic", StringComparison.OrdinalIgnoreCase) || family.Contains("Oblique", StringComparison.OrdinalIgnoreCase);
        }

        return (bold, italic);
    }

    private static bool IsMostlyVertical(LayoutTree tree)
    {
        int vertical = 0;
        int total = 0;
        foreach (LayoutPage page in tree.Pages)
        {
            foreach (TextGlyph glyph in page.Text.Glyphs)
            {
                total++;
                vertical += glyph.IsVertical ? 1 : 0;
            }
        }

        return total > 0 && vertical * 2 > total;
    }

    private static bool IsInline(LayoutNode node) => node.Kind switch
    {
        LayoutNodeKind.Span or LayoutNodeKind.Link => true,
        LayoutNodeKind.Note => node.Parent?.Kind is LayoutNodeKind.Paragraph or LayoutNodeKind.Heading or LayoutNodeKind.Span
            or LayoutNodeKind.Link or LayoutNodeKind.Caption or LayoutNodeKind.Label or LayoutNodeKind.TableCell,
        _ => false,
    };

    private static bool IsField(LayoutNode node)
    {
        foreach (PdfAnnotation annotation in node.Annotations)
        {
            if (annotation is PdfWidgetAnnotation)
            {
                return true;
            }
        }

        return false;
    }

    private static string? Collapse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var collapsed = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                space = collapsed.Length > 0;
                continue;
            }

            if (space)
            {
                collapsed.Append(' ');
                space = false;
            }

            collapsed.Append(c);
        }

        return collapsed.ToString();
    }

    private static PdfRectangle? Union(PdfRectangle? a, PdfRectangle? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        ({ } x, { } y) => new PdfRectangle(Math.Min(x.Left, y.Left), Math.Min(x.Bottom, y.Bottom), Math.Max(x.Right, y.Right), Math.Max(x.Top, y.Top)),
    };

    /// <summary>
    /// The bounds of a figure's graphic, as the HTML export finds them: its bounding box (§14.8.5.4.3), less a caption that lies inside
    /// it along its top or bottom edge, as a tagged figure's bounds take in the caption it holds.
    /// </summary>
    private static PdfRectangle? GraphicBounds(LayoutNode figure)
    {
        if (((figure as LayoutFigure)?.BoundingBox ?? BoundsOf(figure)) is not { } box)
        {
            return null;
        }

        foreach (LayoutNode child in figure.Children)
        {
            if (child.Kind != LayoutNodeKind.Caption || child.Extents.Count == 0 || child.Extents[0].Bounds is not { } caption
                || figure.Extents.Count == 0 || !ReferenceEquals(child.Extents[0].Page, figure.Extents[0].Page)
                || caption.Left < box.Left - 1 || caption.Right > box.Right + 1)
            {
                continue;
            }

            if (caption.Bottom <= box.Bottom + 1 && caption.Top > box.Bottom && caption.Top < box.Top)
            {
                box = new PdfRectangle(box.Left, caption.Top, box.Right, box.Top);
            }
            else if (caption.Top >= box.Top - 1 && caption.Bottom < box.Top && caption.Bottom > box.Bottom)
            {
                box = new PdfRectangle(box.Left, box.Bottom, box.Right, caption.Bottom);
            }
        }

        return box;
    }

    private static PdfRectangle? BoundsOf(LayoutNode node)
    {
        PdfRectangle? bounds = null;
        foreach (LayoutExtent extent in node.Extents)
        {
            bounds = Union(bounds, extent.Bounds);
        }

        return bounds;
    }

    /// <summary>
    /// Splits a node's content into its children and the ranges of its own glyphs before, between and after them, in reading order, as
    /// the core's serializers do. A child spanning pages takes the parent's glyphs it covers on each.
    /// </summary>
    /// <remarks>ISO 32000-2 §14.8.2.5.1: a node holds the content of its descendants, so each child's ranges lie in its parent's.</remarks>
    private static List<(LayoutNode? Child, LayoutPage? Page, int GlyphStart, int GlyphCount)> Items(LayoutNode node)
    {
        var items = new List<(LayoutNode?, LayoutPage?, int, int)>(node.Children.Count + 1);
        IReadOnlyList<LayoutExtent> extents = node.Extents;
        int extent = 0;
        int cursor = extents.Count > 0 ? extents[0].GlyphStart : 0;
        foreach (LayoutNode child in node.Children)
        {
            if (child.Extents.Count == 0)
            {
                items.Add((child, null, 0, 0));
                continue;
            }

            LayoutExtent first = child.Extents[0];
            Advance(first.Page, first.GlyphStart, emit: true);
            items.Add((child, null, 0, 0));
            LayoutExtent last = child.Extents[^1];
            Advance(last.Page, last.GlyphStart + last.GlyphCount, emit: false);
        }

        while (extent < extents.Count)
        {
            LayoutExtent current = extents[extent];
            Emit(current.Page, cursor, current.GlyphStart + current.GlyphCount);
            extent++;
            cursor = extent < extents.Count ? extents[extent].GlyphStart : 0;
        }

        return items;

        void Advance(LayoutPage page, int glyph, bool emit)
        {
            int target = extent;
            while (target < extents.Count && !ReferenceEquals(extents[target].Page, page))
            {
                target++;
            }

            if (target == extents.Count)
            {
                return;
            }

            while (extent < target)
            {
                LayoutExtent current = extents[extent];
                if (emit)
                {
                    Emit(current.Page, cursor, current.GlyphStart + current.GlyphCount);
                }

                extent++;
                cursor = extents[extent].GlyphStart;
            }

            if (emit)
            {
                Emit(page, cursor, glyph);
            }

            cursor = Math.Max(cursor, glyph);
        }

        void Emit(LayoutPage page, int start, int end)
        {
            if (end > start)
            {
                items.Add((null, page, start, end - start));
            }
        }
    }

    private void Node(LayoutNode node, int depth)
    {
        switch (node.Kind)
        {
            case LayoutNodeKind.Heading:
                int level = node is LayoutHeading heading ? Math.Clamp(heading.Level, 1, 6) : 1;
                Begin(ReflowBlockKind.Heading, level, node.Language);
                Inline(Items(node), 0, -1, null, bold: false);
                Flush();
                break;
            case LayoutNodeKind.List:
                foreach (LayoutNode child in node.Children)
                {
                    if (child.Kind == LayoutNodeKind.ListItem)
                    {
                        Item(child, depth + 1);
                    }
                    else
                    {
                        Node(child, depth + 1);
                    }
                }

                break;
            case LayoutNodeKind.ListItem:
                Item(node, depth + 1);
                break;
            case LayoutNodeKind.Table when node is LayoutTable table:
                Table(table);
                break;
            case LayoutNodeKind.Figure:
                Figure(node);
                break;
            case LayoutNodeKind.Note:
                Container(node, ReflowBlockKind.Note, 0, depth);
                break;
            case LayoutNodeKind.Caption:
                Container(node, ReflowBlockKind.Caption, 0, depth);
                break;
            default:
                Container(node, ReflowBlockKind.Paragraph, 0, depth);
                break;
        }
    }

    /// <summary>Writes a node's content: each run of its own text and inline children as a block of <paramref name="kind"/>, each block child as its own blocks.</summary>
    private void Container(LayoutNode node, ReflowBlockKind kind, int level, int depth)
    {
        var items = Items(node);
        int run = -1;
        for (int index = 0; index <= items.Count; index++)
        {
            LayoutNode? child = index < items.Count ? items[index].Child : null;
            bool inline = index < items.Count && (child is null || IsInline(child) || child.Kind == LayoutNodeKind.Label);
            if (inline)
            {
                if (run < 0)
                {
                    run = index;
                }

                continue;
            }

            if (run >= 0)
            {
                Begin(kind, level, node.Language);
                Inline(items, run, index, null, bold: false);
                Flush();
                run = -1;
            }

            if (child is not null)
            {
                Node(child, depth);
            }
        }
    }

    /// <summary>Writes a list item: its label and the text of its body as one block, nested lists and other blocks after it.</summary>
    private void Item(LayoutNode item, int depth)
    {
        Begin(ReflowBlockKind.ListItem, depth, item.Language);
        var items = Items(item);
        for (int index = 0; index < items.Count; index++)
        {
            LayoutNode? child = items[index].Child;
            if (child is null || IsInline(child) || child.Kind == LayoutNodeKind.Label)
            {
                Inline(items, index, index + 1, null, bold: false);
                continue;
            }

            if (child.Kind is LayoutNodeKind.ListBody or LayoutNodeKind.Paragraph)
            {
                Body(child, depth);
                continue;
            }

            Flush();
            Node(child, depth);
            Begin(ReflowBlockKind.ListItem, depth, item.Language);
        }

        Flush();
    }

    private void Body(LayoutNode body, int depth)
    {
        var items = Items(body);
        for (int index = 0; index < items.Count; index++)
        {
            LayoutNode? child = items[index].Child;
            if (child is null || IsInline(child) || child.Kind == LayoutNodeKind.Label)
            {
                Inline(items, index, index + 1, null, bold: false);
                continue;
            }

            if (child.Kind == LayoutNodeKind.Paragraph)
            {
                Body(child, depth); // a body's paragraph continues the item's text
                continue;
            }

            Flush();
            Node(child, depth);
            Begin(ReflowBlockKind.ListItem, depth, body.Language);
        }
    }

    private void Table(LayoutTable table)
    {
        Flush();
        int rows = Math.Max(0, table.RowCount);
        int columns = Math.Max(0, table.ColumnCount);
        var cells = new string[rows][];
        for (int row = 0; row < rows; row++)
        {
            cells[row] = new string[columns];
            Array.Fill(cells[row], string.Empty);
        }

        LayoutNode? captionBefore = table.Children.Count > 0 && table.Children[0].Kind == LayoutNodeKind.Caption ? table.Children[0] : null;
        var captionsAfter = new List<LayoutNode>();
        bool any = false;
        foreach (LayoutNode child in table.Children)
        {
            if (child.Kind == LayoutNodeKind.Caption)
            {
                if (!ReferenceEquals(child, captionBefore))
                {
                    captionsAfter.Add(child);
                }

                continue;
            }

            foreach (LayoutNode cell in child.Children)
            {
                if (cell is LayoutTableCell { Row: >= 0, Column: >= 0 } placed && placed.Row < rows && placed.Column < columns)
                {
                    string text = CellText(placed);
                    cells[placed.Row][placed.Column] = text;
                    any |= text.Length > 0;
                }
            }
        }

        if (captionBefore is not null)
        {
            Node(captionBefore, 0);
        }

        if (any)
        {
            string joined = string.Join('\n', cells.Select(static row => string.Join('\t', row)));
            _blocks.Add(new ReflowBlock(
                _pageIndex, ReflowBlockKind.Table, 0, joined, [new ReflowSpan(0, joined.Length, false, false, null, null)], BoundsOf(table), null,
                cells.Select(static row => (IReadOnlyList<string>)row).ToArray(), table.Language));
        }

        foreach (LayoutNode caption in captionsAfter)
        {
            Node(caption, 0);
        }

        EmitPending();
    }

    private string CellText(LayoutTableCell cell)
    {
        Begin(ReflowBlockKind.Paragraph, 0, cell.Language);
        Inline(Items(cell), 0, -1, null, bold: false);
        string text = _text.ToString();
        Reset();
        return text;
    }

    private void Figure(LayoutNode figure)
    {
        Flush();
        var captions = new List<LayoutNode>();
        var blocks = new List<LayoutNode>();
        foreach (LayoutNode child in figure.Children)
        {
            if (child.Kind == LayoutNodeKind.Caption)
            {
                captions.Add(child);
            }
            else if (child.Kind is LayoutNodeKind.Figure or LayoutNodeKind.Table or LayoutNodeKind.List)
            {
                blocks.Add(child);
            }
        }

        captions.RemoveAll(static caption => caption.Text.Length == 0 && caption.Children.Count == 0);
        PdfRectangle? bounds = GraphicBounds(figure);

        // A caption is shown first when it stands above the graphic, as a detected caption above its figure comes first.
        bool captionFirst = captions.Count > 0 && ReferenceEquals(captions[0], figure.Children[0]) && bounds is { } graphic
            && captions[0].Extents.Count > 0 && captions[0].Extents[0].Bounds is { } above && above.Bottom >= graphic.Top - 1;
        if (captionFirst)
        {
            Node(captions[0], 0);
            captions.RemoveAt(0);
        }

        string? alternate = Collapse(figure.AlternateDescription);
        if (_options.IncludeFigures && bounds is { Width: > 0, Height: > 0 })
        {
            _blocks.Add(new ReflowBlock(_pageIndex, ReflowBlockKind.Figure, 0, string.Empty, [], bounds, alternate, null, figure.Language));
        }
        else if (alternate is not null)
        {
            _blocks.Add(new ReflowBlock(
                _pageIndex, ReflowBlockKind.Paragraph, 0, alternate, [new ReflowSpan(0, alternate.Length, false, false, null, null)], bounds, null, null,
                figure.Language));
        }

        foreach (LayoutNode block in blocks)
        {
            Node(block, 0);
        }

        foreach (LayoutNode caption in captions)
        {
            Node(caption, 0);
        }
    }

    private void Begin(ReflowBlockKind kind, int level, string? language)
    {
        Reset();
        _kind = kind;
        _level = level;
        _language = language;
    }

    private void Reset()
    {
        _text.Clear();
        _spans.Clear();
        _spanOpen = false;
        _bounds = null;
        _lastPage = null;
        _lastGlyph = -1;
        _joined = false;
    }

    /// <summary>Ends the block being written: adds it when it has text, then the notes and figures that stood inline in it.</summary>
    private void Flush()
    {
        CloseSpan();
        if (_text.Length > 0)
        {
            string text = _text.ToString();
            _blocks.Add(new ReflowBlock(_pageIndex, _kind, _level, text, [.. _spans], _bounds, null, null, _language));
        }

        Reset();
        EmitPending();
    }

    private void EmitPending()
    {
        while (_pendingNotes.Count > 0 || _pendingFigures.Count > 0)
        {
            LayoutNode[] notes = [.. _pendingNotes];
            LayoutNode[] figures = [.. _pendingFigures];
            _pendingNotes.Clear();
            _pendingFigures.Clear();
            foreach (LayoutNode figure in figures)
            {
                Figure(figure);
            }

            foreach (LayoutNode note in notes)
            {
                Container(note, ReflowBlockKind.Note, 0, 0);
            }
        }
    }

    /// <summary>Walks items <paramref name="start"/> to <paramref name="end"/> (exclusive; -1 for the rest) of a node's content as inline text.</summary>
    private void Inline(
        List<(LayoutNode? Child, LayoutPage? Page, int GlyphStart, int GlyphCount)> items, int start, int end, Link? link, bool bold)
    {
        if (end < 0)
        {
            end = items.Count;
        }

        for (int index = start; index < end; index++)
        {
            var item = items[index];
            if (item.Child is not { } child)
            {
                Words(item.Page!, item.GlyphStart, item.GlyphCount, link, bold);
                continue;
            }

            switch (child.Kind)
            {
                case LayoutNodeKind.Note:
                    if (child.Text.Length > 0)
                    {
                        _pendingNotes.Add(child);
                    }

                    if (child.Extents.Count > 0)
                    {
                        LayoutExtent last = child.Extents[^1];
                        _lastPage = last.Page;
                        _lastGlyph = last.GlyphStart + last.GlyphCount - 1;
                    }

                    break;
                case LayoutNodeKind.Link:
                    // A link node that leads nowhere it can name keeps the link it stands in, as its own run.
                    Link? found = LinkOf(child) ?? (link is null ? null : link with { Key = child });
                    Inline(Items(child), 0, -1, found, bold);
                    break;
                case LayoutNodeKind.Figure:
                    _pendingFigures.Add(child);
                    break;
                case LayoutNodeKind.Span when child.Text.Length == 0 && IsField(child):
                    break; // a form field's widgets: reflowing fields is out of scope
                default:
                    Inline(Items(child), 0, -1, link, bold || child.Kind == LayoutNodeKind.Heading);
                    break;
            }
        }
    }

    /// <summary>Gets where a link node goes: the URI action or destination of its first link annotation that has one.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.5 (link annotations), §12.6.4.2 (GoTo actions), §12.6.4.8 (URI actions) and §12.3.2 (destinations).</remarks>
    private Link? LinkOf(LayoutNode node)
    {
        if (_links.TryGetValue(node, out Link? known))
        {
            return known;
        }

        Link? found = null;
        foreach (PdfAnnotation annotation in node.Annotations)
        {
            if (annotation is PdfLinkAnnotation link && Resolve(node, link) is { } resolved)
            {
                found = resolved;
                break;
            }
        }

        _links[node] = found;
        return found;
    }

    /// <summary>Gets where a link annotation goes: its URI action's absolute address, or its destination or go-to action's target.</summary>
    /// <param name="key">What the run the link starts is told apart by: its <c>Link</c> node, or the annotation on an untagged page.</param>
    /// <param name="annotation">The link annotation.</param>
    /// <returns>The link, or <see langword="null"/> when it leads nowhere the reading mode can name.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.5 (link annotations), §12.6.4.2 (GoTo actions), §12.6.4.8 (URI actions) and §12.3.2 (destinations).</remarks>
    private static Link? Resolve(object key, PdfLinkAnnotation annotation)
    {
        if (annotation.Action is PdfUriAction { Uri: { Length: > 0 } address } uriAction && Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed))
        {
            return new Link(key, parsed, null, annotation, uriAction);
        }

        PdfAction? action = annotation.Action;
        PdfDestination? destination = annotation.Destination ?? (action as PdfGoToAction)?.Destination;
        return ViewTarget.Resolve(destination) is { } target ? new Link(key, null, target, annotation, action) : null;
    }

    /// <summary>Whether a word's glyphs all lie under the same link annotation, or none: the word is then one run.</summary>
    private bool OneLink(PdfPage page, IReadOnlyList<TextGlyph> glyphs, int first, int last, out Link? link)
    {
        link = LinkAt(page, glyphs[first].Quad.Bounds);
        for (int glyph = first + 1; glyph < last; glyph++)
        {
            if (!ReferenceEquals(LinkAt(page, glyphs[glyph].Quad.Bounds), link))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gets the link a glyph lies in by geometry: the first link annotation of the page whose area (its <c>QuadPoints</c>, else its
    /// <c>Rect</c>) holds the glyph's center. Untagged pages have no <c>Link</c> nodes, so this is how their links are found (issue #808).
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="glyph">The glyph's bounds in default user space.</param>
    /// <returns>The link, or <see langword="null"/>.</returns>
    /// <remarks>
    /// ISO 32000-2 §12.5.2 (Table 166, <c>Rect</c>), §12.5.3 (the <c>Hidden</c> flag) and §12.5.6.5 (Table 176, <c>QuadPoints</c>: the
    /// regions the link is activated in; <c>Rect</c> when it is absent). Annotation areas and glyph boxes are both in default user space.
    /// </remarks>
    private Link? LinkAt(PdfPage page, PdfRectangle glyph)
    {
        if (!_areas.TryGetValue(page, out var areas))
        {
            areas = [];
            foreach (PdfAnnotation annotation in page.Annotations)
            {
                if (annotation is not PdfLinkAnnotation link || (link.Flags & PdfAnnotationFlags.Hidden) != 0 || Resolve(link, link) is not { } resolved)
                {
                    continue;
                }

                IReadOnlyList<PdfQuadrilateral> quads = link.QuadPoints;
                if (quads.Count > 0)
                {
                    foreach (PdfQuadrilateral quad in quads)
                    {
                        areas.Add((quad.Bounds, resolved));
                    }
                }
                else if (link.Rect is { Width: > 0, Height: > 0 } rect)
                {
                    areas.Add((rect, resolved));
                }
            }

            _areas.Add(page, areas);
        }

        if (areas.Count == 0)
        {
            return null;
        }

        double x = (glyph.Left + glyph.Right) / 2;
        double y = (glyph.Bottom + glyph.Top) / 2;
        foreach ((PdfRectangle area, Link link) in areas)
        {
            if (x >= area.Left && x <= area.Right && y >= area.Bottom && y <= area.Top)
            {
                return link;
            }
        }

        return null;
    }

    /// <summary>Writes the words of a range of a page's glyphs, each cut to the range.</summary>
    private void Words(LayoutPage page, int start, int count, Link? link, bool bold)
    {
        TextPage text = page.Text;
        IReadOnlyList<TextWord> words = text.Words;
        IReadOnlyList<TextGlyph> glyphs = text.Glyphs;
        int end = start + count;

        // The first word that ends after the range starts.
        int low = 0;
        int high = words.Count;
        while (low < high)
        {
            int middle = (low + high) >>> 1;
            TextWord candidate = words[middle];
            if (candidate.GlyphStart + candidate.GlyphCount <= start)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        for (int index = low; index < words.Count && words[index].GlyphStart < end; index++)
        {
            TextWord word = words[index];
            int wordEnd = word.GlyphStart + word.GlyphCount;
            int first = Math.Max(start, word.GlyphStart);
            int last = Math.Min(end, wordEnd);
            if (last <= first || (glyphs[first].Flags & TextGlyphFlags.Artifact) != 0)
            {
                continue;
            }

            ReadOnlySpan<char> shown = first == word.GlyphStart && last == wordEnd ? text.GetWordText(word) : Piece(text, glyphs, first, last);
            if (shown.IsEmpty)
            {
                continue;
            }

            bool continues = first > word.GlyphStart && ReferenceEquals(_lastPage, page) && _lastGlyph == first - 1;
            bool space = !_joined && _lastPage is not null && !continues;

            // A word hyphenated at the end of its line is joined to the rest of it on the next line when that goes on in lower case.
            _joined = _options.JoinHyphens && last == wordEnd && index + 1 < words.Count && IsLastOnLine(text.Lines, index)
                && shown.Length >= 3 && shown[^1] == '-' && char.IsLetter(shown[^2])
                && text.GetWordText(words[index + 1]) is { Length: > 0 } next && char.IsLower(next[0]);
            if (_joined)
            {
                shown = shown[..^1];
            }

            (bool isBold, bool isItalic) = Emphasis(glyphs, first, last);
            PdfRectangle? wordBounds = null;
            for (int glyph = first; glyph < last; glyph++)
            {
                wordBounds = Union(wordBounds, glyphs[glyph].Quad.Bounds);
            }

            Link? wordLink = link;
            if (wordLink is not null || OneLink(page.Page, glyphs, first, last, out wordLink))
            {
                Append(shown, isBold || bold, isItalic, wordLink, space);
            }
            else
            {
                // Text outside any Link node (all of an untagged page's) takes the link annotation each glyph lies under, so a link
                // that ends inside a word ("report" of "report.") ends there too.
                bool pieceSpace = space;
                for (int from = first; from < last;)
                {
                    Link? pieceLink = LinkAt(page.Page, glyphs[from].Quad.Bounds);
                    int to = from + 1;
                    while (to < last && ReferenceEquals(LinkAt(page.Page, glyphs[to].Quad.Bounds), pieceLink))
                    {
                        to++;
                    }

                    ReadOnlySpan<char> piece = Piece(text, glyphs, from, to);
                    if (to == last && _joined && piece.Length > 0 && piece[^1] == '-')
                    {
                        piece = piece[..^1];
                    }

                    Append(piece, isBold || bold, isItalic, pieceLink, pieceSpace);
                    pieceSpace = false;
                    from = to;
                }
            }

            _bounds = Union(_bounds, wordBounds);

            _lastPage = page;
            _lastGlyph = last - 1;
        }
    }

    private static ReadOnlySpan<char> Piece(TextPage text, IReadOnlyList<TextGlyph> glyphs, int first, int last)
    {
        int from = glyphs[first].TextStart;
        int to = glyphs[last - 1].TextStart + glyphs[last - 1].TextLength;
        if (to >= from && from >= 0 && to <= text.Text.Length)
        {
            return text.Text.AsSpan(from, to - from);
        }

        var pieces = new StringBuilder();
        for (int glyph = first; glyph < last; glyph++)
        {
            pieces.Append(text.GetGlyphText(glyphs[glyph]));
        }

        return pieces.ToString();
    }

    private static bool IsLastOnLine(IReadOnlyList<TextLine> lines, int word)
    {
        int low = 0;
        int high = lines.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            TextLine line = lines[middle];
            if (word < line.WordStart)
            {
                high = middle - 1;
            }
            else if (word >= line.WordStart + line.WordCount)
            {
                low = middle + 1;
            }
            else
            {
                return word == line.WordStart + line.WordCount - 1;
            }
        }

        return false;
    }

    // A word is bold or italic when most of its glyphs are, so a bold word's trailing comma in the regular face does not split it.
    private (bool Bold, bool Italic) Emphasis(IReadOnlyList<TextGlyph> glyphs, int first, int last)
    {
        int bold = 0;
        int italic = 0;
        for (int index = first; index < last; index++)
        {
            PdfFont font = glyphs[index].Font;
            if (!_fonts.TryGetValue(font, out (bool Bold, bool Italic) emphasis))
            {
                emphasis = EmphasisOf(font);
                _fonts.Add(font, emphasis);
            }

            bold += emphasis.Bold ? 1 : 0;
            italic += emphasis.Italic ? 1 : 0;
        }

        int count = last - first;
        return (bold * 2 > count, italic * 2 > count);
    }

    private void Append(ReadOnlySpan<char> word, bool bold, bool italic, Link? link, bool space)
    {
        if (space && _text.Length > 0)
        {
            _text.Append(' '); // the space belongs to the run before it
        }

        if (!_spanOpen || bold != _bold || italic != _italic || !ReferenceEquals(link?.Key, _link?.Key))
        {
            CloseSpan();
            _spanOpen = true;
            _spanStart = _text.Length;
            _bold = bold;
            _italic = italic;
            _link = link;
        }

        _text.Append(word);
    }

    private void CloseSpan()
    {
        if (_spanOpen && _text.Length > _spanStart)
        {
            _spans.Add(new ReflowSpan(_spanStart, _text.Length - _spanStart, _bold, _italic, _link?.Uri, _link?.Target)
            {
                Annotation = _link?.Annotation,
                Action = _link?.Action,
            });
        }

        _spanOpen = false;
    }

    /// <summary>Where a run of text links to.</summary>
    /// <param name="Key">What tells the run apart from the next: its <c>Link</c> node, or the annotation found by geometry.</param>
    /// <param name="Uri">The URI action's address, or <see langword="null"/>.</param>
    /// <param name="Target">The destination in the document, or <see langword="null"/>.</param>
    /// <param name="Annotation">The link annotation.</param>
    /// <param name="Action">The annotation's action that leads there, or <see langword="null"/> for a destination.</param>
    private sealed record Link(object Key, Uri? Uri, ViewTarget? Target, PdfLinkAnnotation Annotation, PdfAction? Action);
}
