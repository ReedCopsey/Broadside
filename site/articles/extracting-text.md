---
title: "Extracting text"
---

# Extracting text

This guide reads text out of pages: as plain text, as words and glyphs with their positions, in reading order, and as a layout tree of paragraphs, headings, lists, tables and figures. The code comes from the [`ExtractingText`](https://github.com/michaelstonis/Broadside/tree/main/samples/guides/ExtractingText) sample, which reads files from the repository's test corpus; CI builds and runs it on every change. Extraction only reads, so it works on files of any PDF version.

## Plain text

`PdfPage.ExtractText` returns a `TextPage`. Its `PlainText` puts one space between words and one line feed between lines; `Text` keeps the text of every glyph, as the content shows it.

<!-- snippet: samples/guides/ExtractingText/Program.cs#plain-text -->
```csharp
using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
foreach (PdfPage page in document.Pages)
{
    TextPage text = page.ExtractText();
    Console.WriteLine(text.PlainText); // words separated by a space, lines by a line feed
}
```
<!-- endsnippet -->

Characters come from the font's `ToUnicode` map, then its encoding and glyph names; ligatures and other glyphs that stand for several characters give all of them. `TextGlyph.UnicodeSource` says where each glyph's text came from.

## Words, lines and positions

`Glyphs`, `Words` and `Lines` give every glyph, word and line with a quadrilateral in page space (points, origin at the bottom left), so rotated and skewed text has an exact outline; `Quad.Bounds` is its bounding rectangle. Each glyph also has its font, size, origin, advance and rendering mode.

<!-- snippet: samples/guides/ExtractingText/Program.cs#positions -->
```csharp
using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
TextPage text = document.Pages[0].ExtractText();
foreach (TextWord word in text.Words)
{
    PdfRectangle box = word.Quad.Bounds; // in page space: points, origin at the bottom left
    Console.WriteLine($"'{text.GetWordText(word)}' at ({box.Left:0.#}, {box.Bottom:0.#}), {box.Width:0.#} x {box.Height:0.#}");
}

TextGlyph first = text.Glyphs[0];
Console.WriteLine($"The first glyph is {text.GetGlyphText(first)} in {first.Font.BaseFont} at {first.FontSize} points");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §9.4 (text objects), §9.10 (extraction of text content)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Reading order

A tagged page is read in the order of its structure tree: the order its author meant, whatever order the content draws in. `TextReadingOrder.Content` gives the order the page draws in instead. An untagged page has only content order; the layout tree below finds its reading order.

<!-- snippet: samples/guides/ExtractingText/Program.cs#reading-order -->
```csharp
// A tagged page reads in the order of its structure tree by default; content order is the order the page draws in.
using PdfDocument document = PdfDocument.Open("layout-two-column-tagged.pdf");
PdfPage page = document.Pages[0];
string logical = page.ExtractText().PlainText;
string drawn = page.ExtractText(new TextExtractionOptions().WithReadingOrder(TextReadingOrder.Content)).PlainText;
Console.WriteLine($"Structure order: {logical.ReplaceLineEndings(" ")[..60]}...");
Console.WriteLine($"Content order:   {drawn.ReplaceLineEndings(" ")[..60]}...");
```
<!-- endsnippet -->

Headers, footers and other artifacts are left out of a tagged page's text; `WithArtifacts()` includes them. An `ActualText` replacement always applies; `WithAlternateDescriptions()` and `WithExpansions()` also replace the text a structure element covers with its alternate description, or an abbreviation with its expansion. Text hidden by optional content is left out unless `WithHiddenContent()` is set.

Conformance: [ISO 32000-2 §14.7 (logical structure), §14.8.2.5 (reading order), §14.9 (accessibility support)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## The layout tree

`ExtractLayout` returns a tree of the document's (or a page's) content: sections, headings with their levels, paragraphs, lists and list items, tables with rows and cells, figures, captions, notes and links. A tagged page takes the tree from its structure. An untagged page is analyzed instead: columns from the white space between them, paragraphs from indents and spacing, headings from size and weight, lists from their markers, tables from rules or aligned white space, and running headers and footers that repeat across pages, which are left out.

<!-- snippet: samples/guides/ExtractingText/Program.cs#layout-tree -->
```csharp
// An untagged page has no structure, so the layout tree detects it: columns, paragraphs, headings, lists, tables and figures.
using PdfDocument document = PdfDocument.Open("layout-two-column-untagged.pdf");
LayoutTree layout = document.ExtractLayout();
Print(layout.Root, depth: 0);

static void Print(LayoutNode node, int depth)
{
    string text = node.Text.Length > 50 ? node.Text[..50] + "..." : node.Text;
    Console.WriteLine($"{new string(' ', depth * 2)}{node.Kind}: {text.ReplaceLineEndings(" ")}");
    foreach (LayoutNode child in node.Children)
    {
        Print(child, depth + 1);
    }
}
```
<!-- endsnippet -->

Each node has its `Text`, its `Extents` (the page, bounds and glyphs it covers on each page it spans), its `Language` and `AlternateDescription`, and, on a tagged page, its `StructureElement`. `LayoutOptions.WithDetection` chooses which pages are analyzed: untagged pages (the default), all of them, or none.

## Tables

A `LayoutTable` has its row and column counts, and cells that span rows or columns appear once, in the row where they start. A table that continues on the next page is linked to its other parts through `NextPart` and `PreviousPart`.

<!-- snippet: samples/guides/ExtractingText/Program.cs#tables -->
```csharp
using PdfDocument document = PdfDocument.Open("layout-tables.pdf");
LayoutTree layout = document.Pages[0].ExtractLayout();
foreach (LayoutTable table in Descendants(layout.Root).OfType<LayoutTable>())
{
    Console.WriteLine($"A table of {table.RowCount} rows and {table.ColumnCount} columns");
    foreach (LayoutNode row in table.Children.Where(child => child.Kind == LayoutNodeKind.TableRow))
    {
        Console.WriteLine("  | " + string.Join(" | ", row.Children.Select(cell => cell.Text.ReplaceLineEndings(" "))));
    }
}

static IEnumerable<LayoutNode> Descendants(LayoutNode node) => node.Children.SelectMany(child => Descendants(child).Prepend(child));
```
<!-- endsnippet -->

## Tables to CSV

`LayoutTree.Tables` lists the tables in reading order, one per logical table: a table split over pages is listed once, as its first part. `LayoutTable.SaveCsv` (or `ToCsv`) writes it as RFC 4180 CSV, the parts that continue it on later pages included and a header row they repeat dropped. A field holding the delimiter, a quotation mark or a line break is quoted, line breaks inside a cell become one space, and text is written as extracted, with no number or date parsing. `CsvSaveOptions` sets the delimiter (`WithDelimiter`), the record end (`WithNewLine`, CR LF by default), whether the header rows are written (`WithHeader`), and how a merged cell fills the positions it covers (`WithSpans`: its text in the first only, the default, or repeated in each). `ToGrid` returns the same dense grid of strings, for code that wants rows and columns rather than text.

<!-- snippet: samples/guides/ExtractingText/Program.cs#tables-csv -->
```csharp
// One CSV per logical table: a table continued on the next page is written once, its repeated header dropped.
using PdfDocument document = PdfDocument.Open("layout-tables.pdf");
LayoutTree layout = document.ExtractLayout();
for (int index = 0; index < layout.Tables.Count; index++)
{
    using var writer = new StreamWriter($"table-{index + 1}.csv");
    layout.Tables[index].SaveCsv(writer, new CsvSaveOptions().WithSpans(CsvSpanMode.Repeat));
}

IReadOnlyList<IReadOnlyList<string>> grid = layout.Tables[^1].ToGrid();
Console.WriteLine($"The last table: {grid.Count} rows of {grid[0].Count} columns, starting {string.Join(", ", grid[0])}");
```
<!-- endsnippet -->

How well does detection do on tables without ruling lines, the hard case? A measured corpus of 26 generated pages (24 borderless tables of 1,085 cells: bank statements, price lists, an income statement with indented rows, merged header cells, wrapped cells, sparse and wide tables; and two pages of columns that are not tables) is checked cell for cell against hand-kept CSV. Detection finds 1,051 of the 1,085 cells (recall 0.969), and 98.6% of the cells it reports are right (precision 0.986); 24 of the 26 pages come out exactly, and no table is found on the two pages without one. The misses are columns set closer than half the text height (a date 5 points from its description reads as one column) and total rows under a table whose first column is empty, which are read as lines continuing the last row. A tagged file does not depend on detection: its tables come from the structure tree.

## Markdown and JSON for LLMs

Plain text loses the structure a language model or a search index needs. `ExtractMarkdown` (on the document or a page) and `LayoutTree.ToMarkdown` write the layout tree as Markdown: headings as `#` by level, paragraphs, bullet and numbered lists nested under their items, tables as pipe tables (a table split over pages becomes one), figures as image references or their alternate text followed by their caption, links with a URI as Markdown links, and notes as footnotes. Bold and italic come from the fonts. Headers, footers and page numbers are artifacts, so they are left out.

`MarkdownSaveOptions` chooses the details: `WithPageBreaks` adds a `<!-- page n -->` comment before each page's first block, `WithImages(false)` writes a figure's alternate text in italics instead of an image reference, `WithInlineEmphasis(false)` drops the bold and italic markers, and `WithTables(MarkdownTableStyle.Html)` writes a table with merged cells or no header row as an HTML table with `rowspan` and `colspan` (by default its text is repeated in each cell it covers).

`SaveJson` writes the tree itself as UTF-8 JSON, schema version 1: each node has its `kind`, its `text`, the `pages` it lies on and its `children`, plus `level` for a heading, `numbering` for a list, the grid for tables and cells, `uri` for a link and `alt` for a figure. `LayoutJsonOptions.WithBounds` adds each node's bounds per page. A later schema version only adds properties.

<!-- snippet: samples/guides/ExtractingText/Program.cs#markdown-json -->
```csharp
// Markdown keeps the headings, lists and tables a language model reads better with; JSON keeps the whole tree for a pipeline.
using PdfDocument document = PdfDocument.Open("layout-tables.pdf");
string markdown = document.ExtractMarkdown(new MarkdownSaveOptions().WithPageBreaks(true));
Console.WriteLine(markdown);

LayoutTree layout = document.ExtractLayout();
using var json = new MemoryStream();
layout.SaveJson(json, new LayoutJsonOptions().WithBounds(true));
Console.WriteLine($"{json.Length} bytes of layout JSON");
```
<!-- endsnippet -->

The same tree drives [automatic tagging](accessibility-and-conformance.md#tagging-an-existing-file), which writes it into the document as its structure.

## HTML export

`ExtractHtml` (on the document or a page) and `LayoutTree.SaveHtml` write the layout tree as semantic, reflowable HTML for the web, email or a help center, and as an accessible alternative to a PDF that fails accessibility checks. Each node becomes the element its structure type stands for: sections as `section`, headings as `h1` to `h6`, paragraphs as `p`, lists as `ul` or `ol` (with `start` and `type` from the numbering, the labels dropped) or `dl` for description lists, tables as `table` with a `caption`, a `thead` of header rows, `th scope`, `rowspan`, `colspan` and `headers` (a table split over pages is one table), figures as `figure` with `img alt` and `figcaption`, links with a URI as `a href`, links to a destination in the file as `#id` links to the block they land on, and notes as `aside role="note"` (a note inside running text becomes a numbered reference to it). Languages become `lang` attributes, bold and italic `strong` and `em`, and a form field its current value as text.

All text and attribute values are escaped. Nothing executable is written: no script, no event handler, no inline style, and a link whose URI is not `http`, `https`, `mailto`, `ftp` or `tel` is written as its text.

`HtmlSaveOptions` chooses the details: `WithFragment(true)` writes the body's content only, for inclusion in another page; `WithStyles(false)` leaves out the small built-in stylesheet; `WithPageAnchors(true)` writes `<span id="page-n">` before each page's first block. `WithImages` picks how figures' images are written: `Embedded` (the default) as `data:` URLs, `External` to the streams `WithImageSink` opens, named `page-n-figure-k.png` or `.jpg`, or `None`, which writes the alternate text instead. A figure without alternate text gets `alt=""` and a `data-missing-alt` attribute, so you can find it.

The core passes a figure's single upright baseline JPEG straight through. Everything else (a chart drawn with paths, a figure of several images, a PNG-like image) needs the rasterizer: add `UseFigureRasterizer()` from `Broadside.Rendering`, which writes a single image as a PNG at its own resolution and renders any other figure's region at twice its size. An image that cannot be decoded is left out, with its diagnostic on the document, and its figure keeps its alternate text.

<!-- snippet: samples/guides/ExtractingText/Program.cs#html -->
```csharp
// Semantic HTML: headings, lists, tables and figures a browser reflows and a screen reader navigates.
using PdfDocument document = PdfDocument.Open("layout-tagged.pdf");
string html = document.ExtractHtml(new HtmlSaveOptions().WithPageAnchors(true));
File.WriteAllText("layout-tagged.html", html);
Console.WriteLine($"{html.Length} characters of HTML");
```
<!-- endsnippet -->

The HTML of an untagged file is only as good as [layout detection](#the-layout-tree): check the structure it found with `PdfDocument.AutoTag` (see [automatic tagging](accessibility-and-conformance.md#tagging-an-existing-file)) before you publish it.

## Searching text

`PdfDocument.FindText`, `PdfPage.FindText` and `TextPage.Find` find a `TextQuery` in the same text `ExtractText` returns. A page is searched as its words in reading order joined by single spaces, the breaks between lines included, so a phrase matches across a line break, and any run of white space in the query matches one such break. Each `TextMatch` has the text it covers, its page, the range of `TextPage.Glyphs` that shows it (`GlyphStart`, `GlyphCount`), one quad per line it covers and their `Bounds`. `PdfDocument.FindText` is lazy: it extracts one page at a time as you enumerate, keeps nothing between pages, and takes an optional page range and cancellation token.

<!-- snippet: samples/guides/ExtractingText/Program.cs#search -->
```csharp
using PdfDocument document = PdfDocument.Open("text-lines-rotated.pdf");
foreach (TextMatch match in document.FindText(new TextQuery("degrees second")))
{
    // A phrase matches across a line break: one quad per line, each along its own baseline.
    Console.WriteLine($"Page {match.PageIndex + 1}: \"{match.Text}\" on {match.Quads.Count} lines, glyphs {match.GlyphStart} to {match.GlyphStart + match.GlyphCount - 1}");
}
```
<!-- endsnippet -->

By default case and diacritics are ignored (`WithMatchCase`, `WithMatchDiacritics`), and compatibility characters fold to what they stand for, so "ﬁ" matches "fi" and a full-width "Ａ" matches "A", from a table the library ships rather than the host's globalization data. `WithWholeWord` keeps only matches with no letter or digit just before or after them. A match inside an `ActualText` replacement covers every glyph the replacement stands for. Artifacts and hidden content follow `TextExtractionOptions`, as in extraction: pass options to `PdfPage.FindText` to search them too.

`TextQuery.FromRegex` takes a .NET regular expression. It runs on the page's text unfolded, so diacritics count; case is ignored unless `MatchCase` is set. A match of zero length is skipped, and an expression that runs longer than `RegexTimeout` (2 seconds per page by default) throws `RegexMatchTimeoutException` for that page.

<!-- snippet: samples/guides/ExtractingText/Program.cs#search-regex -->
```csharp
using PdfDocument document = PdfDocument.Open("text-lines-rotated.pdf");
TextQuery query = TextQuery.FromRegex(@"\w+ty").WithWholeWord();
foreach (TextMatch match in document.Pages[0].FindText(query))
{
    Console.WriteLine($"{match.Text} at {match.Bounds}");
}
```
<!-- endsnippet -->

To search the same pages many times, keep `SearchableText.Create(page)` for each page instead of the `TextPage`: it holds only what search needs.

## Extracting fields with templates

`PdfDocument.ExtractData` pulls named fields and tables out of documents that share a layout, such as one supplier's invoices, with an `ExtractionTemplate`: a list of rules, each with a name. The rules are deterministic and work on the same words, positions and search as above; there is no machine learning and no guessing.

- `LabelRule` finds a label with text search (case and diacritics ignored, whole words; or a `Regex`) and takes the value beside it. `ValueDirection.Right`, the default, takes the words on the label's line after it, up to a gap wider than three characters or another label of the template; `Below` takes the nearest line under the label that overlaps it; `RightOrBelow` tries right, then below. `MaxDistance` (200 points) limits how far the value may start, and `ValuePattern` keeps the part of the value it matches and skips candidates it does not match.
- `RegionRule` takes the words whose centers lie in a rectangle. A fixed region is in the page's user space; with `AnchorText`, the rectangle is offsets from the anchor's top-left corner, so the rule still works when the block moves.
- `TableRule` finds a table of the layout tree (see Tables above) by its header cells, ignoring case and runs of white space, and returns the header row and the rows after it, cut to the columns you named.

Right and below are as the page is displayed, its rotation applied. Each match of a label or anchor in reading order is a candidate: `ExtractionResult.Fields` lists them all, the indexer returns the first, and `Confidence` is 1 for a single candidate and 1/n for n of them. A field the document does not have has a `null` value, and a page without text (a scan without OCR) gives an empty result; nothing throws for absent data.

<!-- snippet: samples/guides/ExtractingText/Program.cs#data-extraction -->
```csharp
// Layout A puts each value to the right of its label; layout B puts it under the label. Each layout gets its own template.
var layoutA = new ExtractionTemplate("Invoice layout A",
[
    new LabelRule("invoiceNumber", "Invoice No.:"),
    new LabelRule("dueDate", "Due Date:"),
    new LabelRule("total", "Total Due") { ValuePattern = new Regex(@"\d[\d,]*\.\d{2}") },
    new RegionRule("billTo", new PdfRectangle(0, -60, 250, -10)) { AnchorText = "Bill To" }, // offsets from the anchor's top-left
    new TableRule("lines", ["Description", "Qty", "Amount"]),
]);
var layoutB = new ExtractionTemplate("Invoice layout B",
[
    new LabelRule("invoiceNumber", "Invoice Number") { Direction = ValueDirection.Below },
    new LabelRule("total", "Balance Due") { ValuePattern = new Regex(@"\d[\d,]*\.\d{2}") },
    new TableRule("lines", ["Item", "Quantity", "Total"]),
]);

using PdfDocument invoiceA = PdfDocument.Open("invoice-a.pdf");
using PdfDocument invoiceB = PdfDocument.Open("invoice-b.pdf");
ExtractionResult a = invoiceA.ExtractData(layoutA);
ExtractionResult b = invoiceB.ExtractData(layoutB);
Console.WriteLine($"A: {a["invoiceNumber"]} due {a["dueDate"]}, total {a["total"]}, {a.Tables[0].Rows.Count - 1} line items");
Console.WriteLine($"B: {b["invoiceNumber"]}, total {b["total"]}, {b.Tables[0].Rows.Count - 1} line items");
foreach (ExtractedField field in a.Fields)
{
    // Confidence is 1 for a single candidate and lower when a label matched several times; Value is null when nothing matched.
    Console.WriteLine($"{field.Name} = {field.Value ?? "(missing)"} (page {field.PageIndex + 1}, confidence {field.Confidence})");
}

// Keep the template as JSON beside your code and load it back; the result saves as JSON too.
using (FileStream file = File.Create("invoice-layout-a.json"))
{
    layoutA.Save(file);
}

using (FileStream file = File.OpenRead("invoice-layout-a.json"))
{
    layoutA = ExtractionTemplate.Open(file);
}

using (FileStream file = File.Create("invoice-a.data.json"))
{
    invoiceA.ExtractData(layoutA).SaveJson(file);
}
```
<!-- endsnippet -->

Templates save as JSON (`Save`, `Open`) so you can keep them with your code and version them:

```json
{
  "version": 1,
  "name": "Invoice layout A",
  "rules": [
    { "kind": "label", "name": "invoiceNumber", "label": "Invoice No.:", "direction": "right", "maxDistance": 200 },
    { "kind": "label", "name": "total", "label": "Total Due", "direction": "right", "maxDistance": 200, "valuePattern": "\\d[\\d,]*\\.\\d{2}" },
    { "kind": "region", "name": "billTo", "region": [0, -60, 250, -10], "pageIndex": 0, "anchorText": "Bill To" },
    { "kind": "table", "name": "lines", "headers": ["Description", "Qty", "Amount"] }
  ]
}
```

A label rule has `label` or `labelPattern`; a region is `[left, bottom, right, top]`. Only a pattern's text is stored: a loaded template compiles patterns with `RegexOptions.NonBacktracking`, so a template from an untrusted source cannot hang the extraction (back-references and lookarounds are refused); label patterns ignore case and value patterns do not (write `(?i)` for that). Invalid JSON, an unknown member or rule kind, or a pattern that cannot run without backtracking throws `FormatException`. `ExtractionResult.SaveJson` writes the result as `{"fields": [...], "tables": [...]}`, each field with its `value`, `pageIndex`, `bounds` (`[left, bottom, right, top]`) and `confidence`.

A template describes one layout. In the example, layout A's rules read nothing from layout B, whose values sit under their labels and whose table has other headers: a document whose layout differs beyond what the rules allow needs a template of its own. Pick the template by the sender, or try each and keep the result with the most fields.

## Feeding a search index

Broadside does not ship a search index; it gives an index what it needs to search thousands of documents and jump to a hit on the right page. `PdfDocument.ExtractIndexText` yields a `PageIndexText` per page, lazily: it extracts one page at a time and keeps nothing once the next is read, so a 5,000-page file is indexed in one page of memory. `PdfPage.ExtractIndexText` does the same for one page. Each `PageIndexText` has the page's normalized `Text`, its `Tokens` (each an `IndexToken` with the word, the page, and its start and length in `Text`) and `GetQuads(start, length)`, which turns a stored hit back into the quads to highlight: one per line, the same quads `FindText` returns for the same text.

<!-- snippet: samples/guides/ExtractingText/Program.cs#search-index -->
```csharp
// Indexing: one page at a time; store each token with its page, start and length.
var postings = new List<(string Term, int Page, int Start, int Length)>();
using (PdfDocument document = PdfDocument.Open("text-lines-rotated.pdf"))
{
    foreach (PageIndexText page in document.ExtractIndexText())
    {
        foreach (IndexToken token in page.Tokens)
        {
            postings.Add((token.Text, token.PageIndex, token.Start, token.Length));
        }
    }
}

// Searching: normalize the query as the text was, look it up, and map each stored hit back to the quads to highlight.
string term = PageIndexText.Normalize("DEGREES");
using PdfDocument reopened = PdfDocument.Open("text-lines-rotated.pdf");
foreach (var hit in postings.Where(posting => posting.Term == term))
{
    PageIndexText page = reopened.Pages[hit.Page].ExtractIndexText();
    Console.WriteLine($"Page {hit.Page + 1}: {page.GetQuads(hit.Start, hit.Length)[0].Bounds}");
}
```
<!-- endsnippet -->

The text is normalized exactly as a literal `TextQuery` folds text: compatibility characters fold to what they stand for ("ﬁ" to "fi"), and case and diacritics fold unless `IndexOptions.WithFoldCase(false)` or `WithFoldDiacritics(false)`. A word hyphenated at a line end ("exam-" then "ple" on the next line) is joined into one token, whose quads cover both lines; `WithJoinHyphenation(false)` keeps the parts. Normalize queries with `PageIndexText.Normalize` or `PageIndexText.Tokenize` and the same options, so they compare equal to what was indexed.

Tokens follow the Unicode word boundary rules (UAX #29): "don't", "3,141.5" and "snake_case" are one token each, and "x-ray" is two. Each Han ideograph and Hiragana character is a token of its own, as there is no dictionary segmentation for Chinese, Japanese or Thai; an index that matches CJK phrases as token sequences finds them. Artifacts such as running heads and page numbers are left out unless `WithArtifacts`, hidden content is left out, and invisible text, such as an OCR layer over a scanned page, is indexed. Text in form fields and annotations is not part of the page's content and is not indexed. Embedded files are not indexed either; open each with `PdfDocument.Open` to index it on its own.

`samples/Broadside.FullTextSearchSample` indexes files with SQLite FTS5 and with Lucene.NET, runs a query on each, and maps the hits back to quads. Those packages are the sample's only; the library itself references neither.

## Comparing documents

`PdfDocument.CompareText` compares this document's words, as the old version, with another's, as the new one. Each document's pages are extracted in reading order and flattened into one sequence of words, so text that only moves to the next page is not a change, and the shortest edit script between the two sequences is found with Myers' diff. A run of deleted words next to a run of inserted words is one `Changed`; a change whose words are on more than one page is split per page. Each `TextChange` has its `Kind` (`Inserted`, `Deleted` or `Changed`) and, for each side, the page, the text and one quad per line, with -1, an empty text and no quads on a side that has no words.

<!-- snippet: samples/guides/ExtractingText/Program.cs#compare -->
```csharp
using PdfDocument old = PdfDocument.Open("compare-old.pdf");
using PdfDocument @new = PdfDocument.Open("compare-new.pdf");
TextComparison comparison = old.CompareText(@new);
foreach (TextChange change in comparison.Changes)
{
    // Inserted, Deleted or Changed, with each side's page, text and one quad per line (-1, "" and none on a side without words).
    Console.WriteLine($"{change.Kind}: \"{change.OldText}\" -> \"{change.NewText}\"");
}

// Strike the old words out on the old version and highlight the new ones on the new version, then save both.
old.AddComparisonMarkup(comparison, isNewSide: false);
@new.AddComparisonMarkup(comparison, isNewSide: true);
```
<!-- endsnippet -->

`TextComparisonOptions` sets how words compare. Case counts unless `WithMatchCase(false)`, which folds words as a search does (compatibility characters and case; diacritics still count). `WithIgnorePunctuation` compares words without their punctuation and skips words that are only punctuation. Artifacts, such as running heads and page numbers, are left out unless `WithArtifacts`. `WithMaxEditDistance` (100,000 words by default) bounds the whole-document diff: past it, which is the sign of reordered documents, each page is compared with the page of the same index instead and `TextComparison.ComparedByPage` is set.

`AddComparisonMarkup` adds one StrikeOut annotation per deletion or change on the old side, or one Highlight per insertion or change on the new side, with a quadrilateral per line, the kind in `Subj` and the other side's text in `Contents`. For changes text cannot show, such as moved images and color changes, compare the rendered pages with `VisualComparison` (see [Rendering](rendering.md#comparing-pages)).

