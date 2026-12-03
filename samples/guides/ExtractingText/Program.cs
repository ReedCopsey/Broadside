using System.Text.RegularExpressions;
using Broadside;
using Broadside.Layout;
using Broadside.Samples;
using Broadside.Text;

Sample.Start("Extracting text");

ExtractPlainText();
ExtractWordsWithPositions();
ChooseTheReadingOrder();
WalkTheLayoutTree();
FindTables();
ExportTablesToCsv();
WriteMarkdownAndJson();
WriteHtml();
SearchText();
SearchWithARegularExpression();
FeedASearchIndex();
CompareDocuments();
ExtractFieldsWithTemplates();
Sample.Finish();

static void ExtractPlainText()
{
    #region plain-text
    using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
    foreach (PdfPage page in document.Pages)
    {
        TextPage text = page.ExtractText();
        Console.WriteLine(text.PlainText); // words separated by a space, lines by a line feed
    }
    #endregion

    Sample.Expect(document.Pages[0].ExtractText().PlainText == "Hello, Broadside", "the page's text");
}

static void ExtractWordsWithPositions()
{
    #region positions
    using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
    TextPage text = document.Pages[0].ExtractText();
    foreach (TextWord word in text.Words)
    {
        PdfRectangle box = word.Quad.Bounds; // in page space: points, origin at the bottom left
        Console.WriteLine($"'{text.GetWordText(word)}' at ({box.Left:0.#}, {box.Bottom:0.#}), {box.Width:0.#} x {box.Height:0.#}");
    }

    TextGlyph first = text.Glyphs[0];
    Console.WriteLine($"The first glyph is {text.GetGlyphText(first)} in {first.Font.BaseFont} at {first.FontSize} points");
    #endregion

    Sample.Expect(text.Words.Count == 2 && text.GetWordText(text.Words[1]).SequenceEqual("Broadside"), "two words");
}

static void ChooseTheReadingOrder()
{
    #region reading-order
    // A tagged page reads in the order of its structure tree by default; content order is the order the page draws in.
    using PdfDocument document = PdfDocument.Open("layout-two-column-tagged.pdf");
    PdfPage page = document.Pages[0];
    string logical = page.ExtractText().PlainText;
    string drawn = page.ExtractText(new TextExtractionOptions().WithReadingOrder(TextReadingOrder.Content)).PlainText;
    Console.WriteLine($"Structure order: {logical.ReplaceLineEndings(" ")[..60]}...");
    Console.WriteLine($"Content order:   {drawn.ReplaceLineEndings(" ")[..60]}...");
    #endregion

    Sample.Expect(logical != drawn, "the two orders differ on a two-column page drawn row by row");
}

static void WalkTheLayoutTree()
{
    #region layout-tree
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
    #endregion

    int paragraphs = Count(layout.Root, LayoutNodeKind.Paragraph);
    Sample.Expect(paragraphs == 4, $"four paragraphs detected (found {paragraphs})");

    static int Count(LayoutNode node, LayoutNodeKind kind) => (node.Kind == kind ? 1 : 0) + node.Children.Sum(child => Count(child, kind));
}

static void FindTables()
{
    #region tables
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
    #endregion

    Sample.Expect(Descendants(layout.Root).OfType<LayoutTable>().Any(), "a table detected");
}

static void ExportTablesToCsv()
{
    #region tables-csv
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
    #endregion

    Sample.Expect(layout.Tables.Count == 3 && grid.Count == 17, $"three tables, the split one joined (found {layout.Tables.Count}, {grid.Count} rows)");
}

static void WriteMarkdownAndJson()
{
    #region markdown-json
    // Markdown keeps the headings, lists and tables a language model reads better with; JSON keeps the whole tree for a pipeline.
    using PdfDocument document = PdfDocument.Open("layout-tables.pdf");
    string markdown = document.ExtractMarkdown(new MarkdownSaveOptions().WithPageBreaks(true));
    Console.WriteLine(markdown);

    LayoutTree layout = document.ExtractLayout();
    using var json = new MemoryStream();
    layout.SaveJson(json, new LayoutJsonOptions().WithBounds(true));
    Console.WriteLine($"{json.Length} bytes of layout JSON");
    #endregion

    Sample.Expect(markdown.Contains("| --- |", StringComparison.Ordinal), "a pipe table written");
}

static void SearchText()
{
    #region search
    using PdfDocument document = PdfDocument.Open("text-lines-rotated.pdf");
    foreach (TextMatch match in document.FindText(new TextQuery("degrees second")))
    {
        // A phrase matches across a line break: one quad per line, each along its own baseline.
        Console.WriteLine($"Page {match.PageIndex + 1}: \"{match.Text}\" on {match.Quads.Count} lines, glyphs {match.GlyphStart} to {match.GlyphStart + match.GlyphCount - 1}");
    }
    #endregion

    int found = document.FindText(new TextQuery("degrees second")).Count();
    Sample.Expect(found == 3, $"three matches across line breaks (found {found})");
}

static void SearchWithARegularExpression()
{
    #region search-regex
    using PdfDocument document = PdfDocument.Open("text-lines-rotated.pdf");
    TextQuery query = TextQuery.FromRegex(@"\w+ty").WithWholeWord();
    foreach (TextMatch match in document.Pages[0].FindText(query))
    {
        Console.WriteLine($"{match.Text} at {match.Bounds}");
    }
    #endregion

    string[] words = [.. document.Pages[0].FindText(query).Select(match => match.Text)];
    Sample.Expect(words.SequenceEqual(["Ninety", "Thirty"]), $"the words ending in \"ty\" (found {string.Join(", ", words)})");
}

static void FeedASearchIndex()
{
    #region search-index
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
    #endregion

    int hits = postings.Count(posting => posting.Term == term);
    int matches = reopened.FindText(new TextQuery("degrees").WithWholeWord()).Count();
    Sample.Expect(hits > 0 && hits == matches, $"every indexed \"degrees\" is a search match ({hits} postings, {matches} matches)");
}

static void CompareDocuments()
{
    #region compare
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
    #endregion

    string[] kinds = [.. comparison.Changes.Select(change => $"{change.Kind} {change.OldText}|{change.NewText}")];
    Sample.Expect(
        kinds.SequenceEqual(["Changed brown|red", "Deleted very|", "Inserted |exactly"]),
        $"one change, one deletion and one insertion (found {string.Join(", ", kinds)})");
}

static void WriteHtml()
{
    #region html
    // Semantic HTML: headings, lists, tables and figures a browser reflows and a screen reader navigates.
    using PdfDocument document = PdfDocument.Open("layout-tagged.pdf");
    string html = document.ExtractHtml(new HtmlSaveOptions().WithPageAnchors(true));
    File.WriteAllText("layout-tagged.html", html);
    Console.WriteLine($"{html.Length} characters of HTML");
    #endregion

    Sample.Expect(html.Contains("<table>", StringComparison.Ordinal) && html.Contains("<figure>", StringComparison.Ordinal), "a table and a figure written");
}

static void ExtractFieldsWithTemplates()
{
    #region data-extraction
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
    #endregion

    Sample.Expect(
        a["invoiceNumber"] == "INV-2026-0042" && a["total"] == "270.81" && b["invoiceNumber"] == "B-77810" && b["total"] == "1,234.50",
        $"the fields of both layouts (found {a["invoiceNumber"]}, {a["total"]}, {b["invoiceNumber"]}, {b["total"]})");
}
