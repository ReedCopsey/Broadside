using System.Buffers;
using System.Globalization;
using System.Text;

namespace Broadside.Text;

/// <summary>
/// Splits normalized text into the words a search index stores: the word segments of the Unicode word boundary rules (UAX #29,
/// rules WB4 to WB13b) that hold a letter, a digit or an ideograph, with one token per Han ideograph and per Hiragana character.
/// </summary>
/// <remarks>
/// <para>
/// UAX #29 (Unicode text segmentation), §4.1. The Word_Break property is derived from the general category the base class library
/// embeds (<see cref="CharUnicodeInfo"/>, independent of the host's globalization data) and the short lists of punctuation the
/// rules name (MidLetter, MidNum, MidNumLet, Single_Quote, Double_Quote), so no table ships with it.
/// </para>
/// <para>
/// Departures, deliberate for an index feed: there is no dictionary segmentation, so Thai, Lao, Khmer and Myanmar letters (Line_Break
/// SA, excluded from ALetter by UAX #29) group into runs like other letters; emoji and regional indicator rules (WB3c, WB15, WB16)
/// do not apply because such segments hold no letter or digit and are not tokens.
/// </para>
/// </remarks>
internal static class WordSegmenter
{
    /// <summary>The Word_Break classes the rules distinguish.</summary>
    private enum WordBreak : byte
    {
        Other,
        ALetter,
        HebrewLetter,
        Numeric,
        Katakana,
        ExtendNumLet,
        MidLetter,
        MidNum,
        MidNumLet,
        SingleQuote,
        DoubleQuote,

        /// <summary>Extend, Format and ZWJ: absorbed by the character before them (WB4).</summary>
        Extend,

        /// <summary>A Han ideograph or a Hiragana character: a token of its own.</summary>
        Ideograph,
    }

    /// <summary>Adds the tokens of <paramref name="text"/> to <paramref name="tokens"/>, in order.</summary>
    /// <param name="text">The normalized text.</param>
    /// <param name="pageIndex">The page each token reports.</param>
    /// <param name="tokens">The list to add to.</param>
    public static void Tokenize(string text, int pageIndex, List<IndexToken> tokens)
    {
        int i = 0;
        while (i < text.Length)
        {
            WordBreak kind = Classify(text, i, out int width);
            if (kind == WordBreak.Ideograph)
            {
                int end = SkipExtend(text, i + width);
                tokens.Add(new IndexToken(text[i..end], pageIndex, i, end - i));
                i = end;
                continue;
            }

            if (!StartsWord(kind))
            {
                i += width;
                continue;
            }

            int start = i;
            bool hasWordCharacter = kind != WordBreak.ExtendNumLet;
            WordBreak previous = kind;
            i = SkipExtend(text, i + width);
            while (i < text.Length)
            {
                WordBreak next = Classify(text, i, out width);
                if (Joins(previous, next))
                {
                    hasWordCharacter |= next != WordBreak.ExtendNumLet;
                    previous = next;
                    i = SkipExtend(text, i + width);
                    continue;
                }

                // WB6/WB7, WB7b/WB7c and WB11/WB12: one punctuation character between two letters or two numbers.
                int after = SkipExtend(text, i + width);
                int followingWidth = 0;
                WordBreak following = after < text.Length ? Classify(text, after, out followingWidth) : WordBreak.Other;
                if (after < text.Length && JoinsAcross(previous, next, following))
                {
                    previous = following;
                    i = SkipExtend(text, after + followingWidth);
                    continue;
                }

                if (previous == WordBreak.HebrewLetter && next == WordBreak.SingleQuote)
                {
                    // WB7a: a Hebrew letter keeps a single quote after it.
                    i = after;
                }

                break;
            }

            if (hasWordCharacter)
            {
                tokens.Add(new IndexToken(text[start..i], pageIndex, start, i - start));
            }
        }
    }

    private static bool StartsWord(WordBreak kind) =>
        kind is WordBreak.ALetter or WordBreak.HebrewLetter or WordBreak.Numeric or WordBreak.Katakana or WordBreak.ExtendNumLet;

    private static bool IsAHLetter(WordBreak kind) => kind is WordBreak.ALetter or WordBreak.HebrewLetter;

    /// <summary>Whether no boundary falls between two adjacent classes: WB5, WB8, WB9, WB10, WB13, WB13a and WB13b.</summary>
    private static bool Joins(WordBreak previous, WordBreak next) => (previous, next) switch
    {
        _ when (IsAHLetter(previous) || previous == WordBreak.Numeric) && (IsAHLetter(next) || next == WordBreak.Numeric) => true,
        (WordBreak.Katakana, WordBreak.Katakana) => true,
        (WordBreak.ALetter or WordBreak.HebrewLetter or WordBreak.Numeric or WordBreak.Katakana or WordBreak.ExtendNumLet, WordBreak.ExtendNumLet) => true,
        (WordBreak.ExtendNumLet, WordBreak.ALetter or WordBreak.HebrewLetter or WordBreak.Numeric or WordBreak.Katakana) => true,
        _ => false,
    };

    /// <summary>Whether <paramref name="middle"/> joins the classes on either side of it: WB6/WB7, WB7b/WB7c and WB11/WB12.</summary>
    private static bool JoinsAcross(WordBreak previous, WordBreak middle, WordBreak following) =>
        (IsAHLetter(previous) && IsAHLetter(following) && middle is WordBreak.MidLetter or WordBreak.MidNumLet or WordBreak.SingleQuote)
        || (previous == WordBreak.HebrewLetter && following == WordBreak.HebrewLetter && middle == WordBreak.DoubleQuote)
        || (previous == WordBreak.Numeric && following == WordBreak.Numeric && middle is WordBreak.MidNum or WordBreak.MidNumLet or WordBreak.SingleQuote);

    private static int SkipExtend(string text, int at)
    {
        while (at < text.Length && Classify(text, at, out int width) == WordBreak.Extend)
        {
            at += width;
        }

        return at;
    }

    /// <summary>The Word_Break class of the code point at <paramref name="at"/>, and its width in UTF-16 code units.</summary>
    private static WordBreak Classify(string text, int at, out int width)
    {
        if (Rune.DecodeFromUtf16(text.AsSpan(at), out Rune rune, out width) != OperationStatus.Done)
        {
            width = 1;
            return WordBreak.Other;
        }

        int c = rune.Value;
        switch (c)
        {
            case '\'':
                return WordBreak.SingleQuote;
            case '"':
                return WordBreak.DoubleQuote;
            case 0x3A or 0xB7 or 0x387 or 0x55F or 0x5F4 or 0x2027 or 0xFE13 or 0xFE55 or 0xFF1A:
                return WordBreak.MidLetter;
            case 0x2C or 0x3B or 0x37E or 0x589 or 0x60C or 0x60D or 0x66C or 0x7F8 or 0x2044 or 0xFE10 or 0xFE14 or 0xFE50 or 0xFE54 or 0xFF0C or 0xFF1B:
                return WordBreak.MidNum;
            case 0x2E or 0x2018 or 0x2019 or 0x2024 or 0xFE52 or 0xFF07 or 0xFF0E:
                return WordBreak.MidNumLet;
            case 0x202F:
                return WordBreak.ExtendNumLet;
            case 0x200C or 0x200D:
                return WordBreak.Extend;
            case 0x3031 or 0x3032 or 0x3033 or 0x3034 or 0x3035 or 0x309B or 0x309C or 0x30A0 or 0x30FC or 0xFF70:
                return WordBreak.Katakana;
        }

        if (IsHan(c) || c is (>= 0x3041 and <= 0x3096) or (>= 0x309D and <= 0x309F))
        {
            return WordBreak.Ideograph;
        }

        if (c is (>= 0x30A1 and <= 0x30FF) or (>= 0x31F0 and <= 0x31FF) or (>= 0x32D0 and <= 0x32FE) or (>= 0x3300 and <= 0x3357) or (>= 0xFF66 and <= 0xFF9D) or 0x1B000)
        {
            return WordBreak.Katakana;
        }

        switch (Rune.GetUnicodeCategory(rune))
        {
            case UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format:
                return WordBreak.Extend;
            case UnicodeCategory.ConnectorPunctuation:
                return WordBreak.ExtendNumLet;
            case UnicodeCategory.DecimalDigitNumber:
                return WordBreak.Numeric;
            case UnicodeCategory.OtherLetter when c is (>= 0x5D0 and <= 0x5F2) or (>= 0xFB1D and <= 0xFB4F):
                return WordBreak.HebrewLetter;
            case UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
                or UnicodeCategory.OtherLetter or UnicodeCategory.LetterNumber:
                return WordBreak.ALetter;
            default:
                return WordBreak.Other;
        }
    }

    /// <summary>Whether a code point is a Han ideograph (Script=Han): the unified and compatibility ideograph blocks and the ideographic iteration marks.</summary>
    private static bool IsHan(int c) =>
        c is 0x3005 or 0x3007 or (>= 0x3021 and <= 0x3029) or (>= 0x3038 and <= 0x303B)
            or (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF) or (>= 0xF900 and <= 0xFAFF) or (>= 0x20000 and <= 0x3FFFF);
}
