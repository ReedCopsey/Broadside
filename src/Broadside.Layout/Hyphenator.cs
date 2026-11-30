using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Broadside.Layout.Flow;

/// <summary>
/// Finds where a word may be hyphenated, by Frank Liang's algorithm over TeX-style patterns for one language (the format of the
/// hyph-utf8 project's <c>hyph-*.pat.txt</c> and <c>hyph-*.hyp.txt</c> files): every pattern that matches inside the word, the word's
/// boundaries marked with dots, votes a digit between two letters, the largest digit wins, and an odd one allows a break there.
/// Words listed as exceptions take their points from the list instead.
/// </summary>
/// <remarks>
/// <para>
/// F. M. Liang, Word Hy-phen-a-tion by Com-put-er, Stanford University, 1983. Not part of ISO 32000-2: a hyphenation point is a
/// line break opportunity, and the hyphen shown there reads back through the line's replacement text (ISO 32000-2 §14.9.4).
/// </para>
/// <para>
/// Immutable after construction and safe to share across threads and documents. <see cref="FindHyphenationPoints"/> allocates
/// nothing. The patterns live in a trie of sorted arrays; <see cref="Save"/> writes it in a compact binary form that
/// <see cref="Open(Stream)"/> reads back without parsing pattern text.
/// </para>
/// </remarks>
public sealed class Hyphenator
{
    /// <summary>The longest word measured on the stack; longer ones rent their scratch space.</summary>
    private const int StackChars = 128;

    /// <summary>The most letters one pattern may have (its digit count is stored in a byte).</summary>
    private const int MaxPatternLetters = 254;

    /// <summary>The longest language tag a pattern set may carry.</summary>
    private const int MaxLanguageLength = 64;

    private const ushort FormatVersion = 1;

    private static ReadOnlySpan<byte> Magic => "BSHY"u8;

    private readonly Patterns _patterns;

    private Hyphenator(string language, Patterns patterns, int leftMin, int rightMin)
    {
        Language = language;
        _patterns = patterns;
        LeftMin = leftMin;
        RightMin = rightMin;
    }

    /// <summary>Gets the BCP 47 language tag the patterns are for, such as <c>en-US</c> or <c>de-1996</c>.</summary>
    /// <remarks>ISO 32000-2 §14.9.2.</remarks>
    public string Language { get; }

    /// <summary>Gets the fewest characters kept before a hyphenation point (TeX's <c>\lefthyphenmin</c>). The default is 2.</summary>
    public int LeftMin { get; }

    /// <summary>Gets the fewest characters kept after a hyphenation point (TeX's <c>\righthyphenmin</c>). The default is 3.</summary>
    public int RightMin { get; }

    /// <summary>Gets the number of patterns.</summary>
    public int PatternCount => _patterns.PatternCount;

    /// <summary>Gets the number of exception words.</summary>
    public int ExceptionCount => _patterns.Exceptions.Count;

    /// <summary>
    /// Builds a hyphenator from TeX-style patterns, such as a hyph-utf8 <c>hyph-*.pat.txt</c> file: whitespace-separated patterns of
    /// letters with a digit between any two (<c>.hy3ph</c>, <c>he2n</c>), a dot marking a word boundary at either end, and <c>%</c>
    /// starting a comment to the end of the line. <paramref name="exceptions"/> lists whole words with their points as hyphens
    /// (<c>as-so-ciate</c>), as in a <c>hyph-*.hyp.txt</c> file.
    /// </summary>
    /// <param name="language">The BCP 47 tag of the patterns' language.</param>
    /// <param name="patterns">The patterns.</param>
    /// <param name="exceptions">The exception words, or null for none.</param>
    /// <returns>The hyphenator, with <see cref="LeftMin"/> 2 and <see cref="RightMin"/> 3.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or <paramref name="patterns"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is empty or not made of letters, digits and hyphens.</exception>
    /// <exception cref="FormatException">A pattern or exception is malformed; the message names its line.</exception>
    /// <remarks>
    /// The patterns are configuration, not file content, so a malformed one throws rather than being repaired. Letters are matched
    /// after lowercasing (invariant culture). A pattern repeated with other digits keeps the larger digit at each position.
    /// </remarks>
    public static Hyphenator FromPatterns(string language, TextReader patterns, TextReader? exceptions = null)
    {
        CheckLanguage(language, nameof(language));
        ArgumentNullException.ThrowIfNull(patterns);
        var builder = new TrieBuilder();
        ReadTokens(patterns, builder.Add);
        var words = new Dictionary<string, int[]>(StringComparer.Ordinal);
        if (exceptions is not null)
        {
            ReadTokens(exceptions, (token, line) => AddException(words, token, line));
        }

        return new Hyphenator(language, builder.Build(words), 2, 3);
    }

    /// <summary>Reads a pattern set written by <see cref="Save"/>.</summary>
    /// <param name="stream">The compiled pattern set, read to its end.</param>
    /// <returns>The hyphenator, with the language and minimums it was saved with.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data is not a compiled pattern set, or is damaged.</exception>
    public static Hyphenator Open(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Open(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>Reads a pattern set written by <see cref="Save"/> from memory.</summary>
    /// <param name="data">The compiled pattern set.</param>
    /// <returns>The hyphenator.</returns>
    /// <exception cref="InvalidDataException">The data is not a compiled pattern set, or is damaged.</exception>
    public static Hyphenator Open(ReadOnlySpan<byte> data) => new Reader(data).Read();

    /// <summary>Writes the pattern set in its compact binary form, with its language and minimums, for <see cref="Open(Stream)"/>.</summary>
    /// <param name="stream">The stream written to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    public void Save(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Patterns p = _patterns;
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(FormatVersion);
        writer.Write((byte)Math.Min(LeftMin, byte.MaxValue));
        writer.Write((byte)Math.Min(RightMin, byte.MaxValue));
        writer.Write((ushort)Language.Length);
        foreach (char c in Language)
        {
            writer.Write((ushort)c);
        }

        writer.Write(p.EdgeChars.Length + 1);
        writer.Write(p.Values.Length);
        writer.Write(p.PatternCount);
        writer.Write(p.Exceptions.Count);
        foreach (int first in p.FirstEdge)
        {
            writer.Write(first);
        }

        foreach (char c in p.EdgeChars)
        {
            writer.Write((ushort)c);
        }

        foreach (int offset in p.NodeValues)
        {
            writer.Write(offset);
        }

        writer.Write(p.Values);
        foreach ((string word, int[] points) in p.Exceptions.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            writer.Write((ushort)word.Length);
            foreach (char c in word)
            {
                writer.Write((ushort)c);
            }

            writer.Write((ushort)points.Length);
            foreach (int point in points)
            {
                writer.Write((ushort)point);
            }
        }
    }

    /// <summary>Returns this hyphenator with another minimum before a point; the patterns are shared.</summary>
    /// <param name="characters">The fewest characters before a point, at least 1.</param>
    /// <returns>The hyphenator.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="characters"/> is less than 1 or more than 255.</exception>
    public Hyphenator WithLeftMin(int characters) => new(Language, _patterns, Minimum(characters, nameof(characters)), RightMin);

    /// <summary>Returns this hyphenator with another minimum after a point; the patterns are shared.</summary>
    /// <param name="characters">The fewest characters after a point, at least 1.</param>
    /// <returns>The hyphenator.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="characters"/> is less than 1 or more than 255.</exception>
    public Hyphenator WithRightMin(int characters) => new(Language, _patterns, LeftMin, Minimum(characters, nameof(characters)));

    /// <summary>Returns this hyphenator under another language tag; the patterns are shared.</summary>
    /// <param name="language">The BCP 47 tag.</param>
    /// <returns>The hyphenator.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is empty or not made of letters, digits and hyphens.</exception>
    public Hyphenator WithLanguage(string language)
    {
        CheckLanguage(language, nameof(language));
        return new(language, _patterns, LeftMin, RightMin);
    }

    /// <summary>
    /// Marks where <paramref name="word"/> may be hyphenated: <paramref name="points"/>[<c>i</c>] is set when a line may break
    /// before <paramref name="word"/>[<c>i</c>], showing a hyphen after <paramref name="word"/>[<c>i - 1</c>]. Allocates nothing.
    /// </summary>
    /// <param name="word">The word, letters only; case does not matter.</param>
    /// <param name="points">Receives one flag per character of <paramref name="word"/>; at least as long as it.</param>
    /// <exception cref="ArgumentException"><paramref name="points"/> is shorter than <paramref name="word"/>.</exception>
    /// <remarks>
    /// Minimums count UTF-16 code units. No point falls inside a surrogate pair or before a combining mark, whatever the patterns say.
    /// </remarks>
    public void FindHyphenationPoints(ReadOnlySpan<char> word, Span<bool> points)
    {
        if (points.Length < word.Length)
        {
            throw new ArgumentException("The points span shall be at least as long as the word.", nameof(points));
        }

        int length = word.Length;
        points = points[..length];
        points.Clear();
        if (length < LeftMin + RightMin)
        {
            return;
        }

        char[]? rentedText = null;
        byte[]? rentedValues = null;
        Span<char> text = length + 2 <= StackChars ? stackalloc char[StackChars] : (rentedText = ArrayPool<char>.Shared.Rent(length + 2));
        Span<byte> values = length + 3 <= StackChars ? stackalloc byte[StackChars] : (rentedValues = ArrayPool<byte>.Shared.Rent(length + 3));
        try
        {
            text = text[..(length + 2)];
            text[0] = '.';
            for (int index = 0; index < length; index++)
            {
                text[index + 1] = char.ToLowerInvariant(word[index]);
            }

            text[^1] = '.';
            if (_patterns.ExceptionLookup.TryGetValue(text[1..^1], out int[]? listed))
            {
                foreach (int point in listed)
                {
                    if (point < length)
                    {
                        points[point] = true;
                    }
                }
            }
            else
            {
                values = values[..(length + 3)];
                values.Clear();
                _patterns.Match(text, values);
                for (int index = 1; index < length; index++)
                {
                    points[index] = (values[index + 1] & 1) != 0;
                }
            }

            for (int index = 0; index < length; index++)
            {
                if (points[index] && (index < LeftMin || index > length - RightMin || !CanBreakBefore(word[index])))
                {
                    points[index] = false;
                }
            }
        }
        finally
        {
            if (rentedText is not null)
            {
                ArrayPool<char>.Shared.Return(rentedText);
            }

            if (rentedValues is not null)
            {
                ArrayPool<byte>.Shared.Return(rentedValues);
            }
        }
    }

    /// <summary>No break before the second half of a surrogate pair or before a combining mark.</summary>
    private static bool CanBreakBefore(char character) =>
        !char.IsLowSurrogate(character) && CharUnicodeInfo.GetUnicodeCategory(character) is not
            (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);

    private static int Minimum(int characters, string name) =>
        characters is >= 1 and <= byte.MaxValue ? characters : throw new ArgumentOutOfRangeException(name, characters, "The minimum shall be from 1 to 255.");

    internal static void CheckLanguage(string language, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(language, name);
        if (language.Length > MaxLanguageLength || !IsLanguageTag(language))
        {
            throw new ArgumentException("The language shall be a BCP 47 tag: letters, digits and hyphens.", name);
        }
    }

    private static bool IsLanguageTag(ReadOnlySpan<char> language)
    {
        if (language.IsEmpty || language[0] == '-' || language[^1] == '-')
        {
            return false;
        }

        foreach (char c in language)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '-')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Splits each line at whitespace after dropping its <c>%</c> comment and hands every token to <paramref name="add"/>.</summary>
    private static void ReadTokens(TextReader reader, Action<string, int> add)
    {
        int number = 0;
        while (reader.ReadLine() is { } line)
        {
            number++;
            int comment = line.IndexOf('%', StringComparison.Ordinal);
            ReadOnlySpan<char> content = comment < 0 ? line : line.AsSpan(0, comment);
            int index = 0;
            while (index < content.Length)
            {
                while (index < content.Length && char.IsWhiteSpace(content[index]))
                {
                    index++;
                }

                int start = index;
                while (index < content.Length && !char.IsWhiteSpace(content[index]))
                {
                    index++;
                }

                if (index > start)
                {
                    add(content[start..index].ToString(), number);
                }
            }
        }
    }

    /// <summary>Whether a character may be a letter of a pattern or exception (not TeX syntax, not a control character).</summary>
    private static bool IsPatternLetter(char c) => c is not ('\\' or '{' or '}' or '%') && !char.IsControl(c);

    private static void AddException(Dictionary<string, int[]> words, string token, int line)
    {
        var letters = new StringBuilder(token.Length);
        var points = new List<int>();
        bool hyphen = true;
        foreach (char c in token)
        {
            if (c == '-')
            {
                if (hyphen)
                {
                    throw new FormatException($"Exceptions line {line}: '{token}' has a hyphen at its start or two in a row.");
                }

                points.Add(letters.Length);
                hyphen = true;
                continue;
            }

            if (char.IsAsciiDigit(c) || c == '.' || !IsPatternLetter(c))
            {
                throw new FormatException($"Exceptions line {line}: '{token}' has the character U+{(int)c:X4}, which an exception word cannot hold.");
            }

            letters.Append(char.ToLowerInvariant(c));
            hyphen = false;
        }

        if (hyphen)
        {
            throw new FormatException($"Exceptions line {line}: '{token}' ends with a hyphen.");
        }

        if (letters.Length > ushort.MaxValue)
        {
            throw new FormatException($"Exceptions line {line}: the word is longer than {ushort.MaxValue} characters.");
        }

        words[letters.ToString()] = [.. points];
    }

    /// <summary>The patterns as a trie of sorted arrays, and the exception words.</summary>
    private sealed class Patterns
    {
        public Patterns(int[] firstEdge, char[] edgeChars, int[] nodeValues, byte[] values, int patternCount, Dictionary<string, int[]> exceptions)
        {
            FirstEdge = firstEdge;
            EdgeChars = edgeChars;
            NodeValues = nodeValues;
            Values = values;
            PatternCount = patternCount;
            Exceptions = exceptions;
            ExceptionLookup = exceptions.GetAlternateLookup<ReadOnlySpan<char>>();
        }

        /// <summary>
        /// Where each node's edges start in <see cref="EdgeChars"/>, with the edge count at the end. Nodes are numbered breadth first
        /// with each node's children in edge order, so edge <c>e</c> leads to node <c>e + 1</c>.
        /// </summary>
        public int[] FirstEdge { get; }

        /// <summary>The character of each edge, ascending within a node.</summary>
        public char[] EdgeChars { get; }

        /// <summary>Where each node's digits start in <see cref="Values"/> (a count byte, then one digit per gap), or -1.</summary>
        public int[] NodeValues { get; }

        public byte[] Values { get; }

        public int PatternCount { get; }

        public Dictionary<string, int[]> Exceptions { get; }

        public Dictionary<string, int[]>.AlternateLookup<ReadOnlySpan<char>> ExceptionLookup { get; }

        /// <summary>Applies every pattern matching inside <paramref name="text"/> (the dotted word): the largest digit per gap.</summary>
        public void Match(ReadOnlySpan<char> text, Span<byte> values)
        {
            for (int start = 0; start < text.Length; start++)
            {
                int node = 0;
                for (int index = start; index < text.Length; index++)
                {
                    node = Child(node, text[index]);
                    if (node < 0)
                    {
                        break;
                    }

                    int offset = NodeValues[node];
                    if (offset < 0)
                    {
                        continue;
                    }

                    ReadOnlySpan<byte> digits = Values.AsSpan(offset + 1, Values[offset]);
                    Span<byte> target = values.Slice(start, digits.Length);
                    for (int k = 0; k < digits.Length; k++)
                    {
                        if (digits[k] > target[k])
                        {
                            target[k] = digits[k];
                        }
                    }
                }
            }
        }

        private int Child(int node, char character)
        {
            int first = FirstEdge[node];
            int count = FirstEdge[node + 1] - first;
            if (count == 0)
            {
                return -1;
            }

            int found = EdgeChars.AsSpan(first, count).BinarySearch(character);
            return found < 0 ? -1 : first + found + 1;
        }
    }

    /// <summary>Collects patterns into a mutable trie, then lays it out breadth first.</summary>
    private sealed class TrieBuilder
    {
        private readonly List<SortedDictionary<char, int>> _children = [[]];
        private readonly List<byte[]?> _values = [null];
        private int _patternCount;

        public void Add(string token, int line)
        {
            if (token.Length > (2 * MaxPatternLetters) + 1)
            {
                throw new FormatException($"Patterns line {line}: the pattern is longer than {MaxPatternLetters} letters.");
            }

            Span<char> letters = stackalloc char[token.Length];
            Span<byte> digits = stackalloc byte[token.Length + 1];
            digits.Clear();
            int count = 0;
            bool digit = false;
            for (int index = 0; index < token.Length; index++)
            {
                char c = token[index];
                if (char.IsAsciiDigit(c))
                {
                    if (digit)
                    {
                        throw new FormatException($"Patterns line {line}: '{token}' has two digits in a row.");
                    }

                    digits[count] = (byte)(c - '0');
                    digit = true;
                    continue;
                }

                if (c == '.' && index != 0 && index != token.Length - 1)
                {
                    throw new FormatException($"Patterns line {line}: '{token}' has a dot that is not at its start or end.");
                }

                if (!IsPatternLetter(c))
                {
                    throw new FormatException($"Patterns line {line}: '{token}' has the character U+{(int)c:X4}, which a pattern cannot hold (pass the plain pattern list, not TeX source).");
                }

                letters[count++] = char.ToLowerInvariant(c);
                digit = false;
            }

            letters = letters[..count];
            if (letters.Trim('.').IsEmpty)
            {
                throw new FormatException($"Patterns line {line}: '{token}' has no letters.");
            }

            if (count > MaxPatternLetters)
            {
                throw new FormatException($"Patterns line {line}: the pattern is longer than {MaxPatternLetters} letters.");
            }

            int node = 0;
            foreach (char c in letters)
            {
                if (!_children[node].TryGetValue(c, out int child))
                {
                    child = _children.Count;
                    _children.Add([]);
                    _values.Add(null);
                    _children[node].Add(c, child);
                }

                node = child;
            }

            byte[]? existing = _values[node];
            if (existing is null)
            {
                _values[node] = digits[..(count + 1)].ToArray();
                _patternCount++;
            }
            else
            {
                for (int index = 0; index < existing.Length; index++)
                {
                    existing[index] = Math.Max(existing[index], digits[index]);
                }
            }
        }

        public Patterns Build(Dictionary<string, int[]> exceptions)
        {
            int nodes = _children.Count;
            int[] order = new int[nodes];
            int[] firstEdge = new int[nodes + 1];
            char[] edgeChars = new char[nodes - 1];
            int[] nodeValues = new int[nodes];
            var values = new List<byte>();
            int queued = 1;
            for (int id = 0; id < nodes; id++)
            {
                int source = order[id];
                firstEdge[id] = queued - 1;
                foreach ((char c, int child) in _children[source])
                {
                    edgeChars[queued - 1] = c;
                    order[queued++] = child;
                }

                if (_values[source] is { } digits)
                {
                    nodeValues[id] = values.Count;
                    values.Add((byte)digits.Length);
                    values.AddRange(digits);
                }
                else
                {
                    nodeValues[id] = -1;
                }
            }

            firstEdge[nodes] = nodes - 1;
            return new Patterns(firstEdge, edgeChars, nodeValues, [.. values], _patternCount, exceptions);
        }
    }

    /// <summary>Reads and checks the binary form <see cref="Save"/> writes, so a damaged file cannot index outside the trie.</summary>
    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;

        public Hyphenator Read()
        {
            if (!Take(4).SequenceEqual(Magic) || UInt16() != FormatVersion)
            {
                throw Damaged("it is not a compiled hyphenation pattern set of a known version");
            }

            int leftMin = Take(1)[0];
            int rightMin = Take(1)[0];
            if (leftMin < 1 || rightMin < 1)
            {
                throw Damaged("a minimum is 0");
            }

            int languageLength = UInt16();
            char[] chars = new char[languageLength];
            for (int index = 0; index < languageLength; index++)
            {
                chars[index] = (char)UInt16();
            }

            string language = new(chars);
            if (language.Length > MaxLanguageLength || !IsLanguageTag(language))
            {
                throw Damaged("its language is not a BCP 47 tag");
            }

            int nodes = Int32();
            int valueLength = Int32();
            int patternCount = Int32();
            int exceptionCount = Int32();
            int remaining = _data.Length - _position;
            if (nodes < 1 || valueLength < 0 || patternCount < 0 || exceptionCount < 0
                || (long)nodes * 10 > remaining || valueLength > remaining || (long)exceptionCount * 4 > remaining)
            {
                throw Damaged("a count does not fit the data");
            }

            int[] firstEdge = new int[nodes + 1];
            for (int index = 0; index <= nodes; index++)
            {
                firstEdge[index] = Int32();
            }

            // Edge e leads to node e + 1: the edges of node n start at or after n, so every child follows its parent (no cycles).
            if (firstEdge[0] != 0 || firstEdge[nodes] != nodes - 1)
            {
                throw Damaged("the trie's edges do not match its nodes");
            }

            for (int index = 1; index <= nodes; index++)
            {
                if (firstEdge[index] < firstEdge[index - 1] || (index < nodes && firstEdge[index] < index))
                {
                    throw Damaged("the trie's edges are out of order");
                }
            }

            char[] edgeChars = new char[nodes - 1];
            for (int index = 0; index < edgeChars.Length; index++)
            {
                edgeChars[index] = (char)UInt16();
            }

            int[] depth = new int[nodes];
            for (int node = 0; node < nodes; node++)
            {
                for (int edge = firstEdge[node]; edge < firstEdge[node + 1]; edge++)
                {
                    if (edge > firstEdge[node] && edgeChars[edge] <= edgeChars[edge - 1])
                    {
                        throw Damaged("a node's edges are not in ascending order");
                    }

                    depth[edge + 1] = depth[node] + 1;
                }
            }

            int[] nodeValues = new int[nodes];
            for (int index = 0; index < nodes; index++)
            {
                nodeValues[index] = Int32();
            }

            byte[] values = Take(valueLength).ToArray();
            int valued = 0;
            for (int node = 0; node < nodes; node++)
            {
                int offset = nodeValues[node];
                if (offset == -1)
                {
                    continue;
                }

                if (node == 0 || offset < 0 || offset >= values.Length || values[offset] != depth[node] + 1 || offset + 1 + values[offset] > values.Length)
                {
                    throw Damaged("a pattern's digits do not match its letters");
                }

                foreach (byte value in values.AsSpan(offset + 1, values[offset]))
                {
                    if (value > 9)
                    {
                        throw Damaged("a pattern digit is above 9");
                    }
                }

                valued++;
            }

            if (valued != patternCount)
            {
                throw Damaged("the pattern count does not match the trie");
            }

            var exceptions = new Dictionary<string, int[]>(exceptionCount, StringComparer.Ordinal);
            for (int index = 0; index < exceptionCount; index++)
            {
                int wordLength = UInt16();
                char[] word = new char[wordLength];
                for (int c = 0; c < wordLength; c++)
                {
                    word[c] = (char)UInt16();
                }

                int pointCount = UInt16();
                int[] points = new int[pointCount];
                for (int p = 0; p < pointCount; p++)
                {
                    points[p] = UInt16();
                    if (points[p] < 1 || points[p] >= wordLength || (p > 0 && points[p] <= points[p - 1]))
                    {
                        throw Damaged("an exception's points are outside its word or out of order");
                    }
                }

                if (!exceptions.TryAdd(new string(word), points))
                {
                    throw Damaged("an exception word is listed twice");
                }
            }

            if (_position != _data.Length)
            {
                throw Damaged("data follows the pattern set");
            }

            return new Hyphenator(language, new Patterns(firstEdge, edgeChars, nodeValues, values, patternCount, exceptions), leftMin, rightMin);
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || count > _data.Length - _position)
            {
                throw Damaged("it ends early");
            }

            ReadOnlySpan<byte> taken = _data.Slice(_position, count);
            _position += count;
            return taken;
        }

        private int UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

        private int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

        private static InvalidDataException Damaged(string reason) => new($"The compiled hyphenation patterns are damaged: {reason}.");
    }
}
