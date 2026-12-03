namespace Broadside.Text;

/// <summary>One word of a page's normalized text, as a search index stores it: the word, its page and where it is in the page's text.</summary>
/// <remarks>
/// ISO 32000-2 §9.10 and §14.8.2.6.2. Store the page, start and length with the word; <see cref="PageIndexText.GetQuads"/> turns them
/// back into the quads to highlight.
/// </remarks>
/// <param name="Text">The word, normalized: <see cref="PageIndexText.Text"/> from <paramref name="Start"/> for <paramref name="Length"/> characters.</param>
/// <param name="PageIndex">The zero-based page, or -1 for a token of a text tokenized on its own (<see cref="PageIndexText.Tokenize"/>).</param>
/// <param name="Start">Where the word starts in <see cref="PageIndexText.Text"/>, in UTF-16 code units.</param>
/// <param name="Length">The word's length in UTF-16 code units.</param>
public readonly record struct IndexToken(string Text, int PageIndex, int Start, int Length);
