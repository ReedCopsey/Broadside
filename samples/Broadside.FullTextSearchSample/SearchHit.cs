using Broadside.Text;

namespace Broadside.FullTextSearchSample;

/// <summary>One occurrence of a query: the file, the zero-based page, and where it is in the page's index text (<see cref="PageIndexText.Text"/>).</summary>
/// <param name="File">The file.</param>
/// <param name="Page">The zero-based page.</param>
/// <param name="Start">Where the hit starts in the page's index text.</param>
/// <param name="Length">Its length, from the start of its first token to the end of its last.</param>
internal readonly record struct SearchHit(string File, int Page, int Start, int Length)
{
    /// <summary>Finds the runs of consecutive tokens that read as the query's tokens.</summary>
    /// <param name="file">The file the tokens are from.</param>
    /// <param name="page">The page the tokens are from.</param>
    /// <param name="tokens">The page's tokens, in order.</param>
    /// <param name="terms">The query's tokens.</param>
    /// <returns>A hit per run, in order; runs do not overlap.</returns>
    public static IEnumerable<SearchHit> Find(string file, int page, IReadOnlyList<IndexToken> tokens, IReadOnlyList<IndexToken> terms)
    {
        for (int i = 0; i + terms.Count <= tokens.Count; i++)
        {
            int matched = 0;
            while (matched < terms.Count && tokens[i + matched].Text == terms[matched].Text)
            {
                matched++;
            }

            if (matched == terms.Count)
            {
                IndexToken first = tokens[i], last = tokens[i + matched - 1];
                yield return new SearchHit(file, page, first.Start, last.Start + last.Length - first.Start);
                i += matched - 1;
            }
        }
    }
}
