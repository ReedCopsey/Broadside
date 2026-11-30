using System.Globalization;
using System.Text;
using Broadside.Content;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Text;

namespace Broadside.Viewer;

/// <content>Reading a page's items and rewriting the operators that show them (ISO 32000-2 §7.8.2, §8.3.4, §8.9.1, §9.4.1).</content>
public sealed partial class ContentEditing
{
    // A text block's glyph whose origin lies this far outside its lines' bounds still belongs to it.
    private const double Tolerance = 1;

    /// <summary>Reads a page's items: the content's top-level images, paths and forms, then its text grouped into blocks.</summary>
    internal static (ContentItem[] Items, int OperatorCount) Scan(PdfPage page, int pageIndex, long version)
    {
        var scanner = new Scanner();
        page.RewriteContent(scanner); // makes no edit: the page is only read
        var items = new List<ContentItem>(scanner.Items.Count + 8);
        foreach (ContentItem item in scanner.Items)
        {
            items.Add(Wrapped(item with { PageIndex = pageIndex, Version = version }, scanner));
        }

        TextPage text = page.ExtractText();
        AddTextBlocks(items, text, scanner, pageIndex, version);
        return ([.. items], scanner.OperatorTotal);
    }

    private static ContentItem Wrapped(ContentItem item, Scanner scanner)
    {
        var segments = new ContentSegment[item.Segments.Length];
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = scanner.Wrap(item.Segments[i]);
        }

        return item with { Segments = segments };
    }

    private static void AddTextBlocks(List<ContentItem> items, TextPage text, Scanner scanner, int pageIndex, long version)
    {
        IReadOnlyList<TextLine> lines = text.Lines;
        IReadOnlyList<TextGlyph> glyphs = text.Glyphs;
        string plain = text.PlainText;
        int first = 0;
        while (first < lines.Count)
        {
            int last = first;
            while (last + 1 < lines.Count && Continues(lines[last], lines[last + 1]))
            {
                last++;
            }

            PdfRectangle bounds = lines[first].Quad.Bounds;
            for (int i = first + 1; i <= last; i++)
            {
                bounds = Union(bounds, lines[i].Quad.Bounds);
            }

            bool editable = true;
            double size = 0;
            for (int i = first; i <= last; i++)
            {
                TextLine line = lines[i];
                for (int g = line.GlyphStart; g < line.GlyphStart + line.GlyphCount; g++)
                {
                    TextGlyph glyph = glyphs[g];
                    editable &= glyph.UnicodeSource != UnicodeSource.Unmapped && glyph.Font is not PdfType3Font;
                    size = Math.Max(size, Math.Sqrt(Math.Abs(glyph.TextRenderingMatrix.Determinant)));
                }
            }

            int start = lines[first].PlainTextStart;
            int end = lines[last].PlainTextStart + lines[last].PlainTextLength;
            ContentSegment[] segments = scanner.TextObjectsWithin(bounds, out bool owned);
            bool locked = segments.Length == 0;
            int firstOperator = locked ? -1 : segments[0].First;
            int lastOperator = locked ? -1 : segments[^1].Last;
            items.Add(new ContentItem(pageIndex, ContentItemKind.TextBlock, bounds, plain[start..end], firstOperator, locked ? 0 : lastOperator - firstOperator + 1)
            {
                IsLocked = locked,
                CanEditText = editable && !locked,
                CanMove = owned && !locked,
                Segments = owned ? [.. segments.Select(scanner.Wrap)] : [],
                TextStart = start,
                TextLength = end - start,
                FontSize = size,
                Version = version,
            });
            first = last + 1;
        }
    }

    // The next line goes on the same paragraph: horizontal, of a like size, just below, and overlapping it across.
    private static bool Continues(in TextLine previous, in TextLine next)
    {
        if (previous.IsVertical || next.IsVertical)
        {
            return false;
        }

        PdfRectangle a = previous.Quad.Bounds, b = next.Quad.Bounds;
        double height = Math.Max(a.Height, b.Height);
        if (height <= 0 || Math.Min(a.Height, b.Height) < height * 0.7)
        {
            return false;
        }

        double gap = a.Bottom - b.Top;
        return gap >= -height * 0.5 && gap <= height * 0.8 && Math.Min(a.Right, b.Right) > Math.Max(a.Left, b.Left);
    }

    internal static PdfRectangle Union(PdfRectangle a, PdfRectangle b) =>
        new(Math.Min(a.Left, b.Left), Math.Min(a.Bottom, b.Bottom), Math.Max(a.Right, b.Right), Math.Max(a.Top, b.Top));

    internal static PdfRectangle TransformBounds(in Matrix matrix, PdfRectangle rectangle)
    {
        PathPoint p1 = matrix.Transform(rectangle.Left, rectangle.Bottom);
        PathPoint p2 = matrix.Transform(rectangle.Right, rectangle.Bottom);
        PathPoint p3 = matrix.Transform(rectangle.Right, rectangle.Top);
        PathPoint p4 = matrix.Transform(rectangle.Left, rectangle.Top);
        return new PdfRectangle(
            Math.Min(Math.Min(p1.X, p2.X), Math.Min(p3.X, p4.X)),
            Math.Min(Math.Min(p1.Y, p2.Y), Math.Min(p3.Y, p4.Y)),
            Math.Max(Math.Max(p1.X, p2.X), Math.Max(p3.X, p4.X)),
            Math.Max(Math.Max(p1.Y, p2.Y), Math.Max(p3.Y, p4.Y)));
    }

    /// <summary>The <c>cm</c> operator for a matrix, its numbers rounded to six decimals (§7.3.3, §8.3.4).</summary>
    internal static byte[] ConcatOperator(in Matrix m) =>
        Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"{Number(m.A)} {Number(m.B)} {Number(m.C)} {Number(m.D)} {Number(m.E)} {Number(m.F)} cm"));

    private static string Number(double value)
    {
        double rounded = Math.Round(value, 6);
        return (rounded == 0 ? 0 : rounded).ToString("0.######", CultureInfo.InvariantCulture);
    }

    /// <summary>Reads the top-level operators of a page and the items they show, without changing the page.</summary>
    private sealed class Scanner : ContentEditor
    {
        private readonly List<ContentOperatorCode> _codes = [];
        private readonly List<Matrix> _ctms = [];
        private readonly Dictionary<int, Matrix> _concats = [];
        private readonly List<(int Begin, int End, Matrix Ctm, int GlyphStart, int GlyphEnd)> _textObjects = [];
        private readonly List<PathPoint> _origins = [];
        private int _pathStart = -1;
        private int _paintedPathStart = -1;
        private int _textBegin = -1;
        private int _textGlyphStart;

        public List<ContentItem> Items { get; } = [];

        public int OperatorTotal => _codes.Count;

        public override ContentEvents Events =>
            ContentEvents.Operators | ContentEvents.Paths | ContentEvents.Glyphs | ContentEvents.Images | ContentEvents.Forms;

        public override void VisitOperator(in ContentOperator op, ContentContext context)
        {
            if (context.Depth != 0)
            {
                return;
            }

            int index = CurrentOperator;
            _codes.Add(op.Code);
            _ctms.Add(context.State.Ctm);
            switch (op.Code)
            {
                case ContentOperatorCode.ConcatenateMatrix when op.Operands.Count == 6:
                    ContentOperands o = op.Operands;
                    _concats[index] = new Matrix(o[0].Number, o[1].Number, o[2].Number, o[3].Number, o[4].Number, o[5].Number);
                    break;
                case ContentOperatorCode.MoveTo or ContentOperatorCode.LineTo or ContentOperatorCode.CurveTo
                    or ContentOperatorCode.CurveToInitialPointReplicated or ContentOperatorCode.CurveToFinalPointReplicated
                    or ContentOperatorCode.ClosePath or ContentOperatorCode.Rectangle:
                    if (_pathStart < 0)
                    {
                        _pathStart = index;
                    }

                    break;
                case ContentOperatorCode.Stroke or ContentOperatorCode.CloseAndStroke or ContentOperatorCode.Fill or ContentOperatorCode.FillObsolete
                    or ContentOperatorCode.FillEvenOdd or ContentOperatorCode.FillAndStroke or ContentOperatorCode.FillEvenOddAndStroke
                    or ContentOperatorCode.CloseFillAndStroke or ContentOperatorCode.CloseFillEvenOddAndStroke or ContentOperatorCode.EndPath:
                    _paintedPathStart = _pathStart;
                    _pathStart = -1;
                    break;
                case ContentOperatorCode.BeginText:
                    _textBegin = index;
                    _textGlyphStart = _origins.Count;
                    break;
                case ContentOperatorCode.EndText when _textBegin >= 0:
                    _textObjects.Add((_textBegin, index, _ctms[_textBegin], _textGlyphStart, _origins.Count));
                    _textBegin = -1;
                    break;
            }
        }

        public override void PaintPath(in PathEvent path, ContentContext context)
        {
            int start = _paintedPathStart;
            _paintedPathStart = -1;
            if (context.Depth != 0 || start < 0 || path.Paint == PathPaint.None || path.PendingClip is not null || path.IsHidden)
            {
                return;
            }

            int index = CurrentOperator;
            Matrix ctm = context.State.Ctm;
            PdfRectangle bounds = TransformBounds(ctm, path.Path.Bounds);
            Items.Add(new ContentItem(0, ContentItemKind.Path, bounds, null, start, index - start + 1)
            {
                CanMove = true,
                Segments = [new ContentSegment(start, index, ctm, -1, default, default)],
            });
        }

        public override void PaintImage(in ImageEvent image, ContentContext context)
        {
            if (context.Depth != 0 || image.IsHidden)
            {
                return;
            }

            int index = CurrentOperator;
            PdfRectangle bounds = TransformBounds(image.Ctm, new PdfRectangle(0, 0, 1, 1));
            Items.Add(new ContentItem(0, ContentItemKind.Image, bounds, null, index, 1)
            {
                CanMove = true,
                Segments = [new ContentSegment(index, index, image.Ctm, -1, default, default)],
            });
        }

        public override void ShowGlyph(in GlyphEvent glyph, ContentContext context)
        {
            if (context.Depth == 0 && _textBegin >= 0)
            {
                _origins.Add(glyph.DeviceOrigin);
            }
        }

        public override ContentVisit BeginForm(in FormEvent form, ContentContext context)
        {
            if (context.Depth == 0)
            {
                int index = CurrentOperator;
                Matrix ctm = context.State.Ctm;
                PdfRectangle bounds = TransformBounds(form.Matrix * ctm, form.BoundingBox);
                Items.Add(new ContentItem(0, ContentItemKind.Form, bounds, null, index, 1) { IsLocked = true });
            }

            return ContentVisit.Skip;
        }

        /// <summary>The segment with the <c>q cm</c> … <c>Q</c> that wraps exactly it, when there is one.</summary>
        public ContentSegment Wrap(ContentSegment segment)
        {
            int save = segment.First - 2, restore = segment.Last + 1;
            if (save >= 0 && restore < _codes.Count
                && _codes[save] == ContentOperatorCode.SaveState
                && _codes[save + 1] == ContentOperatorCode.ConcatenateMatrix
                && _codes[restore] == ContentOperatorCode.RestoreState
                && _concats.TryGetValue(save + 1, out Matrix concatenated))
            {
                return segment with { Save = save, Outer = _ctms[save], Concatenated = concatenated };
            }

            return segment;
        }

        /// <summary>The text objects with a glyph inside an area, and whether each of them shows glyphs only there.</summary>
        public ContentSegment[] TextObjectsWithin(PdfRectangle area, out bool owned)
        {
            var found = new List<ContentSegment>();
            owned = true;
            foreach ((int begin, int end, Matrix ctm, int glyphStart, int glyphEnd) in _textObjects)
            {
                int inside = 0;
                for (int g = glyphStart; g < glyphEnd; g++)
                {
                    if (Inside(area, _origins[g]))
                    {
                        inside++;
                    }
                }

                if (inside > 0)
                {
                    found.Add(new ContentSegment(begin, end, ctm, -1, default, default));
                    owned &= inside == glyphEnd - glyphStart;
                }
            }

            owned &= found.Count > 0;
            return [.. found];
        }

        private static bool Inside(PdfRectangle area, PathPoint point) =>
            point.X >= area.Left - Tolerance && point.X <= area.Right + Tolerance && point.Y >= area.Bottom - Tolerance && point.Y <= area.Top + Tolerance;
    }

    /// <summary>Applies operator edits to a page's top-level operators, once they are all read, when they still number as expected.</summary>
    private sealed class Rewriter(int expected, Action<ContentEditor> edit) : ContentEditor
    {
        public bool Mismatch { get; private set; }

        public override ContentEvents Events => ContentEvents.Forms;

        public override ContentVisit BeginForm(in FormEvent form, ContentContext context) => ContentVisit.Skip;

        public override void EndRun(ContentContext context)
        {
            if (context.Depth != 0)
            {
                return;
            }

            if (OperatorCount != expected)
            {
                Mismatch = true;
                return;
            }

            edit(this);
        }
    }
}
