using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Broadside.Annotations;
using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Structure;

namespace Broadside.Layout.Flow;

/// <summary>
/// A paragraph of text in one style, broken into lines greedily: each line takes as much text as fits the content width, ending at
/// a line break opportunity of the Unicode Line Breaking Algorithm, and a hard line break (line feed, carriage return, next line,
/// line or paragraph separator, vertical tab, form feed) always ends a line. Lines are aligned or justified and placed one line
/// height apart, continuing on the next page when a line would cross the bottom margin.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §9.4.3 and §9.4.4: each line is one text object positioned with <c>Tm</c> and shown with <c>Tj</c> (or <c>TJ</c>
/// when kerned). Justification stretches the spaces of every line but a paragraph's last (and lines ended by a hard line break):
/// with word spacing <c>Tw</c> when the font applies it to its single-byte space code, otherwise with a <c>TJ</c> adjustment after
/// each space. The glyph box of a line ([descent, ascent] of the font) is centred vertically in the line height.
/// </para>
/// <para>
/// UAX #14, Unicode Line Breaking Algorithm (revision 53, Unicode 16.0.0), default rules untailored: lines may break after spaces
/// and hyphens, between ideographs and before opening punctuation, never at a no-break space or word joiner. A soft hyphen (U+00AD)
/// is not shown unless the line breaks after it, where a hyphen-minus is shown in its place (UAX #14 §5.3). Spaces and hard line
/// breaks at a line end are not shown. A word wider than the content width breaks at the last extended grapheme cluster boundary
/// (UAX #29) that fits, at least one cluster per line: the emergency break UAX #14 describes under rule LB3.
/// </para>
/// <para>
/// A paragraph of inline content (<see cref="TextRun"/>s and <see cref="InlineImage"/>s) breaks its lines over the text of all its
/// runs together, an image counting as U+FFFC OBJECT REPLACEMENT CHARACTER. Each run is shown in its own font, size and colour
/// (<c>Tf</c> and the colour operators change inside the line's text object, §9.3 and §8.6.8) on the line's common baseline: the
/// line is as tall as its tallest content, each run's glyph box centred in its own line height and an image standing on the baseline,
/// and never shorter than a line of the paragraph's style. Images end the text object and are painted with <c>Do</c> (§8.9.5).
/// Underlines and strike-throughs are filled rectangles after the text; links are link annotations (§12.5.6.5) over each run's
/// portion of a line.
/// </para>
/// <para>
/// UAX #9, Unicode Bidirectional Algorithm (revision 50, Unicode 16.0.0): the paragraph's embedding levels are resolved once under
/// <see cref="ParagraphStyle.Direction"/> (each hard paragraph separator starting a new bidi paragraph, rule P1), lines are broken
/// in logical order, and each line is split into runs of one level, reset by rule L1 and reordered by L2. Each run is shaped on
/// its own in its direction, right-to-left runs with mirrored glyphs (L4). A line whose runs move is wrapped in a <c>Span</c>
/// marked-content sequence whose <c>ActualText</c> is the line's text in logical order (ISO 32000-2 §14.9.4), so extraction,
/// which reads content order, gets the logical text; a single right-to-left run already carries its own.
/// </para>
/// </remarks>
public sealed class Paragraph : FlowBlock
{
    private const char SoftHyphen = '\u00AD';
    private const char ObjectReplacement = '\uFFFC';

    private static readonly CosName ActualTextKey = new("ActualText");

    /// <summary>The centre of an underline below the baseline, in ems (the AFM <c>UnderlinePosition</c> of the standard fonts).</summary>
    private const double UnderlinePosition = -0.1;

    /// <summary>The thickness of underlines and strike-throughs, in ems (the AFM <c>UnderlineThickness</c> of the standard fonts).</summary>
    private const double UnderlineThickness = 0.05;

    /// <summary>The pieces of the content: runs and images, empty runs left out.</summary>
    private readonly InlineElement[] _pieces;

    /// <summary>The text style of each piece (null for images).</summary>
    private readonly TextStyle?[] _styles;

    /// <summary>Where each piece starts in <see cref="Text"/>, with the text's length at the end.</summary>
    private readonly int[] _starts;

    /// <summary>True for a paragraph made from a string: its one run is not an inline structure part.</summary>
    private readonly bool _plain;

    /// <summary>True when the content has a <see cref="PageReference"/> or a <see cref="Footnote"/>: the paragraph is laid out as a copy with the numbers filled in.</summary>
    private readonly bool _references;

    /// <summary>True for a copy whose runs cite footnotes (<see cref="TextRun.Cites"/>): each line reserves room for its notes.</summary>
    private readonly bool _cites;

    /// <summary>What a page reference shows before its page is known, and is measured as for table columns.</summary>
    private const string UnknownPageNumber = "0";

    /// <summary>Gets whether the paragraph was made from a string: one run, no inline parts, so it is tagged as one leaf.</summary>
    internal bool IsPlain => _plain;

    /// <summary>Creates a paragraph with structure type <c>P</c>.</summary>
    /// <param name="text">The text. Hard line breaks force line breaks and are not shown; soft hyphens show only at a break.</param>
    /// <param name="style">The style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="style"/> is null.</exception>
    public Paragraph(string text, ParagraphStyle style)
        : base("P")
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        Text = text;
        Style = style;
        _plain = true;
        TextRun run = new(text);
        Content = [run];
        _pieces = text.Length == 0 ? [] : [run];
        _styles = text.Length == 0 ? [] : [style.TextStyle];
        _starts = text.Length == 0 ? [0] : [0, text.Length];
    }

    /// <summary>Creates a paragraph of inline content with structure type <c>P</c>: runs of text in their own styles, and images.</summary>
    /// <param name="content">The runs and images, in order. Runs without a style use <paramref name="style"/>'s text style.</param>
    /// <param name="style">The paragraph's style: line height, alignment, indent, spacing, and the text style of unstyled runs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/>, one of its elements, or <paramref name="style"/> is null.</exception>
    public Paragraph(IEnumerable<InlineElement> content, ParagraphStyle style)
        : base("P")
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(style);
        Style = style;
        InlineElement[] elements = [.. content];
        List<InlineElement> pieces = [];
        List<TextStyle?> styles = [];
        List<int> starts = [];
        var text = new StringBuilder();
        foreach (InlineElement element in elements)
        {
            ArgumentNullException.ThrowIfNull(element, nameof(content));
            if (element is TextRun run)
            {
                if (run.Text.Length == 0)
                {
                    continue;
                }

                _cites |= run.Cites is not null;

                starts.Add(text.Length);
                pieces.Add(run);
                styles.Add(run.Style ?? style.TextStyle);
                text.Append(run.Text);
            }
            else if (element is PageReference reference)
            {
                starts.Add(text.Length);
                pieces.Add(reference);
                styles.Add(reference.Style ?? style.TextStyle);
                text.Append(UnknownPageNumber[0]);
                _references = true;
            }
            else if (element is Footnote footnote)
            {
                starts.Add(text.Length);
                pieces.Add(footnote);
                styles.Add(Footnote.MarkerStyle(footnote.Style ?? style.TextStyle));
                text.Append(UnknownPageNumber[0]);
                _references = true;
            }
            else
            {
                starts.Add(text.Length);
                pieces.Add(element);
                styles.Add(null);
                text.Append(ObjectReplacement);
            }
        }

        starts.Add(text.Length);
        Content = elements;
        Text = text.ToString();
        _pieces = [.. pieces];
        _styles = [.. styles];
        _starts = [.. starts];
    }

    /// <summary>The runs and images; for a paragraph made from a string, one run of its text.</summary>
    public IReadOnlyList<InlineElement> Content { get; }

    /// <summary>The text; for inline content, the text of every run with U+FFFC in place of each image.</summary>
    public string Text { get; }

    /// <summary>The style.</summary>
    public ParagraphStyle Style { get; }

    /// <summary>The paragraph a copy with its page references filled in was made from, or null for a paragraph made by the caller.</summary>
    internal Paragraph? Origin { get; private init; }

    /// <summary>
    /// A copy of this paragraph with each <see cref="PageReference"/> replaced by a run of the page number <paramref name="references"/>
    /// found for it, and each <see cref="Footnote"/> by a raised run of its number linking to its note.
    /// </summary>
    internal Paragraph WithPageNumbers(FlowReferences references)
    {
        var content = new InlineElement[Content.Count];
        for (int index = 0; index < content.Length; index++)
        {
            InlineElement element = Content[index];
            content[index] = element switch
            {
                PageReference reference => new TextRun(references.PageNumberText(reference), reference.Style ?? Style.TextStyle) { StructureType = reference.StructureType, Language = reference.Language },
                Footnote footnote => new TextRun(references.FootnoteNumber(footnote), Footnote.MarkerStyle(footnote.Style ?? Style.TextStyle))
                {
                    StructureType = footnote.StructureType,
                    Language = footnote.Language,
                    Target = references.NoteOf(footnote),
                    Cites = footnote,
                },
                _ => element,
            };
        }

        return new Paragraph(content, Style) { StructureType = StructureType, Language = Language, Id = Id, Origin = this };
    }

    internal override void Validate(int index)
    {
        Span<char> buffer = stackalloc char[2];
        for (int piece = 0; piece < _pieces.Length; piece++)
        {
            switch (_pieces[piece])
            {
                case TextRun { Link: not null, Destination: not null }:
                    throw new ArgumentException($"A run of paragraph {index} has both a link and a destination; a run links to one target.");
                case PageReference reference when !(reference.Style ?? Style.TextStyle).Font.CanEncode("0123456789?"):
                    throw new ArgumentException(
                        $"A page reference of paragraph {index} is in the font {(reference.Style ?? Style.TextStyle).Font.Name}, which cannot encode the digits of a page number.");
                case Leader leader when !leader.Style.Font.CanEncode(leader.Text):
                    throw new ArgumentException($"A leader of paragraph {index} has text the font {leader.Style.Font.Name} cannot encode.");
            }

            if (_styles[piece] is not { } style || _pieces[piece] is PageReference or Footnote)
            {
                continue;
            }

            ReadOnlySpan<char> text = Text.AsSpan(_starts[piece], _starts[piece + 1] - _starts[piece]);
            foreach (Rune rune in text.EnumerateRunes())
            {
                if (rune.IsBmp && ((char)rune.Value == SoftHyphen || IsHardBreak((char)rune.Value)))
                {
                    continue;
                }

                int length = rune.EncodeToUtf16(buffer);
                if (!style.Font.CanEncode(buffer[..length]))
                {
                    throw new ArgumentException(
                        $"The text of paragraph {index} has U+{rune.Value:X4}, which the font {style.Font.Name} cannot encode.");
                }
            }

            if (text.Contains(SoftHyphen) && !style.Font.CanEncode("-"))
            {
                throw new ArgumentException(
                    $"The text of paragraph {index} has soft hyphens, and the font {style.Font.Name} cannot encode the hyphen shown at a break.");
            }
        }
    }

    /// <summary>
    /// Checks that the paragraph can be set in vertical columns: every font it shows text in is a horizontal font with a vertical
    /// variant (an embedded font; a Standard 14 font has no vertical metrics, ISO 32000-2 §9.7.4.3).
    /// </summary>
    internal override void ValidateVertical(int index)
    {
        if (_pieces.Any(static piece => piece is Footnote))
        {
            throw new ArgumentException($"Paragraph {index} is in a vertical section and cites a footnote; footnotes are not supported in vertical writing. Put it in a horizontal section.");
        }

        foreach (TextStyle? style in _styles.Append(Style.TextStyle))
        {
            if (style is not null)
            {
                ValidateVerticalFont(style, $"Paragraph {index}");
            }
        }
    }

    /// <summary>Throws when <paramref name="style"/>'s font cannot show text in vertical columns, naming <paramref name="what"/> uses it.</summary>
    internal static void ValidateVerticalFont(TextStyle style, string what)
    {
        if (style.Font.WritingMode != WritingMode.Horizontal)
        {
            throw new ArgumentException(
                $"{what} is in the vertical font {style.Font.Name}; give it the horizontal font, whose vertical variant the layout shows upright text in.");
        }

        if (style.Font.Font is not PdfType0Font)
        {
            throw new ArgumentException(
                $"{what} is in a vertical section, and its font {style.Font.Name} has no vertical writing mode: a Standard 14 font has no vertical metrics "
                + "(ISO 32000-2 §9.7.4.3). Use an embedded TrueType or OpenType font.");
        }
    }

    internal override ContentWidths MeasureWidths(FlowServices services)
    {
        byte[]? levels = ResolveLevels(services.Bidi);
        try
        {
            var breaks = new List<BreakOpportunity>();
            services.LineBreaker.FindBreaks(Text, breaks);
            AddHyphenationPoints(breaks, levels, null);
            return MeasureWidths(services.Shaper, breaks, levels);
        }
        finally
        {
            if (levels is not null)
            {
                ArrayPool<byte>.Shared.Return(levels);
            }
        }
    }

    private ContentWidths MeasureWidths(ITextShaper shaper, List<BreakOpportunity> breaks, byte[]? levels)
    {
        double min = 0;
        double max = 0;
        int start = 0;
        int lineStart = 0;
        foreach (BreakOpportunity opportunity in breaks)
        {
            // The pieces between break opportunities are unbreakable; the lines between mandatory breaks are the unwrapped widths.
            double indent = start == 0 ? Style.FirstLineIndent : 0;
            bool hyphen = ShowsHyphen(opportunity);
            min = Math.Max(min, indent + Measure(shaper, start, TrimEnd(Text, start, opportunity.Position), hyphen, levels));
            if (opportunity.Mandatory)
            {
                double lineIndent = lineStart == 0 ? Style.FirstLineIndent : 0;
                max = Math.Max(max, lineIndent + Measure(shaper, lineStart, TrimEnd(Text, lineStart, opportunity.Position), false, levels));
                lineStart = opportunity.Position;
            }

            start = opportunity.Position;
        }

        return new(min, Math.Max(min, max));
    }

    internal override void LayOut(FlowContext context)
    {
        if (_references && context.References is { } references)
        {
            WithPageNumbers(references).LayOut(context);
            return;
        }

        FlowServices services = context.Services;
        byte[]? levels = ResolveLevels(services.Bidi);
        try
        {
            var breaks = new List<BreakOpportunity>();
            services.LineBreaker.FindBreaks(Text, breaks);
            AddHyphenationPoints(breaks, levels, context);
            LayOut(context, breaks, levels);
        }
        finally
        {
            if (levels is not null)
            {
                ArrayPool<byte>.Shared.Return(levels);
            }
        }
    }

    /// <summary>
    /// The bidi levels of <see cref="Text"/> (UAX #9 P1 to I2) followed by room for one line's levels, pooled; null when every
    /// level is 0 (left-to-right text in a left-to-right paragraph), which needs no reordering.
    /// </summary>
    private byte[]? ResolveLevels(IBidiResolver bidi)
    {
        if (Text.Length == 0)
        {
            return null;
        }

        byte[] levels = ArrayPool<byte>.Shared.Rent(Text.Length * 2);
        bidi.Resolve(Text, Style.Direction, levels.AsSpan(0, Text.Length));
        if (levels.AsSpan(0, Text.Length).ContainsAnyExcept((byte)0))
        {
            return levels;
        }

        ArrayPool<byte>.Shared.Return(levels);
        return null;
    }

    private void LayOut(FlowContext context, List<BreakOpportunity> breaks, byte[]? levels)
    {
        FlowServices services = context.Services;
        ParagraphStyle style = Style;

        context.AddSpace(style.SpaceBefore);
        double strutAdvance = style.LineAdvance;
        double strutAscent = style.Font.Ascent * style.FontSize / 1000;
        double strutDescent = style.Font.Descent * style.FontSize / 1000;
        double strutLeading = (strutAdvance - (strutAscent - strutDescent)) / 2;
        var runs = new List<LineRun>();
        bool begun = false;
        int maxHyphenated = style.Hyphenation?.MaxConsecutiveLines ?? int.MaxValue;
        int hyphenated = 0;
        int continuationEnd = -1;

        int start = 0;
        int next = 0;
        bool first = true;
        while (start < Text.Length && next < breaks.Count)
        {
            // Room first: the line is measured against the width of the page it lands on.
            context.EnsureRoom(strutAdvance);
            int page = context.PageCount;
            double indent = first ? style.FirstLineIndent : 0;
            double available = context.Width - indent;
            int chosen = -1;
            int end = start;
            double width = 0;
            bool hyphen = false;
            for (int candidate = next; candidate < breaks.Count; candidate++)
            {
                BreakOpportunity opportunity = breaks[candidate];
                if (opportunity.Hyphen && hyphenated >= maxHyphenated)
                {
                    // MaxConsecutiveLines: no further line in a row ends at an automatic point.
                    continue;
                }

                int candidateEnd = TrimEnd(Text, start, opportunity.Position);
                bool candidateHyphen = ShowsHyphen(opportunity);
                double candidateWidth = Measure(services.Shaper, start, candidateEnd, candidateHyphen, levels);
                bool fits = candidateWidth <= available + 1e-9;
                if (!fits && chosen >= 0)
                {
                    break;
                }

                (chosen, end, width, hyphen) = (candidate, candidateEnd, candidateWidth, candidateHyphen);
                if (opportunity.Mandatory || !fits)
                {
                    break;
                }
            }

            int resume = breaks[chosen].Position;
            bool isLast = breaks[chosen].Mandatory;
            if (width > available + 1e-9)
            {
                // Nothing up to the first opportunity fits: an emergency break inside it, at a grapheme cluster boundary.
                int emergency = EmergencyBreak(services.Shaper, start, end, available, levels, out double emergencyWidth);
                if (emergency < end)
                {
                    (end, resume, width, hyphen, isLast) = (emergency, emergency, emergencyWidth, false, false);
                }
            }

            Segment(services, start, end, width, hyphen, runs, levels);
            (double above, double below) = LineBox(runs);
            double lineAdvance = strutAdvance;
            double baseline = context.CursorY - strutLeading - strutAscent;
            if (above > strutLeading + strutAscent || below > strutAdvance - (strutLeading + strutAscent))
            {
                // Content taller than the paragraph's own line: the line grows, and may no longer fit on this page.
                above = Math.Max(above, strutLeading + strutAscent);
                lineAdvance = above + Math.Max(below, strutAdvance - (strutLeading + strutAscent));
                context.EnsureRoom(lineAdvance);
                if (context.PageCount != page)
                {
                    continue;
                }

                baseline = context.CursorY - above;
            }

            List<Footnote>? notes = _cites ? FootnotesIn(start, end) : null;
            if (notes is not null && !context.ReserveFootnotes(notes, lineAdvance))
            {
                // The notes do not fit below the line: the line moves to the next page with them.
                continue;
            }

            // §14.9.4: a word broken at an automatic point reads back whole: its first part carries the word, the rest nothing.
            bool automatic = hyphen && breaks[chosen].Hyphen && end == breaks[chosen].Position;
            Replacement[]? replacements = Replacements(start, end, automatic, continuationEnd);

            // UAX #9 L2: visual order. Extraction reads content order, so a line whose runs moved carries its logical text (§14.9.4).
            string? logical = (levels is not null && services.Bidi.ReorderLine(CollectionsMarshal.AsSpan(runs)))
                || (context.Vertical && (replacements is not null || MixesOrientations(start, end)))
                ? Replaced(start, end, hyphen, replacements).Replace(ObjectReplacement.ToString(), string.Empty, StringComparison.Ordinal)
                : null;
            context.PlaceMarkers(baseline);
            if (!begun)
            {
                context.BeginBlock(this);
                begun = true;
            }

            if (context.Drawing && context.Vertical)
            {
                DrawVerticalLine(context, CollectionsMarshal.AsSpan(runs), context.Left + indent, available, baseline, isLast, hyphen ? end : -1, logical);
            }
            else if (context.Drawing)
            {
                DrawLine(context, CollectionsMarshal.AsSpan(runs), context.Left + indent, available, baseline, isLast, hyphen ? end : -1, logical, replacements);
            }

            if (notes is not null)
            {
                context.CiteFootnotes(notes, context.Left + indent);
            }

            context.Advance(lineAdvance);
            hyphenated = hyphen ? hyphenated + 1 : 0;
            continuationEnd = automatic ? WordAround(end).End : -1;

            next = resume == breaks[chosen].Position ? chosen + 1 : chosen;
            start = resume;
            first = false;
        }

        if (!begun)
        {
            context.BeginBlock(this);
        }

        context.EndBlock();
        context.AddSpace(style.SpaceAfter);
    }

    /// <summary>The footnotes the runs from <paramref name="start"/> to <paramref name="end"/> cite, in order; null when none.</summary>
    private List<Footnote>? FootnotesIn(int start, int end)
    {
        List<Footnote>? notes = null;
        for (int piece = PieceAt(start); piece < _pieces.Length && _starts[piece] < end; piece++)
        {
            if (_pieces[piece] is TextRun { Cites: { } footnote } && _starts[piece] >= start)
            {
                (notes ??= []).Add(footnote);
            }
        }

        return notes;
    }

    /// <summary>
    /// Splits the line from <paramref name="start"/> to <paramref name="end"/> into one run per piece and, with bidi
    /// <paramref name="levels"/>, per level after rule L1, in logical order.
    /// </summary>
    private void Segment(FlowServices services, int start, int end, double width, bool hyphen, List<LineRun> runs, byte[]? levels)
    {
        runs.Clear();
        ITextShaper shaper = services.Shaper;
        if (levels is not null)
        {
            SegmentLevels(services, start, end, hyphen, runs, levels);
            return;
        }

        int firstPiece = PieceAt(start);
        if (start < end && _starts[firstPiece + 1] >= end)
        {
            runs.Add(new LineRun(start, end - start, width, firstPiece));
            return;
        }

        for (int piece = firstPiece; piece < _pieces.Length && _starts[piece] < end; piece++)
        {
            int from = Math.Max(start, _starts[piece]);
            int to = Math.Min(end, _starts[piece + 1]);
            runs.Add(new LineRun(from, to - from, MeasurePiece(shaper, piece, from, to, hyphen && to == end, null), piece));
        }
    }

    /// <summary>
    /// <see cref="Segment"/> with bidi levels: the line's levels (after the paragraph's, in <paramref name="levels"/>) with
    /// rule L1 applied, then one run per piece and level, each measured in its direction.
    /// </summary>
    private void SegmentLevels(FlowServices services, int start, int end, bool hyphen, List<LineRun> runs, byte[] levels)
    {
        int paragraphLevel = start < Text.Length ? levels[start] >> 7 : 0;
        Span<byte> line = levels.AsSpan(Text.Length + start, end - start);
        for (int index = 0; index < line.Length; index++)
        {
            line[index] = (byte)(levels[start + index] & UnicodeBidi.LevelMask);
        }

        services.Bidi.ResetWhitespace(Text.AsSpan(start, end - start), paragraphLevel, line);
        for (int piece = PieceAt(start); piece < _pieces.Length && _starts[piece] < end; piece++)
        {
            int from = Math.Max(start, _starts[piece]);
            int to = Math.Min(end, _starts[piece + 1]);
            if (from == to)
            {
                runs.Add(new LineRun(from, 0, MeasurePiece(services.Shaper, piece, from, to, hyphen && to == end, null), piece, paragraphLevel));
            }

            while (from < to)
            {
                int level = line[from - start];
                int next = from + 1;
                while (next < to && line[next - start] == level)
                {
                    next++;
                }

                bool rightToLeft = (level & 1) != 0;
                runs.Add(new LineRun(from, next - from, MeasurePiece(services.Shaper, piece, from, next, hyphen && next == end, rightToLeft), piece, level));
                from = next;
            }
        }
    }

    /// <summary>How far the runs reach above and below the baseline: each text run's glyph box centred in its own line height, images standing on it.</summary>
    private (double Above, double Below) LineBox(List<LineRun> runs)
    {
        double above = 0;
        double below = 0;
        foreach (LineRun run in runs)
        {
            if (_styles[run.Piece] is { } style)
            {
                if (style.Rise != 0)
                {
                    // A raised run (a footnote marker) needs its glyphs' room, not a line of its own: it does not open the line up.
                    above = Math.Max(above, style.Ascent + style.Rise);
                    below = Math.Max(below, -style.Descent - style.Rise);
                    continue;
                }

                double advance = Style.LineHeight * style.FontSize;
                double leading = (advance - (style.Ascent - style.Descent)) / 2;
                above = Math.Max(above, leading + style.Ascent);
                below = Math.Max(below, leading - style.Descent);
            }
            else if (_pieces[run.Piece] is Leader { Style: var leader })
            {
                double advance = Style.LineHeight * leader.FontSize;
                double leading = (advance - (leader.Ascent - leader.Descent)) / 2;
                above = Math.Max(above, leading + leader.Ascent);
                below = Math.Max(below, leading - leader.Descent);
            }
            else
            {
                above = Math.Max(above, ((InlineImage)_pieces[run.Piece]).Height);
            }
        }

        return (above, below);
    }

    /// <summary>
    /// Draws one line; <paramref name="hyphenAt"/> is the line end when it breaks at a soft hyphen or hyphenation point, otherwise -1,
    /// and <paramref name="replacements"/> the parts of words broken at hyphenation points, shown with their replacement text.
    /// </summary>
    private void DrawLine(FlowContext context, ReadOnlySpan<LineRun> runs, double left, double available, double baseline, bool isLast, int hyphenAt, string? logical, Replacement[]? replacements)
    {
        ParagraphStyle style = Style;
        double width = 0;
        int spaces = 0;
        bool wordSpacing = false;
        bool leader = false;
        foreach (LineRun run in runs)
        {
            width += run.Width;
            if (_styles[run.Piece] is { } runStyle)
            {
                spaces += Text.AsSpan(run.Start, run.Length).Count(' ');
                wordSpacing |= runStyle.Font.AppliesWordSpacing;
            }

            leader |= _pieces[run.Piece] is Leader;
        }

        if (width == 0 && spaces == 0 && !leader)
        {
            return;
        }

        // A leader takes the space the line leaves: the line is neither aligned nor justified.
        double fill = leader ? Math.Max(0, available - width) : 0;
        double x = leader ? left : style.Alignment switch
        {
            TextAlignment.Right => left + available - width,
            TextAlignment.Center => left + ((available - width) / 2),
            _ => left,
        };
        double extra = !leader && style.Alignment == TextAlignment.Justify && !isLast && spaces > 0 ? Math.Max(0, available - width) / spaces : 0;
        if (wordSpacing)
        {
            // Content streams carry four decimals: round Tw down so a justified line never passes the right edge.
            extra = Math.Floor(extra * 10000) / 10000;
        }

        PdfCanvas canvas = context.Canvas;
        bool inText = false;
        bool spacingSet = false;
        bool positioned = false;
        PdfCanvasFont? font = null;
        double fontSize = 0;
        PdfColor? color = null;
        List<(double X, double Width, int Piece)>? decorated = null;
        if (logical is not null)
        {
            // The runs are in visual order: the line's text in logical order replaces them for extraction (§14.9.4).
            canvas.BeginMarkedContent("Span", new CosDictionary { [ActualTextKey] = TextString(logical) });
        }

        foreach (LineRun run in runs)
        {
            InlineElement element = _pieces[run.Piece];
            if (_styles[run.Piece] is not { } runStyle)
            {
                if (inText)
                {
                    canvas.EndText();
                    inText = false;
                }

                if (element is Leader filler)
                {
                    DrawLeader(context, filler, x, baseline, run.Width + fill);
                    x += run.Width + fill;
                    fill = 0;
                    positioned = false;
                    font = null;
                    color = null;
                    continue;
                }

                var image = (InlineImage)element;
                context.BeginPart(new FlowPart(element.StructureType, element, element.Language));
                canvas.DrawImage(image.Image, x, baseline, image.Width, image.Height);
                context.EndPart();
                x += run.Width;
                positioned = false;
                font = null;
                continue;
            }

            if (!inText)
            {
                canvas.BeginText();
                inText = true;
            }

            if (!ReferenceEquals(font, runStyle.Font) || fontSize != runStyle.FontSize)
            {
                canvas.SetFont(runStyle.Font, runStyle.FontSize);
                (font, fontSize) = (runStyle.Font, runStyle.FontSize);
            }

            if (!spacingSet)
            {
                if (wordSpacing && extra != context.WordSpacing)
                {
                    canvas.SetWordSpacing(extra);
                    context.WordSpacing = extra;
                }

                spacingSet = true;
            }

            if (runStyle.Color != color)
            {
                canvas.SetFillColor(runStyle.Color ?? PdfColor.FromGray(0));
                color = runStyle.Color;
            }

            if (!positioned)
            {
                canvas.SetTextMatrix(new Matrix(1, 0, 0, 1, x, baseline));
                positioned = true;
            }

            int runEnd = run.Start + run.Length;
            if (!_plain)
            {
                context.BeginPart(new FlowPart(PartType(context, element), element, element.Language));
            }

            if (runStyle.Rise != 0)
            {
                // §9.3.7: a footnote marker is raised with Ts for its run only.
                canvas.SetTextRise(runStyle.Rise);
            }

            if (logical is null && replacements is not null)
            {
                ShowReplaced(context, run, runStyle, runEnd == hyphenAt, extra, replacements);
            }
            else
            {
                ShowRun(context, run.Start, runEnd, runEnd == hyphenAt, runStyle, run.RightToLeft, extra);
            }

            if (runStyle.Rise != 0)
            {
                canvas.SetTextRise(0);
            }

            if (!_plain)
            {
                context.EndPart();
            }

            double advance = run.Width + (extra * Text.AsSpan(run.Start, run.Length).Count(' '));
            if (runStyle.Underline || runStyle.StrikeThrough || element is TextRun { Link: not null } || IsDestinationLink(context, element))
            {
                (decorated ??= []).Add((x, advance, run.Piece));
            }

            x += advance;
        }

        if (inText)
        {
            canvas.EndText();
        }

        if (logical is not null)
        {
            canvas.EndMarkedContent();
        }

        if (color is not null)
        {
            canvas.SetFillColor(PdfColor.FromGray(0));
        }

        if (decorated is not null)
        {
            Decorate(context, decorated, baseline);
        }
    }

    /// <summary>
    /// Draws one line of a vertical section as a column (issue #688). The content area is turned (<see cref="FlowContext.Rotated"/>):
    /// x runs down the column and the line's glyph box is centred across it. Upright text is shown in the font's vertical variant
    /// (<c>Identity-V</c>) with its text matrix turned back upright, its pen on the column's centre line (ISO 32000-2 §9.2.4, Figure 55:
    /// the vertical origin sits at the pen); other text is shown in the horizontal font along the turned baseline, so it reads a quarter
    /// turn clockwise; an <see cref="TextRun.Upright"/> run is set across the column in one em. A line mixing orientations carries its
    /// logical text in <paramref name="logical"/> (§14.9.4).
    /// </summary>
    private void DrawVerticalLine(FlowContext context, ReadOnlySpan<LineRun> runs, double top, double available, double baseline, bool isLast, int hyphenAt, string? logical)
    {
        ParagraphStyle style = Style;
        ITextShaper turned = context.Services.Shaper is VerticalTextShaper vertical ? vertical.Horizontal : context.Services.Shaper;
        double length = 0;
        int spaces = 0;
        bool wordSpacing = false;
        bool leader = false;
        foreach (LineRun run in runs)
        {
            length += run.Width;
            if (_styles[run.Piece] is { } runStyle)
            {
                spaces += Text.AsSpan(run.Start, run.Length).Count(' ');
                wordSpacing |= runStyle.Font.AppliesWordSpacing;
            }

            leader |= _pieces[run.Piece] is Leader;
        }

        if (length == 0 && spaces == 0 && !leader)
        {
            return;
        }

        // Alignment runs along the column: start (left) is the top, end (right) the bottom.
        double fill = leader ? Math.Max(0, available - length) : 0;
        double x = leader ? top : style.Alignment switch
        {
            TextAlignment.Right => top + available - length,
            TextAlignment.Center => top + ((available - length) / 2),
            _ => top,
        };
        double extra = !leader && style.Alignment == TextAlignment.Justify && !isLast && spaces > 0 ? Math.Max(0, available - length) / spaces : 0;
        if (wordSpacing)
        {
            extra = Math.Floor(extra * 10000) / 10000;
        }

        PdfCanvas canvas = context.Canvas;
        bool inText = false;
        PdfCanvasFont? font = null;
        double fontSize = 0;
        PdfColor? color = null;
        List<(double X, double Width, int Piece)>? decorated = null;
        if (logical is not null)
        {
            canvas.BeginMarkedContent("Span", new CosDictionary { [ActualTextKey] = TextString(logical) });
        }

        if (wordSpacing && extra != context.WordSpacing)
        {
            canvas.SetWordSpacing(extra);
            context.WordSpacing = extra;
        }

        foreach (LineRun run in runs)
        {
            InlineElement element = _pieces[run.Piece];
            if (_styles[run.Piece] is not { } runStyle)
            {
                if (inText)
                {
                    canvas.EndText();
                    inText = false;
                }

                if (element is Leader filler)
                {
                    DrawLeader(context, filler, x, baseline, run.Width + fill);
                    x += run.Width + fill;
                    fill = 0;
                }
                else
                {
                    var image = (InlineImage)element;
                    context.BeginPart(new FlowPart(element.StructureType, element, element.Language));
                    canvas.DrawImage(image.Image, x, baseline, image.Width, image.Height);
                    context.EndPart();
                    x += run.Width;
                }

                font = null;
                color = null;
                continue;
            }

            if (!inText)
            {
                canvas.BeginText();
                inText = true;
            }

            if (runStyle.Color != color)
            {
                canvas.SetFillColor(runStyle.Color ?? PdfColor.FromGray(0));
                color = runStyle.Color;
            }

            int runEnd = run.Start + run.Length;
            if (!_plain)
            {
                context.BeginPart(new FlowPart(PartType(context, element), element, element.Language));
            }

            double runStart = x;
            string shown = Shown(run.Start, runEnd, runEnd == hyphenAt);
            double centre = baseline + ((runStyle.Ascent + runStyle.Descent) / 2);
            if (element is TextRun { Upright: true })
            {
                // Tate-chu-yoko: the run across the column, squeezed into one em, its glyph box centred in the em square.
                double em = runStyle.FontSize;
                double width = turned.Measure(shown, runStyle);
                double squeeze = width > em ? em / width : 1;
                SetFont(canvas, runStyle.Font, runStyle.FontSize, ref font, ref fontSize);
                canvas.SetTextMatrix(new Matrix(0, squeeze, -1, 0, x + (em / 2) + ((runStyle.Ascent + runStyle.Descent) / 2), centre - (width * squeeze / 2)));
                ShapedRun shaped = turned.Shape(shown, runStyle);
                canvas.ShowText(shaped.Glyphs, shaped.Adjustments);
                x += em;
            }
            else
            {
                for (int from = 0; from < shown.Length;)
                {
                    int to = VerticalOrientation.SegmentEnd(shown, from, out bool upright);
                    string segment = shown[from..to];
                    if (upright)
                    {
                        PdfCanvasFont verticalFont = runStyle.VerticalFont;
                        SetFont(canvas, verticalFont, runStyle.FontSize, ref font, ref fontSize);
                        canvas.SetTextMatrix(new Matrix(0, 1, -1, 0, x, centre));
                        ShapedText glyphs = verticalFont.Shape(segment, runStyle.VerticalShaping);
                        canvas.ShowText(glyphs);
                        x += glyphs.MeasureWidth(runStyle.FontSize);
                    }
                    else
                    {
                        SetFont(canvas, runStyle.Font, runStyle.FontSize, ref font, ref fontSize);
                        canvas.SetTextMatrix(new Matrix(1, 0, 0, 1, x, baseline));
                        ShowShaped(context, turned.Shape(segment, runStyle, run.RightToLeft), runStyle, extra);
                        x += turned.Measure(segment, runStyle, run.RightToLeft) + (extra * segment.AsSpan().Count(' '));
                    }

                    from = to;
                }
            }

            if (!_plain)
            {
                context.EndPart();
            }

            if (runStyle.Underline || runStyle.StrikeThrough || element is TextRun { Link: not null } || IsDestinationLink(context, element))
            {
                (decorated ??= []).Add((runStart, x - runStart, run.Piece));
            }
        }

        if (inText)
        {
            canvas.EndText();
        }

        if (logical is not null)
        {
            canvas.EndMarkedContent();
        }

        if (color is not null)
        {
            canvas.SetFillColor(PdfColor.FromGray(0));
        }

        if (decorated is not null)
        {
            Decorate(context, decorated, baseline);
        }
    }

    /// <summary>Sets the canvas font when it differs from the one set last.</summary>
    private static void SetFont(PdfCanvas canvas, PdfCanvasFont next, double size, ref PdfCanvasFont? font, ref double fontSize)
    {
        if (!ReferenceEquals(font, next) || fontSize != size)
        {
            canvas.SetFont(next, size);
            (font, fontSize) = (next, size);
        }
    }

    /// <summary>
    /// Whether the line from <paramref name="start"/> to <paramref name="end"/> mixes upright and turned text in a vertical column: turned
    /// characters other than spaces, or an <see cref="TextRun.Upright"/> run. Extraction then reads it from its <c>ActualText</c>.
    /// </summary>
    private bool MixesOrientations(int start, int end)
    {
        bool upright = false;
        bool turned = false;
        for (int piece = PieceAt(start); piece < _pieces.Length && _starts[piece] < end; piece++)
        {
            if (_pieces[piece] is TextRun { Upright: true })
            {
                return true;
            }

            int to = Math.Min(end, _starts[piece + 1]);
            foreach (Rune rune in Text.AsSpan(Math.Max(start, _starts[piece]), to - Math.Max(start, _starts[piece])).EnumerateRunes())
            {
                if (VerticalOrientation.IsUpright(rune.Value))
                {
                    upright = true;
                }
                else if (!Rune.IsWhiteSpace(rune) && rune.Value != SoftHyphen && rune.Value != ObjectReplacement)
                {
                    turned = true;
                }
            }
        }

        return upright && turned;
    }

    /// <summary>Shapes and shows the part of a run from <paramref name="start"/> to <paramref name="end"/>, its spaces widened by <paramref name="extra"/>.</summary>
    private void ShowRun(FlowContext context, int start, int end, bool hyphen, TextStyle style, bool? rightToLeft, double extra) =>
        ShowShaped(context, context.Services.Shaper.Shape(Shown(start, end, hyphen), style, rightToLeft), style, extra);

    /// <summary>Shows shaped text, its spaces widened by <paramref name="extra"/>.</summary>
    private static void ShowShaped(FlowContext context, ShapedRun shaped, TextStyle style, double extra)
    {
        double[]? adjustments = shaped.Adjustments;
        if (!style.Font.AppliesWordSpacing && extra > 0)
        {
            adjustments ??= new double[shaped.Glyphs.Glyphs.Length];
            AddSpaceAdjustments(shaped.Glyphs, adjustments, -extra * 1000 / style.FontSize);
        }

        context.Canvas.ShowText(shaped.Glyphs, adjustments);
    }

    /// <summary>
    /// Shows a run in parts at the edges of <paramref name="replacements"/>, each part inside one wrapped in a <c>Span</c>
    /// marked-content sequence whose <c>ActualText</c> is the replacement (ISO 32000-2 §14.9.4).
    /// </summary>
    private void ShowReplaced(FlowContext context, LineRun run, TextStyle style, bool hyphen, double extra, Replacement[] replacements)
    {
        int end = run.Start + run.Length;
        for (int from = run.Start; from < end;)
        {
            int to = end;
            string? replacement = null;
            foreach (Replacement candidate in replacements)
            {
                if (candidate.Start <= from && from < candidate.End)
                {
                    (to, replacement) = (Math.Min(candidate.End, end), candidate.Text);
                    break;
                }

                if (candidate.Start > from && candidate.Start < to)
                {
                    to = candidate.Start;
                }
            }

            if (replacement is not null)
            {
                context.Canvas.BeginMarkedContent("Span", new CosDictionary { [ActualTextKey] = TextString(replacement) });
            }

            ShowRun(context, from, to, hyphen && to == end, style, run.RightToLeft, extra);
            if (replacement is not null)
            {
                context.Canvas.EndMarkedContent();
            }

            from = to;
        }
    }

    /// <summary>
    /// The replacement texts of a line from <paramref name="start"/> to <paramref name="end"/>: the rest of a word broken on the line
    /// before (up to <paramref name="continuationEnd"/>) reads as nothing, and a word broken at the line's <paramref name="automatic"/>
    /// hyphenation point reads as the whole word. Null when there are none.
    /// </summary>
    private Replacement[]? Replacements(int start, int end, bool automatic, int continuationEnd)
    {
        Replacement? lead = continuationEnd > start && start < end ? new Replacement(start, Math.Min(continuationEnd, end), string.Empty) : null;
        Replacement? trail = null;
        if (automatic)
        {
            (int wordStart, int wordEnd) = WordAround(end);
            if (wordStart >= start && (lead is not { } first || wordStart >= first.End))
            {
                trail = new Replacement(wordStart, end, Text[wordStart..wordEnd]);
            }
        }

        return (lead, trail) switch
        {
            (null, null) => null,
            ({ } only, null) => [only],
            (null, { } only) => [only],
            ({ } first, { } second) => [first, second],
        };
    }

    /// <summary>The text of a line as shown, with <paramref name="replacements"/> in place of the parts they cover and no hyphen where one ends the line.</summary>
    private string Replaced(int start, int end, bool hyphen, Replacement[]? replacements)
    {
        if (replacements is null)
        {
            return Shown(start, end, hyphen);
        }

        var builder = new StringBuilder();
        int from = start;
        foreach (Replacement replacement in replacements)
        {
            builder.Append(Shown(from, replacement.Start, false)).Append(replacement.Text);
            from = replacement.End;
        }

        return builder.Append(Shown(from, end, hyphen && from < end)).ToString();
    }

    /// <summary>The bounds of the run of letters and marks around <paramref name="position"/>: the word a hyphenation point is in.</summary>
    private (int Start, int End) WordAround(int position)
    {
        int start = position;
        while (start > 0 && IsWordCharacter(Text, start - 1))
        {
            start--;
        }

        int end = position;
        while (end < Text.Length && IsWordCharacter(Text, end))
        {
            end++;
        }

        return (start, end);
    }

    /// <summary>Whether a line ending at <paramref name="opportunity"/> shows a hyphen: at a soft hyphen or an automatic hyphenation point.</summary>
    private bool ShowsHyphen(BreakOpportunity opportunity) =>
        !opportunity.Mandatory && (opportunity.Hyphen || Text[opportunity.Position - 1] == SoftHyphen);

    /// <summary>
    /// Adds the automatic hyphenation points of the paragraph's words to <paramref name="breaks"/> (<see cref="ParagraphStyle.Hyphenation"/>):
    /// for each word of at least <see cref="Hyphenation.MinWordLength"/> letters and marks, inside one run, left to right, with no
    /// break opportunity of its own, in a font that can show a hyphen, the points of the hyphenator for its language.
    /// </summary>
    private void AddHyphenationPoints(List<BreakOpportunity> breaks, byte[]? levels, FlowContext? context)
    {
        if (Style.Hyphenation is not { } hyphenation || hyphenation.Languages.Count == 0 || Text.Length == 0)
        {
            return;
        }

        string? inherited = Language ?? Style.HyphenationLanguage ?? context?.Language;
        List<BreakOpportunity>? points = null;
        int existing = 0;
        bool looked = false;
        string? lastLanguage = null;
        Hyphenator? hyphenator = null;
        int position = 0;
        while (position < Text.Length)
        {
            while (position < Text.Length && IsWordSeparator(Text[position]))
            {
                position++;
            }

            int start = position;
            while (position < Text.Length && !IsWordSeparator(Text[position]))
            {
                position++;
            }

            // The word without the brackets, quotes and punctuation around it; anything else in it (a hyphen, soft hyphen, apostrophe,
            // digit, symbol) leaves it whole.
            int end = position;
            while (start < end && IsEnclosingPunctuation(Text[start]))
            {
                start++;
            }

            while (end > start && IsEnclosingPunctuation(Text[end - 1]))
            {
                end--;
            }

            if (end - start < hyphenation.MinWordLength || !AllWordCharacters(start, end))
            {
                continue;
            }

            int piece = PieceAt(start);
            if (_starts[piece + 1] < end || _pieces[piece] is not TextRun run || _styles[piece] is not { } style || RightToLeft(levels, start, end))
            {
                continue;
            }

            while (existing < breaks.Count && breaks[existing].Position <= start)
            {
                existing++;
            }

            if (existing < breaks.Count && breaks[existing].Position < end)
            {
                // UAX #14 already breaks inside (ideographs): no points of a hyphenator.
                continue;
            }

            string? language = run.Language ?? inherited;
            if (!looked || !string.Equals(language, lastLanguage, StringComparison.OrdinalIgnoreCase))
            {
                (hyphenator, lastLanguage, looked) = (hyphenation.Find(language), language, true);
            }

            if (hyphenator is null)
            {
                continue;
            }

            if (!style.Font.CanEncode("-"))
            {
                context?.ReportOnce(
                    LayoutDiagnostics.CharacterNotEncodable,
                    $"The font {style.Font.Name} cannot encode the hyphen shown at a hyphenation point, so its words are not hyphenated.");
                continue;
            }

            AddPoints(hyphenator, start, end, points ??= []);
        }

        if (points is null)
        {
            return;
        }

        // Merge by position: the points lie inside words, where the breaker found no opportunity.
        var merged = new List<BreakOpportunity>(breaks.Count + points.Count);
        int next = 0;
        foreach (BreakOpportunity opportunity in breaks)
        {
            while (next < points.Count && points[next].Position < opportunity.Position)
            {
                merged.Add(points[next++]);
            }

            merged.Add(opportunity);
        }

        breaks.Clear();
        breaks.AddRange(merged);
    }

    /// <summary>Adds the hyphenation points of the word from <paramref name="start"/> to <paramref name="end"/>.</summary>
    private void AddPoints(Hyphenator hyphenator, int start, int end, List<BreakOpportunity> points)
    {
        const int stackWord = 128;
        int length = end - start;
        bool[]? rented = null;
        Span<bool> flags = length <= stackWord ? stackalloc bool[stackWord] : (rented = ArrayPool<bool>.Shared.Rent(length));
        try
        {
            hyphenator.FindHyphenationPoints(Text.AsSpan(start, length), flags);
            for (int index = 1; index < length; index++)
            {
                if (flags[index])
                {
                    points.Add(new BreakOpportunity(start + index, Mandatory: false, Hyphen: true));
                }
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<bool>.Shared.Return(rented);
            }
        }
    }

    private bool AllWordCharacters(int start, int end)
    {
        for (int index = start; index < end; index++)
        {
            if (!IsWordCharacter(Text, index))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether any of the text from <paramref name="start"/> to <paramref name="end"/> is at an odd (right-to-left) bidi level: never hyphenated.</summary>
    private static bool RightToLeft(byte[]? levels, int start, int end)
    {
        if (levels is null)
        {
            return false;
        }

        for (int index = start; index < end; index++)
        {
            if ((levels[index] & 1) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What separates words for hyphenation: whitespace, and the object replacement character standing for an image.</summary>
    private static bool IsWordSeparator(char character) => char.IsWhiteSpace(character) || character == ObjectReplacement;

    /// <summary>Punctuation that may surround a hyphenated word: brackets, quotes and other punctuation (Ps, Pe, Pi, Pf, Po), not dashes.</summary>
    private static bool IsEnclosingPunctuation(char character) => CharUnicodeInfo.GetUnicodeCategory(character) is
        UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation
        or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation;

    /// <summary>A letter or mark (general categories L and M), the second half of a surrogate pair judged with its first.</summary>
    private static bool IsWordCharacter(string text, int index)
    {
        if (char.IsLowSurrogate(text[index]) && index > 0 && char.IsHighSurrogate(text[index - 1]))
        {
            index--;
        }

        return CharUnicodeInfo.GetUnicodeCategory(text, index) <= UnicodeCategory.EnclosingMark;
    }

    /// <summary>Draws the underlines and strike-throughs of a line and adds the link annotations over its linked runs.</summary>
    private void Decorate(FlowContext context, List<(double X, double Width, int Piece)> decorated, double baseline)
    {
        PdfCanvas canvas = context.Canvas;
        foreach ((double x, double width, int piece) in decorated)
        {
            TextStyle style = _styles[piece]!;
            double thickness = style.FontSize * UnderlineThickness;
            if (style.Underline || style.StrikeThrough)
            {
                // Decorations repeat what the text says: a layout artifact (ISO 32000-2 §14.8.2.2.2).
                context.BeginPart(new FlowPart("Artifact", PdfArtifactType.Layout, null));
                if (style.Underline)
                {
                    Bar(canvas, style, x, baseline + (style.FontSize * UnderlinePosition) - (thickness / 2), width, thickness);
                }

                if (style.StrikeThrough)
                {
                    double middle = style.Font.XHeight > 0 ? style.Font.XHeight * style.FontSize / 2000 : style.FontSize / 4;
                    Bar(canvas, style, x, baseline + middle - (thickness / 2), width, thickness);
                }

                context.EndPart();
            }

            InlineElement element = _pieces[piece];
            PdfRectangle bounds = context.ToPage(new PdfRectangle(x, baseline + style.Rise + style.Descent, x + width, baseline + style.Rise + style.Ascent));
            if (element is TextRun { Link: { } link })
            {
                PdfLinkAnnotation annotation = context.Page.AddLinkAnnotation(bounds, link);
                context.AddAnnotation(new FlowPart(element.StructureType, element, element.Language), annotation);
            }
            else if (IsDestinationLink(context, element) && context.References!.AddLink(context.Page, bounds, (TextRun)element) is { } annotation)
            {
                context.AddAnnotation(new FlowPart(element.StructureType, element, element.Language), annotation);
            }
        }
    }

    /// <summary>Gets whether <paramref name="element"/> is a run linking to a destination or block the flow can reach.</summary>
    private static bool IsDestinationLink(FlowContext context, InlineElement element) =>
        element is TextRun { Link: null } run && (run.Destination is not null || run.Target is not null) && context.References?.CanLink(run) == true;

    /// <summary>The structure type a piece is tagged with: a run linking to a destination nothing names is a <c>Span</c>, not a <c>Link</c>.</summary>
    private static string PartType(FlowContext context, InlineElement element) =>
        element is TextRun { Link: null, StructureType: "Link" } run && (run.Destination is not null || run.Target is not null) && context.References?.CanLink(run) != true
            ? "Span"
            : element.StructureType;

    /// <summary>
    /// Draws a leader filling <paramref name="width"/> from <paramref name="x"/>: as many whole copies of its text as fit, right-aligned so
    /// the leaders of lines ending at the same edge line up, as a layout artifact.
    /// </summary>
    private static void DrawLeader(FlowContext context, Leader leader, double x, double baseline, double width)
    {
        TextStyle style = leader.Style;
        double unit = context.Services.Shaper.Measure(leader.Text, style);
        int count = unit > 0 ? (int)Math.Floor((width + 1e-9) / unit) : 0;
        if (count <= 0)
        {
            return;
        }

        string text = string.Concat(Enumerable.Repeat(leader.Text, count));
        ShapedRun shaped = context.Services.Shaper.Shape(text, style);
        PdfCanvas canvas = context.Canvas;
        context.BeginPart(new FlowPart("Artifact", PdfArtifactType.Layout, null));
        canvas.BeginText();
        canvas.SetFont(style.Font, style.FontSize);
        if (context.WordSpacing != 0)
        {
            canvas.SetWordSpacing(0);
            context.WordSpacing = 0;
        }

        canvas.SetFillColor(style.Color ?? PdfColor.FromGray(0));
        canvas.SetTextMatrix(new Matrix(1, 0, 0, 1, x + width - (count * unit), baseline));
        canvas.ShowText(shaped.Glyphs, shaped.Adjustments);
        canvas.EndText();
        if (style.Color is not null)
        {
            canvas.SetFillColor(PdfColor.FromGray(0));
        }

        context.EndPart();
    }

    /// <summary>Fills a decoration bar in the run's colour.</summary>
    private static void Bar(PdfCanvas canvas, TextStyle style, double x, double y, double width, double thickness)
    {
        canvas.SaveState();
        if (style.Color is { } color)
        {
            canvas.SetFillColor(color);
        }

        canvas.Rectangle(x, y, width, thickness);
        canvas.Fill();
        canvas.RestoreState();
    }

    /// <summary>The end of the line that breaks at <paramref name="position"/>: trailing spaces and hard line breaks are not shown.</summary>
    private static int TrimEnd(string text, int start, int position)
    {
        int end = position;
        while (end > start && (text[end - 1] == ' ' || IsHardBreak(text[end - 1])))
        {
            end--;
        }

        return end;
    }

    /// <summary>The characters of the mandatory breaks of UAX #14 (classes BK, CR, LF and NL).</summary>
    private static bool IsHardBreak(char character) => character is '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029';

    /// <summary>The advance of the content from <paramref name="start"/> to <paramref name="end"/> as shown, piece by piece.</summary>
    private double Measure(ITextShaper shaper, int start, int end, bool hyphen, byte[]? levels)
    {
        double sum = 0;
        for (int piece = PieceAt(start); piece < _pieces.Length && _starts[piece] < end; piece++)
        {
            int from = Math.Max(start, _starts[piece]);
            int to = Math.Min(end, _starts[piece + 1]);
            if (levels is null)
            {
                sum += MeasurePiece(shaper, piece, from, to, hyphen && to == end, null);
                continue;
            }

            // Each directional run is shaped on its own (the levels before L1, which only moves trailing whitespace).
            while (from < to)
            {
                int level = levels[from] & UnicodeBidi.LevelMask;
                int next = from + 1;
                while (next < to && (levels[next] & UnicodeBidi.LevelMask) == level)
                {
                    next++;
                }

                sum += MeasurePiece(shaper, piece, from, next, hyphen && next == end, (level & 1) != 0);
                from = next;
            }
        }

        return sum;
    }

    /// <summary>The advance of the part of one piece from <paramref name="start"/> to <paramref name="end"/> as shown.</summary>
    private double MeasurePiece(ITextShaper shaper, int piece, int start, int end, bool hyphen, bool? rightToLeft)
    {
        if (_styles[piece] is not { } style)
        {
            return _pieces[piece] is InlineImage image ? image.Width : 0;
        }

        if (shaper is VerticalTextShaper && _pieces[piece] is TextRun { Upright: true })
        {
            // Tate-chu-yoko: the run takes one em down the column.
            return style.FontSize;
        }

        ReadOnlySpan<char> text = Text.AsSpan(start, end - start);
        return !hyphen && !text.Contains(SoftHyphen)
            ? shaper.Measure(text, style, rightToLeft)
            : shaper.Measure(Shown(start, end, hyphen), style, rightToLeft);
    }

    /// <summary>The piece holding <paramref name="position"/>, or the piece count at the end of the text.</summary>
    private int PieceAt(int position)
    {
        if (_pieces.Length == 0 || position >= Text.Length)
        {
            return _pieces.Length;
        }

        int low = 0;
        int high = _pieces.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_starts[middle] <= position)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>
    /// The text from <paramref name="start"/> to <paramref name="end"/> as shown: without soft hyphens, and with a hyphen-minus at
    /// the end when <paramref name="hyphen"/> (the line breaks at a soft hyphen).
    /// </summary>
    private string Shown(int start, int end, bool hyphen)
    {
        ReadOnlySpan<char> text = Text.AsSpan(start, end - start);
        if (!hyphen && !text.Contains(SoftHyphen))
        {
            return text.ToString();
        }

        var builder = new StringBuilder(text.Length + 1);
        foreach (char character in text)
        {
            if (character != SoftHyphen)
            {
                builder.Append(character);
            }
        }

        return (hyphen ? builder.Append('-') : builder).ToString();
    }

    /// <summary>
    /// The end of the most extended grapheme clusters (UAX #29) from <paramref name="start"/> that fit <paramref name="available"/>,
    /// at least one.
    /// </summary>
    private int EmergencyBreak(ITextShaper shaper, int start, int end, double available, byte[]? levels, out double width)
    {
        int first = start + StringInfo.GetNextTextElementLength(Text.AsSpan(start, end - start));
        int fitting = first;
        double sum = 0;
        for (int position = start; position < end;)
        {
            int following = position + StringInfo.GetNextTextElementLength(Text.AsSpan(position, end - position));
            sum += Measure(shaper, position, following, hyphen: false, levels);
            if (sum > available + 1e-9)
            {
                break;
            }

            fitting = following;
            position = following;
        }

        // Kerning between clusters is not in the sum: measure the line as shown and give back clusters until it fits.
        width = Measure(shaper, start, fitting, hyphen: false, levels);
        while (width > available + 1e-9 && fitting > first)
        {
            int previous = first;
            for (int position = first; position < fitting;)
            {
                previous = position;
                position += StringInfo.GetNextTextElementLength(Text.AsSpan(position, end - position));
            }

            fitting = previous;
            width = Measure(shaper, start, fitting, hyphen: false, levels);
        }

        return fitting;
    }

    /// <summary>A part of a line, <see cref="Start"/> to <see cref="End"/>, that reads back as <see cref="Text"/> (ISO 32000-2 §14.9.4).</summary>
    private readonly record struct Replacement(int Start, int End, string Text);

    /// <summary>A text string (ISO 32000-2 §7.9.2.2): PDFDocEncoding when ASCII, else UTF-16BE with its byte order mark.</summary>
    private static CosString TextString(string text) =>
        new(text.All(static c => c is >= ' ' and <= '~') ? Encoding.ASCII.GetBytes(text) : [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]);

    /// <summary>Adds <paramref name="adjustment"/> after every glyph that shows a space.</summary>
    private static void AddSpaceAdjustments(ShapedText shaped, double[] adjustments, double adjustment)
    {
        ReadOnlySpan<ShapedGlyph> glyphs = shaped.Glyphs;
        for (int index = 0; index < glyphs.Length; index++)
        {
            if (shaped.Text[glyphs[index].Cluster] == ' ')
            {
                adjustments[index] += adjustment;
            }
        }
    }
}
