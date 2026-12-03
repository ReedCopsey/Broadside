using Broadside;
using Broadside.FullTextSearchSample;
using Broadside.Graphics;
using Broadside.Text;

// Usage: dotnet run [-- <query> [file.pdf ...]]. Without files, the corpus files copied to documents/ are indexed.
string query = args.Length > 0 ? args[0] : "degrees second";
string[] files = args.Length > 1
    ? args[1..]
    : [.. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "documents"), "*.pdf").Order(StringComparer.Ordinal)];

// The options a document is indexed with are the options its queries are normalized with.
var options = new IndexOptions();
IReadOnlyList<IndexToken> terms = PageIndexText.Tokenize(query, options);
if (terms.Count == 0)
{
    Console.Error.WriteLine($"The query \"{query}\" has no words.");
    return 2;
}

using var sqlite = new SqliteFts5Index();
using var lucene = new LuceneIndex();
foreach (string file in files)
{
    using PdfDocument document = PdfDocument.Open(file);

    // One page at a time: the enumeration keeps nothing of a page once the next is read.
    foreach (PageIndexText page in document.ExtractIndexText(options))
    {
        sqlite.Add(file, page);
        lucene.Add(file, page);
    }
}

int failures = 0;
failures += Report("SQLite FTS5", sqlite.Search(terms), terms);
failures += Report("Lucene.NET", lucene.Search(terms), terms);
return failures == 0 ? 0 : 1;

// Prints each hit with its quads and checks it against core search on the same page: the same number of hits, the same quads.
static int Report(string engine, IReadOnlyList<SearchHit> hits, IReadOnlyList<IndexToken> terms)
{
    Console.WriteLine($"{engine}: {hits.Count} hits");
    string phrase = string.Join(' ', terms.Select(term => term.Text));
    int failures = 0;
    foreach (IGrouping<(string File, int Page), SearchHit> group in hits.GroupBy(hit => (hit.File, hit.Page)))
    {
        using PdfDocument document = PdfDocument.Open(group.Key.File);
        PdfPage page = document.Pages[group.Key.Page];

        // The round trip: a stored hit (page, start, length) back to the quads to highlight.
        PageIndexText text = page.ExtractIndexText();
        IReadOnlyList<Quad>[] highlights = [.. group.Select(hit => text.GetQuads(hit.Start, hit.Length))];
        IReadOnlyList<TextMatch> expected = page.FindText(new TextQuery(phrase).WithWholeWord());
        foreach (IReadOnlyList<Quad> quads in highlights)
        {
            Console.WriteLine($"  {Path.GetFileName(group.Key.File)} page {group.Key.Page + 1}: {string.Join(", ", quads.Select(quad => quad.Bounds))}");
        }

        bool same = highlights.Length == expected.Count && highlights.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second.Quads));
        if (!same)
        {
            Console.Error.WriteLine($"  {engine}: the hits on page {group.Key.Page + 1} of {group.Key.File} are not where core search finds \"{phrase}\".");
            failures++;
        }
    }

    if (hits.Count == 0)
    {
        Console.Error.WriteLine($"  {engine}: no hit for \"{phrase}\".");
        failures++;
    }

    return failures;
}
