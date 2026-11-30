using System.Text;
using Broadside.Layout.Flow;

namespace Broadside.Fuzz;

/// <summary>
/// The <c>hyphenation-patterns</c> and <c>hyphenation-compiled</c> targets (issue #675). Patterns: the input as UTF-8 (invalid
/// sequences replaced), split at its first NUL into a pattern list and an exception list, is read by
/// <see cref="Hyphenator.FromPatterns"/>; a malformed list throws <see cref="FormatException"/>, its documented outcome, and anything
/// else is a finding. Compiled: the input is read by <see cref="Hyphenator.Open(ReadOnlySpan{byte})"/>, where damage throws
/// <see cref="InvalidDataException"/>. Every hyphenator built is saved and reopened, and hyphenates words taken from the input,
/// with every point inside the minimums.
/// </summary>
/// <remarks>Liang's algorithm and the hyph-utf8 pattern format; not an ISO 32000-2 clause (the points become §14.9.4 replacement text).</remarks>
internal static class HyphenationTarget
{
    public static void Patterns(ReadOnlySpan<byte> data)
    {
        string text = Encoding.UTF8.GetString(data);
        int split = text.IndexOf('\0', StringComparison.Ordinal);
        Hyphenator hyphenator;
        try
        {
            hyphenator = split < 0
                ? Hyphenator.FromPatterns("und", new StringReader(text))
                : Hyphenator.FromPatterns("und", new StringReader(text[..split]), new StringReader(text[(split + 1)..]));
        }
        catch (FormatException)
        {
            return;
        }

        Exercise(hyphenator, text);
    }

    public static void Compiled(ReadOnlySpan<byte> data)
    {
        Hyphenator hyphenator;
        try
        {
            hyphenator = Hyphenator.Open(data);
        }
        catch (InvalidDataException)
        {
            return;
        }

        Exercise(hyphenator, Encoding.Latin1.GetString(data[..Math.Min(data.Length, 256)]));
    }

    /// <summary>Round-trips the hyphenator through its binary form and hyphenates the runs of letters in <paramref name="text"/>.</summary>
    private static void Exercise(Hyphenator hyphenator, string text)
    {
        using var saved = new MemoryStream();
        hyphenator.Save(saved);
        Hyphenator reopened = Hyphenator.Open(saved.ToArray());
        if (reopened.PatternCount != hyphenator.PatternCount || reopened.ExceptionCount != hyphenator.ExceptionCount)
        {
            throw new InvalidOperationException("The saved patterns read back with other counts.");
        }

        Span<bool> points = stackalloc bool[64];
        Span<bool> again = stackalloc bool[64];
        foreach (string word in text.Split([' ', '\n', '\r', '\t', '\0', '.'], StringSplitOptions.RemoveEmptyEntries).Take(64))
        {
            ReadOnlySpan<char> letters = word.AsSpan(0, Math.Min(word.Length, 64));
            hyphenator.FindHyphenationPoints(letters, points);
            reopened.FindHyphenationPoints(letters, again);
            for (int index = 0; index < letters.Length; index++)
            {
                if (points[index] != again[index])
                {
                    throw new InvalidOperationException("The reopened patterns hyphenate differently.");
                }

                if (points[index] && (index < hyphenator.LeftMin || index > letters.Length - hyphenator.RightMin))
                {
                    throw new InvalidOperationException($"A point at {index} of a {letters.Length}-character word is inside the minimums.");
                }
            }
        }
    }
}
