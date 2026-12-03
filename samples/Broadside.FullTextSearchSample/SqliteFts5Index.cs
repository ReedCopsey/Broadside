using Broadside.Text;
using Microsoft.Data.Sqlite;

namespace Broadside.FullTextSearchSample;

/// <summary>
/// An SQLite FTS5 index of pages: FTS5 finds and ranks the pages that hold a phrase, and a postings table stores each token's
/// offsets, so a hit maps back to quads without extracting anything until it is shown.
/// </summary>
internal sealed class SqliteFts5Index : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public SqliteFts5Index()
    {
        _connection.Open();
        using SqliteCommand create = _connection.CreateCommand();
        create.CommandText = """
            CREATE VIRTUAL TABLE pages USING fts5(file UNINDEXED, page UNINDEXED, text);
            CREATE TABLE postings(file TEXT NOT NULL, page INTEGER NOT NULL, ordinal INTEGER NOT NULL, term TEXT NOT NULL, start INTEGER NOT NULL, length INTEGER NOT NULL);
            CREATE INDEX postings_page ON postings(file, page, ordinal);
            """;
        create.ExecuteNonQuery();
    }

    /// <summary>Indexes one page: its tokens, space-separated, for FTS5, and each token's offsets for the way back to quads.</summary>
    /// <param name="file">The file the page is from.</param>
    /// <param name="page">The page's index text.</param>
    public void Add(string file, PageIndexText page)
    {
        using SqliteTransaction transaction = _connection.BeginTransaction();
        using (SqliteCommand insert = _connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO pages(file, page, text) VALUES ($file, $page, $text)";
            insert.Parameters.AddWithValue("$file", file);
            insert.Parameters.AddWithValue("$page", page.PageIndex);
            insert.Parameters.AddWithValue("$text", string.Join(' ', page.Tokens.Select(token => token.Text)));
            insert.ExecuteNonQuery();
        }

        using (SqliteCommand posting = _connection.CreateCommand())
        {
            posting.CommandText = "INSERT INTO postings VALUES ($file, $page, $ordinal, $term, $start, $length)";
            SqliteParameter ordinal = posting.Parameters.Add("$ordinal", SqliteType.Integer);
            SqliteParameter term = posting.Parameters.Add("$term", SqliteType.Text);
            SqliteParameter start = posting.Parameters.Add("$start", SqliteType.Integer);
            SqliteParameter length = posting.Parameters.Add("$length", SqliteType.Integer);
            posting.Parameters.AddWithValue("$file", file);
            posting.Parameters.AddWithValue("$page", page.PageIndex);
            for (int i = 0; i < page.Tokens.Count; i++)
            {
                IndexToken token = page.Tokens[i];
                (ordinal.Value, term.Value, start.Value, length.Value) = (i, token.Text, token.Start, token.Length);
                posting.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    /// <summary>Finds a phrase: the pages FTS5 ranks first, then the phrase's runs of tokens on each page from the postings.</summary>
    /// <param name="terms">The query's tokens (<see cref="PageIndexText.Tokenize"/>).</param>
    /// <returns>The hits, best-ranked page first.</returns>
    public IReadOnlyList<SearchHit> Search(IReadOnlyList<IndexToken> terms)
    {
        var pages = new List<(string File, int Page)>();
        using (SqliteCommand match = _connection.CreateCommand())
        {
            // An FTS5 phrase: the tokens in double quotes, a double quote inside one doubled.
            match.CommandText = "SELECT file, page FROM pages WHERE pages MATCH $phrase ORDER BY rank";
            match.Parameters.AddWithValue("$phrase", "\"" + string.Join(' ', terms.Select(term => term.Text.Replace("\"", "\"\"", StringComparison.Ordinal))) + "\"");
            using SqliteDataReader reader = match.ExecuteReader();
            while (reader.Read())
            {
                pages.Add((reader.GetString(0), reader.GetInt32(1)));
            }
        }

        var hits = new List<SearchHit>();
        foreach ((string file, int page) in pages)
        {
            hits.AddRange(SearchHit.Find(file, page, Postings(file, page), terms));
        }

        return hits;
    }

    public void Dispose() => _connection.Dispose();

    private List<IndexToken> Postings(string file, int page)
    {
        using SqliteCommand select = _connection.CreateCommand();
        select.CommandText = "SELECT term, start, length FROM postings WHERE file = $file AND page = $page ORDER BY ordinal";
        select.Parameters.AddWithValue("$file", file);
        select.Parameters.AddWithValue("$page", page);
        using SqliteDataReader reader = select.ExecuteReader();
        var tokens = new List<IndexToken>();
        while (reader.Read())
        {
            tokens.Add(new IndexToken(reader.GetString(0), page, reader.GetInt32(1), reader.GetInt32(2)));
        }

        return tokens;
    }
}
