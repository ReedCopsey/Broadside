using BenchmarkDotNet.Attributes;
using Broadside.Layout.Flow;

namespace Broadside.Benchmarks;

/// <summary>
/// Liang's algorithm over the bundled hyph-utf8 patterns (issue #675): the hyphenation points of 32 words of 6 to 22 letters, per
/// word. Flow layout asks for them for every long word of a hyphenated paragraph, so <see cref="FindPoints"/> must allocate nothing
/// (<c>Allocated</c> = <c>-</c>): the dotted, lowercased word and the digit votes live on the stack, the trie in shared arrays.
/// </summary>
[MemoryDiagnoser]
public class HyphenationBenchmarks
{
    private const int Words = 32;

    private static readonly string[] English =
    [
        "hyphenation", "representative", "international", "documentation", "responsibilities", "characteristically",
        "misunderstanding", "incomprehensibility", "justification", "paragraphs", "algorithm", "typesetting",
        "computational", "extraordinary", "considerations", "approximately", "independently", "configuration",
        "implementation", "accessibility", "unbelievable", "transformation", "environmental", "establishment",
        "philosophical", "uncharacteristically", "telecommunication", "electromagnetic", "nevertheless", "particularly",
        "communication", "organizational",
    ];

    private static readonly string[] German =
    [
        "Silbentrennung", "Donaudampfschifffahrt", "Gesellschaft", "veröffentlicht", "regelmäßig", "Fahrpläne",
        "Schiffsreisen", "Rechtschreibung", "Wörterbuch", "Bundesrepublik", "Verantwortung", "Entwicklung",
        "Zusammenarbeit", "Geschwindigkeit", "Wissenschaftler", "Krankenversicherung", "Lebensmittel", "Arbeitsplatz",
        "Freundschaft", "Datenverarbeitung", "Bahnhofsvorsteher", "Straßenbahn", "Fußgängerzone", "Kindergarten",
        "Sehenswürdigkeit", "Umweltschutz", "Mitteilung", "Unterschrift", "Vorstellung", "Bedingungen",
        "Rücksichtnahme", "Weltanschauung",
    ];

    private readonly bool[] _points = new bool[64];
    private Hyphenator _hyphenator = null!;
    private string[] _words = [];

    [Params("en-US", "de-1996")]
    public string Language { get; set; } = "en-US";

    [GlobalSetup]
    public void Setup()
    {
        _hyphenator = HyphenationPatterns.For(Language) ?? throw new InvalidOperationException($"No patterns for {Language}.");
        _words = Language == "en-US" ? English : German;
        _ = FindPoints();
    }

    /// <summary>The hyphenation points of every word, per word.</summary>
    [Benchmark(OperationsPerInvoke = Words)]
    public int FindPoints()
    {
        int points = 0;
        foreach (string word in _words)
        {
            _hyphenator.FindHyphenationPoints(word, _points);
            points += _points.AsSpan(0, word.Length).Count(true);
        }

        return points;
    }
}
