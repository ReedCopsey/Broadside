using Broadside.Layout.Flow;
using Broadside.TestSupport;

namespace Broadside.Layout.Tests;

/// <summary>
/// Liang's algorithm over TeX patterns (<see cref="Hyphenator"/>): the classic example from <i>The TeXbook</i> appendix H, the
/// bundled hyph-utf8 English and German patterns, exception words, the minimums, malformed patterns, the compiled form, and the
/// language fallback of <see cref="Hyphenation"/>.
/// </summary>
public sealed class HyphenatorTests
{
    /// <summary>The patterns that hyphenate "hyphenation" in Liang's thesis and The TeXbook.</summary>
    private const string LiangPatterns = "hy3ph he2n hena4 hen5at 1na n2at 1tio 2io o2n";

    [Fact]
    public void The_Liang_patterns_hyphenate_hyphenation()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("en", new StringReader(LiangPatterns));

        Assert.Equal("hy-phen-ation", Hyphenate(hyphenator, "hyphenation"));
        Assert.Equal("HY-PHEN-ATION", Hyphenate(hyphenator, "HYPHENATION"));
        Assert.Equal(9, hyphenator.PatternCount);
        Assert.Equal((2, 3), (hyphenator.LeftMin, hyphenator.RightMin));
    }

    [Theory]
    [InlineData("en-US", "hyphenation", "hy-phen-ation")]
    [InlineData("en-US", "computer", "com-puter")]
    [InlineData("en-US", "representation", "rep-re-sen-ta-tion")]
    [InlineData("en-US", "associate", "as-so-ciate")]
    [InlineData("en", "table", "ta-ble")]
    [InlineData("de-1996", "Silbentrennung", "Sil-ben-tren-nung")]
    [InlineData("de-CH", "Schifffahrt", "Schiff-fahrt")]
    public void The_bundled_patterns_hyphenate_their_language(string language, string word, string expected)
    {
        Hyphenator hyphenator = HyphenationPatterns.For(language) ?? throw new InvalidOperationException($"No patterns for {language}.");

        Assert.Equal(expected, Hyphenate(hyphenator, word));
    }

    [Fact]
    public void An_exception_word_takes_its_points_from_the_list()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("en", new StringReader(LiangPatterns), new StringReader("hyphe-nation % a comment\nta-ble"));

        Assert.Equal("Hyphe-nation", Hyphenate(hyphenator, "Hyphenation"));
        Assert.Equal(2, hyphenator.ExceptionCount);

        // The bundled exceptions: "associate" is listed in hyph-en-us.hyp.txt as as-so-ciate, which the patterns alone would not give.
        Assert.Equal(14, HyphenationPatterns.For("en-US")!.ExceptionCount);
    }

    [Fact]
    public void The_minimums_keep_points_away_from_the_ends()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("en", new StringReader("1b 1c 1d 1e 1f"));

        Assert.Equal("ab-c-def", Hyphenate(hyphenator, "abcdef"));
        Assert.Equal("a-b-c-d-ef", Hyphenate(hyphenator.WithLeftMin(1).WithRightMin(2), "abcdef"));
        Assert.Equal("ab-cdef", Hyphenate(hyphenator.WithRightMin(4), "abcdef"));
        Assert.Equal("abcd", Hyphenate(hyphenator, "abcd"));
        Assert.Throws<ArgumentOutOfRangeException>(() => hyphenator.WithLeftMin(0));
    }

    [Fact]
    public void No_point_falls_before_a_combining_mark_or_inside_a_surrogate_pair()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("und", new StringReader("1́ 1\uDC00 1b"));

        Assert.Equal("aá-b-b-b-b", Hyphenate(hyphenator.WithLeftMin(1).WithRightMin(1), "aábbbb"));
        Assert.DoesNotContain('-', Hyphenate(hyphenator.WithLeftMin(1).WithRightMin(1), "a𐀀a"));
    }

    [Theory]
    [InlineData("hy3ph\nab12c", 2, "two digits")]
    [InlineData("a.b", 1, "dot")]
    [InlineData("\\patterns{", 1, "TeX")]
    [InlineData("ok\n\n  .1.", 3, "no letters")]
    public void A_malformed_pattern_throws_with_its_line(string patterns, int line, string reason)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Hyphenator.FromPatterns("en", new StringReader(patterns)));

        Assert.Contains($"line {line}:", exception.Message, StringComparison.Ordinal);
        Assert.Contains(reason, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("-ab", "start")]
    [InlineData("ab--c", "two in a row")]
    [InlineData("ab-", "ends")]
    [InlineData("a1b", "U+0031")]
    public void A_malformed_exception_throws(string exceptions, string reason)
    {
        FormatException exception = Assert.Throws<FormatException>(() => Hyphenator.FromPatterns("en", new StringReader("1b"), new StringReader(exceptions)));

        Assert.Contains("Exceptions line 1:", exception.Message, StringComparison.Ordinal);
        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_language_tag_is_checked()
    {
        Assert.Throws<ArgumentException>(() => Hyphenator.FromPatterns("", new StringReader("1b")));
        Assert.Throws<ArgumentException>(() => Hyphenator.FromPatterns("en US", new StringReader("1b")));
        Assert.Throws<ArgumentException>(() => Hyphenation.None.WithHyphenator("-en", Hyphenator.FromPatterns("en", new StringReader("1b"))));
    }

    [Fact]
    public void The_compiled_form_round_trips_and_rejects_damage()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("en-x-test", new StringReader(LiangPatterns), new StringReader("ta-ble"))
            .WithLeftMin(1).WithRightMin(2);
        using var stream = new MemoryStream();
        hyphenator.Save(stream);
        byte[] compiled = stream.ToArray();

        Hyphenator loaded = Hyphenator.Open(new MemoryStream(compiled));

        Assert.Equal(("en-x-test", 1, 2, 9, 1), (loaded.Language, loaded.LeftMin, loaded.RightMin, loaded.PatternCount, loaded.ExceptionCount));
        Assert.Equal("hy-phen-ation", Hyphenate(loaded, "hyphenation"));
        Assert.Equal("ta-ble", Hyphenate(loaded, "table"));
        Assert.Throws<InvalidDataException>(() => Hyphenator.Open(compiled.AsSpan(0, compiled.Length - 1)));
        Assert.Throws<InvalidDataException>(() => Hyphenator.Open([.. compiled, 0]));
        Assert.Throws<InvalidDataException>(() => Hyphenator.Open("BSHY"u8));
        byte[] damaged = [.. compiled];
        damaged[^20] ^= 0xFF;
        Assert.Throws<InvalidDataException>(() => Hyphenator.Open(damaged));
    }

    [Fact]
    public void The_points_span_must_cover_the_word()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("en", new StringReader(LiangPatterns));

        Assert.Throws<ArgumentException>(() => hyphenator.FindHyphenationPoints("hyphenation", new bool[3]));
    }

    [Fact]
    public void A_long_word_is_hyphenated_with_rented_scratch_space()
    {
        Hyphenator hyphenator = Hyphenator.FromPatterns("en", new StringReader("1b"));
        string word = string.Concat(Enumerable.Repeat("ab", 200));

        string hyphenated = Hyphenate(hyphenator, word);

        Assert.Equal(198, hyphenated.Count(static c => c == '-'));
    }

    [Fact]
    public void Lookup_falls_back_by_subtag_and_ignores_case()
    {
        Hyphenator english = Hyphenator.FromPatterns("en", new StringReader(LiangPatterns));
        Hyphenation hyphenation = Hyphenation.None.WithHyphenator("en", english);

        Assert.Same(english, hyphenation.Find("EN-us-x-private"));
        Assert.Same(english, hyphenation.Find("en"));
        Assert.Null(hyphenation.Find("eng"));
        Assert.Null(hyphenation.Find(null));
        Assert.Null(Hyphenation.None.Find("en"));
        Assert.Same(HyphenationPatterns.For("de-1996"), HyphenationPatterns.For("de-AT"));
        Assert.Same(HyphenationPatterns.For("nb"), HyphenationPatterns.For("no"));
        Assert.Null(HyphenationPatterns.For("ru"));
        Assert.Contains("en-US", HyphenationPatterns.Languages);
        Assert.Equal(59, HyphenationPatterns.Languages.Count);
    }

    [Fact]
    public void Every_bundled_pattern_set_carries_its_source_modification_and_license_notice()
    {
        System.Reflection.Assembly package = typeof(HyphenationPatterns).Assembly;
        foreach (string tag in HyphenationPatterns.Languages)
        {
            using Stream resource = package.GetManifestResourceStream("Broadside.Layout.Hyphenation." + tag)!;
            using var inflate = new System.IO.Compression.DeflateStream(resource, System.IO.Compression.CompressionMode.Decompress);
            using var buffer = new MemoryStream();
            inflate.CopyTo(buffer);
            byte[] data = buffer.ToArray();
            int end = Array.IndexOf(data, (byte)0);
            string notice = System.Text.Encoding.UTF8.GetString(data, 0, end);

            Assert.Contains("This data file has been modified", notice, StringComparison.Ordinal);
            Assert.Contains("licence:", notice, StringComparison.Ordinal);
            Assert.Contains("copyright", notice, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(tag, Hyphenator.Open(data.AsSpan(end + 1)).Language);
        }

        // The data files license of eu and hr asks for its notice in each modified data file.
        Assert.Equal("eu", HyphenationPatterns.For("eu")!.Language);
        Assert.Equal("hr", HyphenationPatterns.For("hr-HR")!.Language);
    }

    [Fact]
    public void A_loader_runs_once_on_first_use()
    {
        int loads = 0;
        Hyphenation hyphenation = Hyphenation.None.WithHyphenator("xx", () =>
        {
            Interlocked.Increment(ref loads);
            return Hyphenator.FromPatterns("xx", new StringReader("1b"));
        });

        Assert.Equal(0, loads);
        Parallel.For(0, 16, _ => Assert.NotNull(hyphenation.Find("xx-YY")));
        Assert.Equal(1, loads);
    }

    [Fact]
    public void The_limits_are_checked()
    {
        Assert.Equal((2, 5), (Hyphenation.None.MaxConsecutiveLines, Hyphenation.None.MinWordLength));
        Assert.Equal(3, Hyphenation.None.WithMaxConsecutiveLines(3).MaxConsecutiveLines);
        Assert.Throws<ArgumentOutOfRangeException>(() => Hyphenation.None.WithMaxConsecutiveLines(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hyphenation.None.WithMinWordLength(1));
    }

    internal static string Hyphenate(Hyphenator hyphenator, string word)
    {
        bool[] points = new bool[word.Length];
        hyphenator.FindHyphenationPoints(word, points);
        var text = new System.Text.StringBuilder();
        for (int index = 0; index < word.Length; index++)
        {
            if (points[index])
            {
                text.Append('-');
            }

            text.Append(word[index]);
        }

        return text.ToString();
    }
}

/// <summary>Finding the hyphenation points of a word allocates nothing: the dotted word and the digits live on the stack.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class HyphenationAllocationTests
{
    [Fact]
    public void Finding_points_allocates_nothing()
    {
        Hyphenator hyphenator = HyphenationPatterns.For("en-US")!;
        bool[] points = new bool[64];
        string[] words = ["hyphenation", "representation", "associate", "internationalization", "responsibilities"];
        Action find = () =>
        {
            foreach (string word in words)
            {
                hyphenator.FindHyphenationPoints(word, points);
            }
        };

        Assert.Equal(0, Allocations.Measure(find));
    }
}
