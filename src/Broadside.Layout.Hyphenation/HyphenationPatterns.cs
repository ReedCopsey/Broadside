using System.IO.Compression;

namespace Broadside.Layout.Flow;

/// <summary>
/// The hyphenation patterns this package ships: the hyph-utf8 TeX patterns of every language whose files are under a permissive
/// license (listed in the package's <c>licenses/hyph-utf8/LICENSE.md</c>), each compiled to a trie and loaded the first time a word
/// of its language is hyphenated.
/// </summary>
/// <remarks>
/// ISO 32000-2 §14.9.2: tags are BCP 47 as hyph-utf8 names them (<c>en-US</c>, <c>de-1996</c>, <c>el-monoton</c>,
/// <c>la-x-classic</c>), plus a few short ones that fall back to the usual choice: <c>en</c> to <c>en-US</c>, <c>de</c> to the reformed
/// <c>de-1996</c>, <c>el</c> to <c>el-monoton</c>, <c>mn</c> to <c>mn-Cyrl</c> and <c>no</c> to <c>nb</c>. Lookup ignores case and
/// drops subtags from the end, so <c>de-CH</c> and <c>de-AT</c> use <c>de-1996</c>. Thread-safe.
/// </remarks>
public static partial class HyphenationPatterns
{
    private const string ResourcePrefix = "Broadside.Layout.Hyphenation.";

    /// <summary>The bundled pattern sets, declared before what is built from them (static initializers run in declaration order).</summary>
    private static readonly Bundled[] All = Bundle();

    /// <summary>Gets hyphenation with every bundled language registered, each loaded on first use.</summary>
    /// <remarks>ISO 32000-2 §14.9.2.</remarks>
    public static Hyphenation Default { get; } = CreateDefault();

    /// <summary>Gets the tags of the bundled pattern sets, each the tag its patterns were compiled for.</summary>
    public static IReadOnlyList<string> Languages { get; } = [.. All.Select(static bundled => bundled.Tag)];

    /// <summary>Gets the bundled hyphenator for a language, loading it on first use.</summary>
    /// <param name="language">A BCP 47 tag, such as <c>en-US</c>, <c>de-1996</c> or <c>fr</c>.</param>
    /// <returns>The hyphenator, or null when no bundled pattern set matches the tag or a prefix of it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> is null.</exception>
    /// <remarks>ISO 32000-2 §14.9.2.</remarks>
    public static Hyphenator? For(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return Default.Find(language);
    }

    private static Hyphenation CreateDefault()
    {
        Hyphenation hyphenation = Hyphenation.None;
        foreach (Bundled bundled in All)
        {
            var shared = new Lazy<Hyphenator>(bundled.Load, LazyThreadSafetyMode.ExecutionAndPublication);
            hyphenation = hyphenation.WithHyphenator(bundled.Tag, () => shared.Value);
            foreach (string alias in bundled.Aliases)
            {
                hyphenation = hyphenation.WithHyphenator(alias, () => shared.Value);
            }
        }

        return hyphenation;
    }

    /// <summary>A bundled pattern set: the tag it is compiled for and resource-named by, and the tags that fall back to it.</summary>
    private sealed record Bundled(string Tag, string[] Aliases)
    {
        /// <summary>
        /// Inflates the resource and reads the trie after its notice (the source, the modification and the license, up to a NUL):
        /// no pattern text is parsed at run time.
        /// </summary>
        public Hyphenator Load()
        {
            byte[] data = Inflate(Tag);
            return Hyphenator.Open(data.AsSpan(Array.IndexOf(data, (byte)0) + 1));
        }
    }

    private static byte[] Inflate(string tag)
    {
        using Stream resource = typeof(HyphenationPatterns).Assembly.GetManifestResourceStream(ResourcePrefix + tag)
            ?? throw new InvalidOperationException($"The hyphenation patterns for {tag} are missing from {typeof(HyphenationPatterns).Assembly.GetName().Name}.");
        using var inflate = new DeflateStream(resource, CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        inflate.CopyTo(buffer);
        return buffer.ToArray();
    }
}
