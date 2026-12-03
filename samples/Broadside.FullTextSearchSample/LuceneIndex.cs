using System.Globalization;
using Broadside.Text;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;

namespace Broadside.FullTextSearchSample;

/// <summary>
/// A Lucene.NET index of pages, one Lucene document per page. Broadside has already normalized and split the text, so Lucene splits
/// on the spaces between tokens and changes nothing else; a phrase query finds the pages, and the hit's offsets come from the page's
/// tokens when it is shown.
/// </summary>
internal sealed class LuceneIndex : IDisposable
{
    private const LuceneVersion Version = LuceneVersion.LUCENE_48;

    private readonly string _path = Path.Combine(Path.GetTempPath(), "broadside-lucene-" + Guid.NewGuid().ToString("N"));
    private readonly FSDirectory _directory;
    private readonly WhitespaceAnalyzer _analyzer = new(Version);
    private readonly IndexWriter _writer;

    public LuceneIndex()
    {
        _directory = FSDirectory.Open(new DirectoryInfo(_path));
        _writer = new IndexWriter(_directory, new IndexWriterConfig(Version, _analyzer));
    }

    /// <summary>Indexes one page: its tokens, space-separated, with the file and page stored.</summary>
    /// <param name="file">The file the page is from.</param>
    /// <param name="page">The page's index text.</param>
    public void Add(string file, PageIndexText page) =>
        _writer.AddDocument(new Document
        {
            new StringField("file", file, Field.Store.YES),
            new StringField("page", page.PageIndex.ToString(CultureInfo.InvariantCulture), Field.Store.YES),
            new TextField("text", string.Join(' ', page.Tokens.Select(token => token.Text)), Field.Store.NO),
        });

    /// <summary>Finds a phrase: the pages a phrase query scores, then the phrase's runs of tokens on each page.</summary>
    /// <param name="terms">The query's tokens (<see cref="PageIndexText.Tokenize"/>).</param>
    /// <returns>The hits, best-scored page first.</returns>
    public IReadOnlyList<SearchHit> Search(IReadOnlyList<IndexToken> terms)
    {
        _writer.Commit();
        using DirectoryReader reader = DirectoryReader.Open(_directory);
        var searcher = new IndexSearcher(reader);
        var phrase = new PhraseQuery();
        foreach (IndexToken term in terms)
        {
            phrase.Add(new Term("text", term.Text));
        }

        var hits = new List<SearchHit>();
        foreach (ScoreDoc scored in searcher.Search(phrase, 100).ScoreDocs)
        {
            Document found = searcher.Doc(scored.Doc);
            string file = found.Get("file");
            int page = int.Parse(found.Get("page"), CultureInfo.InvariantCulture);

            // Lucene stored no offsets: the page's own tokens give them, from the same extraction the index was fed.
            using PdfDocument document = PdfDocument.Open(file);
            hits.AddRange(SearchHit.Find(file, page, document.Pages[page].ExtractIndexText().Tokens, terms));
        }

        return hits;
    }

    public void Dispose()
    {
        _writer.Dispose();
        _analyzer.Dispose();
        _directory.Dispose();
        System.IO.Directory.Delete(_path, recursive: true);
    }
}
