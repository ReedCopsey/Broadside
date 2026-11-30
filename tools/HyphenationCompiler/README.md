# HyphenationCompiler

Builds the embedded resources of `src/Broadside.Layout.Hyphenation` (issue #675) from the hyph-utf8 hyphenation patterns. The package
then loads one language's compiled trie on first use; nothing parses pattern text at run time.

```sh
# A fresh directory, outside the repository: the upstream files are untrusted input and are only read.
git clone https://github.com/hyphenation/tex-hyphen.git /tmp/hyph-src/tex-hyphen
git -C /tmp/hyph-src/tex-hyphen checkout 5684c0f51c0b81133db2efbe60a408b4155a3ff5
dotnet run --project tools/HyphenationCompiler -- /tmp/hyph-src/tex-hyphen/hyph-utf8/tex/generic/hyph-utf8/patterns
```

Inputs, per row of `src/Broadside.Layout.Hyphenation/Data/languages.tsv` (hand-curated: which languages ship and under which
license):

- `txt/hyph-<stem>.pat.txt` and, when present, `txt/hyph-<stem>.hyp.txt`: the patterns and exception words, parsed by
  `Hyphenator.FromPatterns`, the managed parser the `hyphenation-patterns` fuzz target covers;
- `tex/hyph-<stem>.tex`: only its leading comment block, the file's metadata (title, copyright, authors, license, hyphenmins).
  The license notice is copied verbatim into `Data/LICENSE.md`, and the compiler fails when the block no longer contains the
  row's evidence phrase, so an upstream license change cannot slip through a regeneration.

Outputs:

- `Patterns/<tag>.deflate`: raw Deflate of a UTF-8 notice (where the data came from, that it was modified by conversion to a trie,
  and the `.tex` metadata block verbatim, so each data file carries its copyright and license notice), a NUL, then the compiled
  trie (`Hyphenator.Save`).
- `Data/manifest.tsv`: one row per language with the SHA-256 and size of every input and the pattern counts. When it exists the
  inputs must match it (pin check); pass `--update` to accept new upstream files.
- `Data/LICENSE.md`: each shipped file's license and source, with its metadata block verbatim.
- `HyphenationPatterns.g.cs`: the language table of `HyphenationPatterns`.
