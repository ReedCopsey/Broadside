namespace Broadside.Layout.Flow;

/// <summary>
/// Automatic hyphenation for flow layout: a <see cref="Hyphenator"/> per language, chosen for each word by the language of its
/// run or paragraph, and the limits on how often lines end in a hyphen. A hyphenation point is a line break opportunity that shows
/// a hyphen, exactly like a soft hyphen the caller typed, and is taken only when the word does not fit the line.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §14.9.2 (the natural language that selects the hyphenator) and §14.9.4: a line broken at an automatic point wraps
/// the broken word in <c>Span</c> marked-content sequences whose <c>ActualText</c> is the whole word on the first line and empty on
/// the next, so text extraction returns the word unbroken.
/// </para>
/// <para>
/// A language is looked up as given, then with its last subtag removed, until one is registered: <c>de-CH</c> falls back to
/// <c>de</c>, case ignored. A language with no hyphenator gets no automatic points. Immutable and safe to share across threads and
/// documents; a hyphenator registered through a loader is loaded on first use, once.
/// </para>
/// </remarks>
public sealed class Hyphenation
{
    private readonly Dictionary<string, Entry> _entries;
    private readonly Dictionary<string, Entry>.AlternateLookup<ReadOnlySpan<char>> _lookup;

    private Hyphenation(Dictionary<string, Entry> entries, int maxConsecutiveLines, int minWordLength)
    {
        _entries = entries;
        _lookup = entries.GetAlternateLookup<ReadOnlySpan<char>>();
        MaxConsecutiveLines = maxConsecutiveLines;
        MinWordLength = minWordLength;
    }

    /// <summary>Gets hyphenation with no hyphenators: no word is hyphenated automatically.</summary>
    public static Hyphenation None { get; } = new(new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase), 2, 5);

    /// <summary>
    /// Stands for "the document's hyphenation" in a builder style (<c>ParagraphElement.Hyphenate()</c>), resolved when the document is
    /// assembled; never reaches layout.
    /// </summary>
    internal static Hyphenation Inherit { get; } = new(new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase), 2, 5);

    /// <summary>Gets the most lines in a row that may end at an automatic hyphenation point. The default is 2.</summary>
    public int MaxConsecutiveLines { get; }

    /// <summary>Gets the length a word needs, in characters, to be hyphenated automatically. The default is 5.</summary>
    public int MinWordLength { get; }

    /// <summary>Gets the registered language tags.</summary>
    public IReadOnlyCollection<string> Languages => _entries.Keys;

    /// <summary>Returns this hyphenation with <paramref name="hyphenator"/> used for <paramref name="language"/> and its subtags.</summary>
    /// <param name="language">The BCP 47 tag, such as <c>en-US</c> or <c>de</c>; it replaces an earlier registration of the same tag.</param>
    /// <param name="hyphenator">The hyphenator.</param>
    /// <returns>The hyphenation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or <paramref name="hyphenator"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is empty or not made of letters, digits and hyphens.</exception>
    /// <remarks>ISO 32000-2 §14.9.2.</remarks>
    public Hyphenation WithHyphenator(string language, Hyphenator hyphenator)
    {
        ArgumentNullException.ThrowIfNull(hyphenator);
        return With(language, new Entry(hyphenator));
    }

    /// <summary>
    /// Returns this hyphenation with the hyphenator <paramref name="load"/> returns used for <paramref name="language"/>, loaded the
    /// first time a word of that language is hyphenated, once, whichever thread asks first.
    /// </summary>
    /// <param name="language">The BCP 47 tag.</param>
    /// <param name="load">Loads the hyphenator.</param>
    /// <returns>The hyphenation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or <paramref name="load"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is empty or not made of letters, digits and hyphens.</exception>
    /// <remarks>ISO 32000-2 §14.9.2.</remarks>
    public Hyphenation WithHyphenator(string language, Func<Hyphenator> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        return With(language, new Entry(load));
    }

    /// <summary>Returns this hyphenation with another limit on consecutive hyphenated lines.</summary>
    /// <param name="lines">The most lines in a row that may end at an automatic point, at least 1.</param>
    /// <returns>The hyphenation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lines"/> is less than 1.</exception>
    public Hyphenation WithMaxConsecutiveLines(int lines) =>
        lines >= 1
            ? new(_entries, lines, MinWordLength)
            : throw new ArgumentOutOfRangeException(nameof(lines), lines, "The limit shall be at least 1.");

    /// <summary>Returns this hyphenation with another shortest hyphenated word.</summary>
    /// <param name="characters">The length a word needs to be hyphenated, at least 2.</param>
    /// <returns>The hyphenation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="characters"/> is less than 2.</exception>
    public Hyphenation WithMinWordLength(int characters) =>
        characters >= 2
            ? new(_entries, MaxConsecutiveLines, characters)
            : throw new ArgumentOutOfRangeException(nameof(characters), characters, "The length shall be at least 2.");

    /// <summary>Finds the hyphenator for <paramref name="language"/>: the tag itself, then with subtags removed from the end.</summary>
    /// <param name="language">The BCP 47 tag, or null.</param>
    /// <returns>The hyphenator, or null when no registered tag matches.</returns>
    /// <remarks>ISO 32000-2 §14.9.2.</remarks>
    public Hyphenator? Find(string? language)
    {
        if (string.IsNullOrEmpty(language) || _entries.Count == 0)
        {
            return null;
        }

        ReadOnlySpan<char> tag = language;
        while (!tag.IsEmpty)
        {
            if (_lookup.TryGetValue(tag, out Entry? entry))
            {
                return entry.Hyphenator;
            }

            int dash = tag.LastIndexOf('-');
            tag = dash < 0 ? [] : tag[..dash];
        }

        return null;
    }

    private Hyphenation With(string language, Entry entry)
    {
        Hyphenator.CheckLanguage(language, nameof(language));
        var entries = new Dictionary<string, Entry>(_entries, StringComparer.OrdinalIgnoreCase) { [language] = entry };
        return new Hyphenation(entries, MaxConsecutiveLines, MinWordLength);
    }

    /// <summary>A registered hyphenator, given or loaded on first use.</summary>
    private sealed class Entry
    {
        private readonly Lazy<Hyphenator> _hyphenator;

        public Entry(Hyphenator hyphenator) => _hyphenator = new Lazy<Hyphenator>(hyphenator);

        public Entry(Func<Hyphenator> load) =>
            _hyphenator = new Lazy<Hyphenator>(
                () => load() ?? throw new InvalidOperationException("A hyphenator loader returned null."),
                LazyThreadSafetyMode.ExecutionAndPublication);

        public Hyphenator Hyphenator => _hyphenator.Value;
    }
}
