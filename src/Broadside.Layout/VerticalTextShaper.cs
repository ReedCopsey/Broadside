using System.Text;

namespace Broadside.Layout.Flow;

/// <summary>
/// The shaper of a vertical section (issue #688): measures upright East Asian text by the vertical advances of the font's vertical
/// variant, shaped with <c>vert</c> and <c>vrt2</c>, and other text (turned a quarter turn clockwise) by its horizontal advances. What it
/// shapes for other callers (list markers, leaders) is shown turned, so <see cref="Shape"/> is the horizontal shaper's.
/// </summary>
/// <remarks>
/// ISO 32000-2 §9.2.4 (w1, the vertical displacement) and §9.7.4.3 (<c>W2</c>); UAX #50, Unicode Vertical Text Layout (not in
/// <c>Specs/</c>): <see cref="VerticalOrientation"/>. Allocates nothing per call beyond what the fonts' measuring does.
/// </remarks>
internal sealed class VerticalTextShaper(ITextShaper horizontal) : ITextShaper
{
    /// <summary>The shaper of turned text.</summary>
    public ITextShaper Horizontal { get; } = horizontal;

    public double Measure(ReadOnlySpan<char> text, TextStyle style, bool? rightToLeft = null)
    {
        double sum = 0;
        for (int start = 0; start < text.Length;)
        {
            int end = VerticalOrientation.SegmentEnd(text, start, out bool upright);
            ReadOnlySpan<char> segment = text[start..end];
            sum += upright
                ? style.VerticalFont.MeasureWidth(segment, style.FontSize, style.VerticalShaping)
                : Horizontal.Measure(segment, style, rightToLeft);
            start = end;
        }

        return sum;
    }

    public ShapedRun Shape(string text, TextStyle style, bool? rightToLeft = null) => Horizontal.Shape(text, style, rightToLeft);
}

/// <summary>
/// Which characters stand upright in vertical text: a simplification of UAX #50's <c>Vertical_Orientation</c> property, upright
/// (<c>U</c>, <c>Tu</c>, <c>Tr</c>) for the East Asian blocks and turned (<c>R</c>) for everything else.
/// </summary>
/// <remarks>
/// UAX #50, Unicode Vertical Text Layout (revision 27). Upright: Hangul Jamo, CJK radicals and symbols through Yi (U+2E80–U+A4CF), Hangul
/// syllables and Jamo extensions, CJK compatibility ideographs, vertical forms, CJK compatibility forms, fullwidth forms, enclosed
/// ideographic supplements, and the supplementary ideographic planes; plus a few symbols CJK text sets upright (§, ©, ®, ±, ×, ÷, ※,
/// and the ellipsis and two-dot leader, which a CJK font's <c>vert</c> feature turns into their vertical forms). Combining marks
/// follow the character before them.
/// </remarks>
internal static class VerticalOrientation
{
    /// <summary>Whether <paramref name="scalar"/> stands upright in vertical text.</summary>
    public static bool IsUpright(int scalar) => scalar switch
    {
        0x00A7 or 0x00A9 or 0x00AE or 0x00B1 or 0x00D7 or 0x00F7 or 0x2025 or 0x2026 or 0x203B => true,
        >= 0x1100 and <= 0x11FF => true,
        >= 0x2E80 and <= 0xA4CF => true,
        >= 0xA960 and <= 0xA97F => true,
        >= 0xAC00 and <= 0xD7FF => true,
        >= 0xF900 and <= 0xFAFF => true,
        >= 0xFE10 and <= 0xFE1F => true,
        >= 0xFE30 and <= 0xFE4F => true,
        >= 0xFF01 and <= 0xFF60 => true,
        >= 0xFFE0 and <= 0xFFE6 => true,
        >= 0x1F200 and <= 0x1F2FF => true,
        >= 0x20000 and <= 0x3FFFD => true,
        _ => false,
    };

    /// <summary>
    /// The end of the run of one orientation that starts at <paramref name="start"/>, and whether it stands upright; combining marks
    /// and joiners belong to the run before them.
    /// </summary>
    public static int SegmentEnd(ReadOnlySpan<char> text, int start, out bool upright)
    {
        Rune.DecodeFromUtf16(text[start..], out Rune first, out int length);
        upright = IsUpright(first.Value);
        int index = start + length;
        while (index < text.Length)
        {
            Rune.DecodeFromUtf16(text[index..], out Rune rune, out length);
            if (IsUpright(rune.Value) != upright && !Follows(rune))
            {
                break;
            }

            index += length;
        }

        return index;
    }

    /// <summary>Whether a character never starts a run of its own: a combining mark, a variation selector or a joiner.</summary>
    private static bool Follows(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.Format;
}
