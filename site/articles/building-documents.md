---
title: "Building documents"
---

# Building documents

The document builder in `Broadside.Layout` describes a document as nested content in plain C#: lambdas for structure, short modifier chains for detail. It lays the content out through the flow engine and returns an ordinary `PdfDocument`, tagged and with its fonts embedded. It is a front over flow layout, not a second layout engine: every element becomes a flow block, and a test proves the bytes match the same blocks built by hand.

The builder is stable 1.x API: it follows the same versioning promise as the rest of Broadside, and using it needs no opt-in.

Every sample on this page is compiled and run in CI from [`samples/Broadside.BuilderSamples`](https://github.com/michaelstonis/Broadside/tree/main/samples/Broadside.BuilderSamples), and its output is checked with qpdf and veraPDF.

## Hello

```csharp
using Broadside;
using Broadside.Layout.Flow;

using PdfDocument pdf = PdfDocument.Create(doc => doc
    .WithTitle("Hello")
    .WithLanguage("en-US")
    .Content(c =>
    {
        c.Heading(1, "Hello, Broadside");
        c.Paragraph("This page is tagged, embeds its font and opens in any reader.");
    }));

pdf.Save("hello.pdf");
```

With nothing configured:

- The page is A4 with 20 mm margins (`Theme.Default.Page`). It never comes from the machine's region; `Theme.Letter` gives US Letter.
- The body font is Helvetica's metric twin, Liberation Sans, embedded and subset on save.
- The output is tagged `Document` > `H1`, `P`, with the language and the title written and the title shown in the window.
- Your lambdas run once, top to bottom, on the calling thread. Layout runs after the outermost lambda returns.
- The same input and options give the same bytes. Fix the clock with `new PdfOptions().UseTimeProvider(...)` for byte-identical output.

## The shape of the API

- **Structure uses lambdas; detail uses chains.** A method that opens a scope (`Section`, `Content`, `Table`, `Row`, `List`, `Columns`, `Group`) takes a lambda. A method that adds an element returns its builder, so its modifiers chain: `c.Paragraph(text).Justify().SpaceAfter(6)`.
- **Each scope offers only what is valid there.** A table row has `Cell` and `HeaderCell`, not `Heading`.
- **Builders are `ref struct` handles.** A nested lambda cannot capture the builder of an outer scope, so content can never land in the wrong place, and a builder cannot be kept or used across `await`. Reusable pieces are methods (see [Components](#components-and-themes)).
- **Modifiers are bare** (`Bold()`, `FontSize(9)`, `AlignRight()`): they describe the element. Document settings that mirror an options type keep its names (`WithTitle`, `WithPdfUAConformance`).

## Units and values

- `Length` stores points, PDF's unit. A `double` converts to it as points.
- `Length.Millimeters(20)`, `Length.Centimeters(2)`, `Length.Inches(1)` make the others. `using Broadside.Layout.Flow.Units;` adds `20.Mm`, `2.5.Cm`, `1.In` and `12.Pt`.
- Relative widths are `ColumnWidth` values (`Proportional`, `Percent`, `Auto`), and a `Length` converts to `ColumnWidth.Fixed`. Images and drawings have `FillWidth()`.
- Colors are the core's `PdfColor`; `PdfColor.FromHex("#0B5FFF")` reads CSS-style hex.

## A report with a header, a footer and page numbers

```csharp
using Broadside.Layout.Flow.Units;

PdfDocument.Create(doc => doc
    .WithTitle($"Field report, {report.Quarter}")
    .WithAuthor(report.Team)
    .WithLanguage("en-GB")
    .WithTheme(Theme.Default.WithBaseSize(10.5))
    .Section(s => s
        .Size(PageSize.A4)
        .Margins(top: 25.Mm, right: 20.Mm, bottom: 25.Mm, left: 20.Mm)
        .FirstPageHeader(h => { })                      // an empty header draws nothing
        .Header(h => h.Left($"Field report, {report.Quarter}").Right(report.Team))
        .Footer(f => f.Center($"Page {PageField.Number} of {PageField.Count}"))
        .Content(c =>
        {
            c.Heading(1, "Field report");
            c.Paragraph(report.Summary).Justify();
            foreach (Region region in report.Regions)
            {
                c.Heading(2, region.Name).KeepWithNext();
                foreach (string note in region.Notes)
                {
                    c.Paragraph(note);
                }

                if (region.Incidents.Count == 0)
                {
                    c.Paragraph("No incidents were reported.").Italic().Color(Theme.Default.Muted);
                }
            }
        })));
```

`$"Page {PageField.Number} of {PageField.Count}"` is a typed interpolated string. `PageField.Number`, `PageField.Count` and `PageField.Label` (the page label) are filled in per page. Literal text is always literal: a string containing `{page}` prints `{page}`, so user data can never inject a field. Headers, footers and everything a section draws around the content are artifacts, skipped by assistive technology.

## Tables

```csharp
c.Table(t =>
{
    t.Columns(ColumnWidth.Proportional(3), ColumnWidth.Proportional(1), ColumnWidth.Proportional(1), 28.Mm);
    t.Header(h =>
    {
        h.Cell("Region");
        h.Cell("Q3").AlignRight();
        h.Cell("Q4").AlignRight();
        h.Cell("Change").AlignRight();
    });

    foreach (RegionResult r in results)
    {
        t.Row(row =>
        {
            row.HeaderCell(r.Name);                     // TH with Row scope
            row.Cell(r.Q3.ToString("N0", culture)).AlignRight();
            row.Cell(r.Q4.ToString("N0", culture)).AlignRight();
            row.Cell(r.Change.ToString("P1", culture)).AlignRight()
               .Color(r.Change < 0 ? theme.Negative : theme.Text);
        });
    }
})
.Caption("Table 1. Units shipped by region")
.Striped()
.Border(0.5, theme.Border);
```

- `Header` rows repeat on every page and are tagged `TH` with column scope; `HeaderCell` is a `TH` with row scope.
- `Cell(...).ColumnSpan(2).RowSpan(3)` span cells. `Caption` writes a `Caption` inside the `Table`.
- `t.Row("North", "120", "135")` is the fast path for plain rows: it allocates no closure, for tables of thousands of rows.
- `.Width(80.Mm).AlignRight()` makes a narrow table, such as an invoice's totals, sit at the right edge.

## Images and drawings

```csharp
ImageSource logo = ImageSource.FromFile("assets/logo.png");   // read once, embedded once per document

c.Image(logo, "Acme Instruments logo").Width(40.Mm);
c.DecorativeImage(logo).Width(20.Mm).AlignCenter();           // an artifact

c.Drawing(120.Mm, 50.Mm, "Bar chart of units shipped in Q4: North 135, South 104, East 151, West 112.", (canvas, box) =>
{
    double slot = box.Width / results.Count;
    double max = results.Max(r => r.Q4);
    canvas.SetFillColor(theme.Accent);
    for (int i = 0; i < results.Count; i++)
    {
        canvas.Rectangle((i * slot) + (slot * 0.2), 0, slot * 0.6, box.Height * results[i].Q4 / max);
    }

    canvas.Fill();
})
.Caption("Figure 1. Units shipped in Q4");
```

SVG stays vector. `Svg` imports the file once per document as a form XObject and places it as a figure, at its own size or scaled to a width or height you give; an SVG `ImageSource` passed to `Image` or `DecorativeImage` is drawn the same way (sources are recognized by their bytes: PNG, JPEG, or markup starting with `<svg` or `<?xml`):

```csharp
ImageSource chart = ImageSource.FromFile("assets/q4-chart.svg");

c.Svg(chart, "Bar chart of units shipped in Q4: North 135, South 104, East 151, West 112.", width: 120.Mm)
    .Caption("Figure 2. Units shipped in Q4");
```

What the importer skips or repairs is recorded on the document as `SvgDiagnostics` codes; see [Writing](writing.md#svg) for the supported subset.

Alternate text is a required argument; `DecorativeImage` and `DecorativeDrawing` are the explicit way out. A drawing's callback gets the page's canvas with (0, 0) at the box's bottom-left corner, inside the figure's marked content. Whatever it leaves unbalanced (an open `SaveState`, marked content, a text object) is balanced again and reported as a `DrawingStateUnbalanced` diagnostic.

## Barcodes

Barcodes and QR codes are vector drawings: each run of dark modules is one filled rectangle, so they stay sharp at any print resolution and add no image to the file. The encoders are managed code in `Broadside.Layout`; there is nothing else to install.

```csharp
c.Barcode(Barcode.QrCode("https://example.com/orders/2026-0042"), 30.Mm, 30.Mm);    // Alt: "QR code: https://example.com/orders/2026-0042"
c.Barcode(Barcode.Gs1128("(01)09501101530003(17)250101(10)ABC123"), 80.Mm, 22.Mm, "Shipping label barcode");
c.Barcode(Barcode.Ean13("590123412345"), 40.Mm, 25.Mm).AlignRight();               // the check digit is added
c.Barcode(Barcode.DataMatrix("PO 4500012345"), 15.Mm, 15.Mm, options: new BarcodeOptions().WithQuietZone(false));
c.Barcode(Barcode.Pdf417("M1DOE/JANE EABC123 LAXJFKAA 0123 330Y012A0042 100", errorCorrectionLevel: 4), 70.Mm, 25.Mm);
```

- `Barcode.Code128`, `Gs1128`, `Code39`, `Ean13`, `UpcA`, `QrCode`, `DataMatrix` and `Pdf417` encode when called and throw `ArgumentException` naming the character or length that cannot be encoded, such as a lowercase letter in Code 39 or text too long for the largest QR code.
- Code 128 switches code sets to keep the symbol short. QR codes take the smallest version that holds the data, mix numeric, alphanumeric and byte segments, and try all eight masks; `QrErrorCorrection` sets the level (Medium by default). Text outside Latin-1 is written as UTF-8 after an ECI header.
- PDF417 compacts digit runs, text and bytes, takes an error correction level from 0 to 8 (2 by default), and picks rows and columns for a symbol about three times as wide as it is tall.
- A barcode is a `Figure`. Its alternate text defaults to the kind and the data; pass your own when the data means nothing read aloud. Linear symbols print their digits under the bars in the current style's font.
- The box includes the quiet zone, the light margin scanners need, unless `WithQuietZone(false)` says the page already leaves it. A two-dimensional symbol keeps square modules and is centered in its box.

Outside the builder, draw on any canvas: a page, a template's decoration, a form XObject.

```csharp
using PdfCanvas canvas = page.CreateCanvas();
canvas.DrawBarcode(Barcode.Code128("INV-2026-0042"), new PdfRectangle(400, 720, 560, 770),
    new BarcodeOptions().WithFont(font, 8).WithBackground(PdfColor.FromGray(1)));
```

On a bare canvas the human-readable text needs a font from `WithFont`; without one, only the bars are drawn.

## Hyphenation

Justified text and narrow columns look gappy without hyphenation, and a long compound word can overflow a table cell. Add the
`Broadside.Layout.Hyphenation` package and turn it on for the document; each word is hyphenated by the patterns of its language.

```csharp
using PdfDocument pdf = PdfDocument.Create(doc => doc
    .WithLanguage("en-US")
    .WithHyphenation(HyphenationPatterns.Default)
    .Content(c =>
    {
        c.Paragraph("Hyphenation lets justified paragraphs in narrow columns avoid enormous gaps.").Justify();
        c.Paragraph("Die Donaudampfschifffahrtsgesellschaft veröffentlicht Fahrpläne.").Language("de");
        c.Paragraph("SKU-2026-0042 and other codes stay whole.").Hyphenate(false);
    }));
```

- A word breaks at a hyphenation point only when it does not fit the line, so text that fits lays out exactly as without
  hyphenation. The break shows a hyphen, like a soft hyphen (U+00AD) you type yourself, and the word reads back whole: text
  extraction, search and copy return `Donaudampfschifffahrtsgesellschaft`, not two halves.
- The language comes from the run, then the paragraph, then what it inherits from groups, sections and `WithLanguage`. Lookup drops
  subtags from the end, so `de-CH` and `de-AT` use the `de` patterns. A language with no patterns is not hyphenated.
- Only words of letters are hyphenated. A word that already has a hyphen or soft hyphen keeps your points only; right-to-left and
  ideographic text, numbers, codes and addresses are left alone.
- `Hyphenation` sets the limits: `WithMaxConsecutiveLines` (2 by default) stops a third hyphenated line in a row, and
  `WithMinWordLength` (5) skips short words. `Hyphenate(false)` on a paragraph or group turns it off there, `Hyphenate()` back on.
- Bring your own patterns with `Hyphenator.FromPatterns("en-US", patterns, exceptions)` (TeX pattern syntax, such as a hyph-utf8
  `.pat.txt` file) and register them with `Hyphenation.None.WithHyphenator(...)`. `Save` and `Hyphenator.Open` keep them compiled.
  Outside the builder, `ParagraphStyle.WithHyphenation` does the same for a `Paragraph`.

The package bundles the hyph-utf8 patterns whose licenses are permissive, each loaded the first time a word of its language is
hyphenated: Afrikaans (`af`), Assamese (`as`), Belarusian (`be`), Bulgarian (`bg`), Bengali (`bn`), Coptic (`cop`), Church Slavonic
(`cu`), Welsh (`cy`), Danish (`da`), German in reformed (`de-1996`, also `de`), traditional (`de-1901`) and Swiss traditional
(`de-CH-1901`) spelling, monotonic and polytonic Greek (`el-monoton`, also `el`, and `el-polyton`), British and American English
(`en-GB`, `en-US`, also `en`), Spanish (`es`), Estonian (`et`), Basque (`eu`), Finnish school hyphenation (`fi-x-school`), French (`fr`), Friulian
(`fur`), Irish (`ga`), Galician (`gl`), Ancient Greek (`grc`), Gujarati (`gu`), Hindi (`hi`), Croatian (`hr`), Italian (`it`), Georgian (`ka`), Kazakh
(`kk`), Kannada (`kn`), Latin (`la`, `la-x-classic`, `la-x-liturgic`), Lithuanian (`lt`), Malayalam (`ml`), Mongolian (`mn-Cyrl`,
also `mn`), Marathi (`mr`), Ethiopic scripts (`mul-Ethi`), Norwegian Bokmål and Nynorsk (`nb`, also `no`, and `nn`), Dutch (`nl`),
Occitan (`oc`), Odia (`or`), Punjabi (`pa`), Pali (`pi`), Polish (`pl`), Portuguese (`pt`), Romansh (`rm`), Sanskrit (`sa`), Slovak
(`sk`), Slovenian (`sl`), Albanian (`sq`), Tamil (`ta`), Telugu (`te`), Turkmen (`tk`), Ukrainian (`uk`) and Pinyin (`zh-Latn-pinyin`).
Languages whose patterns are under LPPL, GPL, LGPL or MPL only (among them Catalan, Czech, Russian, Swedish, Turkish and Hungarian)
are not bundled; load them yourself with `Hyphenator.FromPatterns` if their license suits you. The package's
`licenses/hyph-utf8/LICENSE.md` lists each file's license and authors.

## Vertical text

Japanese books, legal notices and some Chinese and Korean publications set text top to bottom, with columns running right to
left. Give a section the vertical writing mode and a CJK font with vertical metrics (an OpenType font such as Noto Sans JP):

```csharp
FontFamily mincho = FontFamily.FromPrograms(File.ReadAllBytes("NotoSerifJP-Regular.otf"));

using PdfDocument pdf = PdfDocument.Create(doc => doc
    .WithLanguage("ja")
    .Section(s => s
        .WritingMode(FlowWritingMode.VerticalRightToLeft)
        .Footer(f => f.Center($"{PageField.Number}"))
        .Content(c => c.Paragraph(p =>
        {
            p.Text("「縦書き」の文章は、PDF 2.0 で");
            p.Text("20").Upright();
            p.Text("年も読まれる。");
        }).Font(mincho))));
```

- Each line is a column as long as the body is tall. Columns follow one another from the right edge of the body to the left, and
  the page breaks at the left edge. Line breaking is the same as for horizontal text (UAX #14 keeps opening brackets with what
  follows them); alignment runs along the column, so `Left` is the top and `Right` the bottom.
- Ideographs, kana, Hangul, fullwidth forms and CJK punctuation stand upright, shown in the font's vertical variant
  (`PdfCanvasFont.GetVerticalFont`, an `Identity-V` font over the same subset) with the OpenType `vert` and `vrt2` features, so
  brackets turn and full stops move to the top right of their cell. Latin text and digits are turned a quarter turn clockwise.
- `Upright()` on a span of up to four characters sets it across the column in one em (tate-chu-yoko), squeezed when it is wider.
  Outside the builder it is `new TextRun("20") { Upright = true }`.
- Headers, footers, watermarks and decorations stay horizontal: they belong to the page, not the flow.
- Tables, grids, columns, images and drawings are laid out horizontally and turned with the page as a block; the layout records
  `VerticalBlockRotated` (Information) so you know. Form fields, floats, footnotes, and paragraphs in a Standard 14 font (which has
  no vertical metrics) are refused with an `ArgumentException` before anything is drawn.
- Tagged output gives the section's `Sect` and its blocks `WritingMode /TbRl`, and text extraction reads the columns in order.
  Outside the builder, set `PageTemplate.WritingMode` on the template of a `FlowDocument` section.

Ruby (furigana), warichu, vertical tables and lists with vertical markers are not supported yet.

## Columns, components and themes

`Columns` places blocks side by side, without pretending to be a table: each column is tagged as one `Div`, read in column order.

```csharp
c.Columns(cols =>
{
    cols.Column(col =>
    {
        col.Image(theme.Logo!, $"{invoice.Seller.Name} logo").Width(35.Mm);
        col.AddressBlock(invoice.Seller);
    });
    cols.Column(col =>
    {
        col.Heading(1, "Invoice").AlignRight();
        col.Paragraph($"No. {invoice.Number}").AlignRight();
    });
});
```

<a id="components-and-themes"></a>**Components are extension methods.** There is no interface to implement and no lifecycle; a component can take any parameters, loop, branch and call other components:

```csharp
public static class InvoiceComponents
{
    private static readonly Style AddressStyle = new() { LineHeight = 1.25 };

    public static void AddressBlock(this ContainerBuilder c, Address address) =>
        c.Group(g =>
        {
            g.Paragraph(address.Name).Bold().SpaceAfter(0);
            foreach (string line in address.Lines)
            {
                g.Paragraph(line).SpaceAfter(0);
            }

            g.Paragraph(address.Country);
        })
        .Style(AddressStyle)
        .KeepTogether();
}
```

**Themes are immutable records**, safe to share across concurrent builds:

```csharp
public static readonly Theme Acme = Theme.Default with
{
    BaseSize = 10,
    Accent = PdfColor.FromHex("#0B5FFF"),
    Headings = Theme.Default.Headings with { H1 = new Style { FontSize = 22, SpaceAfter = 4.Mm } },
    Logo = ImageSource.FromFile("assets/acme.png"),
};
```

A `Theme` holds the fonts (`BodyFont`, `HeadingFont`, `MonospaceFont`), the base size and line height, a small palette (`Text`, `Muted`, `Accent`, `Border`, `Subtle`, `Negative`), element styles (`Body`, `Headings`, `Caption`, `Link`, `TableHeader`, `HeaderFooter`), the table style, the page setup and an optional logo. A `FontFamily` comes from font programs (`FontFamily.FromPrograms(regular, bold, italic, boldItalic)`), from the document's font resolver (`FontFamily.Resolve("Noto Sans")`) or from the Standard 14 metrics (`FontFamily.Standard(Standard14Family.Times)`), and `WithFallback` adds a family for characters the first cannot encode.

### How styles are inherited

A `Style` is a partial style: every property is optional, and an unset one inherits. The nearest setting wins, by lexical scope:

1. **Theme.** `Theme.Body` is the root of all text; `Theme.Headings`, `Theme.Caption`, `Theme.TableHeader` and `Theme.Link` apply to those elements over it.
2. **Scope.** A section, group, columns block, list, table, row or cell carries a style everything inside inherits.
3. **Element.** Modifiers (`.Bold()`, `.FontSize(9)`, `.Style(note)`) apply to the element and its spans.
4. **Span.** `t.Text("x").Italic()` applies to that span only.

Text properties (font, size, weight, color, language) inherit; box properties (space before and after) do not, so a group's `SpaceAfter` never adds space after each child. A language is written only where it differs from its parent's.

## Grids, floats and footnotes

**Grids** place blocks at rows and columns, like the tiles of a dashboard, without the semantics of a table. Columns size like a
table's (`ColumnWidth`), each row is as tall as its tallest cell, cells span rows and columns, and the grid breaks between rows across
pages. Each cell is tagged as one `Div`, row by row, so a screen reader never announces a table.

```csharp
c.Grid(g =>
{
    g.Columns(ColumnWidth.Proportional(), ColumnWidth.Proportional(), 40.Mm);
    g.Gap(4.Mm, 4.Mm);
    g.Cell(0, 0, cell => cell.Heading(3, "Revenue"));
    g.Cell(0, 1, cell => cell.Heading(3, "Costs"));
    g.Cell(0, 2, cell => cell.Paragraph("+12%").Bold(), rowSpan: 2);
    g.Cell(1, 0, cell => cell.Paragraph("Every region grew this quarter."), columnSpan: 2);
});
```

A cell that spans past the declared columns, or overlaps another, is refused when the document is built.

**Floats** set content at one side, such as an image or a call-out, and the paragraphs after it flow beside it until they pass its
bottom, then return to the full width.

```csharp
c.Float(FloatSide.Right, 60.Mm, f => f.Image(photo, "The new warehouse")).Gap(5.Mm);
c.Paragraph("The new warehouse opened in March ...");
```

- A float that does not fit below the cursor moves to the top of the next page, and the text after it fills the rest of the page
  (`FloatMovedToNextPage`, information). In a table cell or a column it starts the next page of that region instead.
- A float wider than the space it is in is narrowed to it; one that leaves no room beside it, or is taller than a page, is laid out in
  the flow. A second float on the same side starts below the first.
- It is tagged as one `Div` where you declared it, even when it is drawn on the next page. Floats inside floats are refused.

**Footnotes** put a raised number in the text and the note at the foot of the page that cites it, above the footer, below a short rule.

```csharp
using PdfDocument pdf = PdfDocument.Create(doc => doc
    .WithFootnotes(FootnoteStyle.Default.WithRestartEachPage(true))
    .Content(c => c.Paragraph(t =>
    {
        t.Text("Revenue grew 12%");
        t.Footnote("Unaudited figures, as of 30 September.");
        t.Text(" across every region.");
        t.Footnote(note =>
        {
            note.Paragraph("Regions as defined in the annual report:");
            note.List(l => { l.Item("North"); l.Item("South"); });
        });
    })));
```

- The marker is the number at 70% of the text size, raised a third of it, and links to the note. The note is in the body style at
  80% of its size unless its content says otherwise.
- Room for a line's notes is reserved before the line is placed, so a line whose note does not fit moves to the next page with it.
  The notes of a page take at most half of it: a longer note continues at the foot of the next page (`FootnoteSplit`, information).
- `FootnoteStyle` sets the numbering (`WithNumbering`: decimal, letters or Roman numerals), whether it starts again on each page
  (`WithRestartEachPage`, which lays the document out again until the numbers settle) and the width of the rule (`WithSeparator`, 0
  for none).
- A footnote in a table cell, a column or a float still goes to the foot of the page. Footnotes inside notes are refused.
- Tagged output makes the note an `FENote` right after the citing paragraph, holding its number as `Lbl`, and the marker a `Link` to
  it with a structure destination; each names the other with `Ref`, as PDF/UA-2 requires. In the PDF 1.7 namespace (PDF/UA-1) the note
  is role-mapped to `Note` with an `ID`. The note is anchor `footnote-1` (or the footnote's `Id`) and the marker `footnote-1-ref` in
  `FlowLayoutResult.Anchors`.

Outside the builder, `GridBlock`, `FloatBlock` and the `Footnote` inline element do the same for a `FlowDocument`, whose `Footnotes`
property holds the style.

## An invoice with an attached file

```csharp
PdfDocument.Create(doc => doc
    .WithTitle($"Invoice {invoice.Number}")
    .WithLanguage("en-GB")
    .WithTheme(theme)
    .WithPdfAConformance(PdfAConformance.PdfA3u)
    .AttachFile("invoice.xml", invoice.ToXml(), PdfFileRelationship.Alternative)
    .Section(s => s
        .Footer(f => f.Left(invoice.Seller.Name).Right($"Page {PageField.Number} of {PageField.Count}"))
        .Content(c => { /* columns, the lines table, the totals table */ })));
```

`AttachFile` embeds the file, lists it among the document's attachments and associates it with the document, with its MIME type from the file name. Under PDF/A, files of any kind may be attached at PDF/A-3 and PDF/A-4f only. The full invoice is in the samples.

## Links, a table of contents and the outline

```csharp
PdfDocument.Create(doc => doc
    .WithTitle("Broadside user guide")
    .WithLanguage("en-US")
    .WithOutlineDepth(3)                              // the default is 3; 0 turns the outline off
    .Content(c =>
    {
        c.Heading(1, "Broadside user guide");
        c.TableOfContents().Title("Contents").Depth(2);
        c.PageBreak();

        c.Heading(2, "Installing").Id("install");
        c.List(l =>
        {
            l.Item("Add the Broadside package.");
            l.Item(i =>
            {
                i.Paragraph("Add the optional packages you need:");
                i.List(sub => sub.Item("Broadside.Rendering, for PNG output")).Bullet("–");
            });
        }).Numbered();

        c.Heading(2, "Reading files");
        c.Paragraph(t =>
        {
            t.Text("Install the packages first (see ");
            t.Link("Installing", to: "install");
            t.Text(" on page ");
            t.PageOf("install");
            t.Text("), or read the ");
            t.Link("online guide", new Uri("https://example.org/guide"));
            t.Text(".");
        });
    }));
```

- **Outline.** Headings build the document outline (bookmarks) down to `WithOutlineDepth`, 3 by default, each entry going to its heading.
- **Ids.** `.Id("install")` on a heading, paragraph, image, drawing or table names it: it becomes a named destination that `t.Link(text, to: id)` and `t.PageOf(id)` reach. A link to an id no element has is an `AnchorNotFound` diagnostic, and its text stays plain.
- **Table of contents.** `TableOfContents()` lists the headings down to `Depth` (3 by default), each linked to its heading, with a dot leader and the page number, tagged `TOC` and `TOCI`. `Title` adds a title above it in the level-2 heading look, tagged as a paragraph so it does not list itself.
- **Forward references.** Page numbers in a table of contents or from `PageOf` are known only after layout, so layout runs again until they are stable, at most three passes; if they still change, a `ForwardReferencesNotConverged` diagnostic says so and the last pass stands. Your lambdas never run twice.

## Forms

```csharp
PdfDocument.Create(doc => doc
    .WithTitle("Equipment loan request")
    .WithLanguage("en-GB")
    .WithPdfUAConformance(PdfUAConformance.PdfUA1)
    .Content(c =>
    {
        c.Heading(1, "Equipment loan request");
        c.TextField("name", "Full name").Width(90.Mm).Required();
        c.ComboBox("site", "Site", ["Leeds", "Manchester", "York"]).Value("Leeds");
        c.TextField("items", "Items requested").Multiline(lines: 4);
        c.RadioGroup("collection", "Collection", ["Pick up", "Deliver to my desk"]).Value("Pick up");
        c.CheckBox("terms", "I will return the equipment in working order").Required();
        c.SignatureField("signature", "Signature").Size(70.Mm, 20.Mm);
    }));
```

Fields are flow blocks: layout places each one and its label, and the AcroForm field is created where it lands. The label is a required argument: it is drawn above the field (beside it with `.LabelBeside()`, and always beside a check box or radio button) and written as the field's alternate name. Each field is tagged `Form` with its label and its widget, pages with fields get `/Tabs /S`, and the appearances come from the forms writer. A field name used twice throws.

## Markdown

`c.Markdown(text)` adds Markdown to any container, and `PdfDocument.CreateFromMarkdown(text)` makes a whole document of it. The parser is managed code in `Broadside.Layout` for CommonMark 0.31 (it passes the spec's 652 examples) with the GitHub tables, `~~strikethrough~~`, bare `www.` and `https://` links and `- [x]` task lists; `WithGitHubExtensions(false)` turns those off.

```csharp
using PdfDocument pdf = PdfDocument.CreateFromMarkdown(File.ReadAllText("README.md"),
    new MarkdownOptions().WithBaseDirectory("docs"),          // relative image paths are read from here
    doc => doc.WithLanguage("en").WithTheme(Theme.Letter));   // runs first: metadata, theme, profile

PdfDocument.Create(doc => doc.WithTitle("Status").WithLanguage("en").Content(c =>
{
    c.Heading(1, "Status");
    c.Markdown(statusMarkdown, new MarkdownOptions().WithImageResolver(path => charts.TryGetValue(path, out byte[]? png) ? ImageSource.FromBytes(png) : null));
}));
```

| Markdown | Becomes |
|---|---|
| `#` to `######`, or `===` and `---` underlines | `Heading(level, ...)`; the id is the GitHub-style slug (`## Getting started` is `getting-started`, a repeat `getting-started-1`), so `[back](#getting-started)` links to it |
| `*em*`, `**strong**`, `` `code` ``, `~~struck~~` | italic `Em` and bold `Strong` spans, code in `Theme.MonospaceFont` (a plain span: the PDF 2.0 namespace has no `Code`), struck-through text |
| `[text](https://...)`, `<https://...>`, `www.example.com` | links; only absolute `http`, `https`, `mailto` and `ftp` targets and `#anchors` link, other targets (relative paths) stay text |
| `-`, `*`, `+` and `1.` lists | `List`, numbered from the first item's number; task items get a ☐ or ☑ label (□ or ■ when the font has no ballot box) whose `ActualText` is the state |
| fenced and indented code | a paragraph in `Theme.MonospaceFont`, whitespace kept, tabs to 4 columns |
| `>` block quotes | an indented group tagged `Div` (the PDF 2.0 namespace has no quotation grouping) |
| tables | `Table` with a header row and each column's alignment |
| `![alt](path)` | `Image(source, alt)` |
| `---`, `***` | `Rule()` |
| two trailing spaces or `\` at a line end | `LineBreak()` |

Markdown has no invalid input: every string converts, and what cannot be shown is a diagnostic. Raw HTML blocks and tags are dropped (`MarkdownHtmlIgnored`, once per document). Images are never fetched from the network: the resolver is asked first with the destination as written, then a PNG or JPEG under the base directory is read; a path that leaves the directory is refused. An image that does not resolve is its alternate text in italics (`MarkdownImageNotFound`); one with empty alternate text is a `Figure` without `Alt` (`FigureWithoutAlternateText`). Nesting deeper than 12 block quotes and lists is laid out at that depth. Footnotes, math, front matter and syntax highlighting are not supported.

## Accessible by default

- **Tagged.** The structure is `Document`, then a `Sect` for each section after the first, then each element's type: `H1` to `H6`, `P`, `L`/`LI`/`Lbl`/`LBody`, `Table`/`THead`/`TBody`/`TR`/`TH`/`TD`, `Figure` with `Alt` and `BBox`, `Caption`, `Link`, a `Div` per column. Headers, footers, backgrounds, watermarks, decorations, rules and decorative images and drawings are artifacts. `WithTagging(false)` writes untagged output.
- **Language and title.** `WithLanguage` writes the catalog's language; `.Language("fr-FR")` on an element or span writes it where it changes. `WithTitle` writes the title and shows it in the window. The builder never takes either from the machine.
- **Diagnostics, not surprises.** A missing language or title, a skipped heading level (`H1` then `H3`), alternate text that looks like a file name, a missing font face or a character no face encodes is a diagnostic on `PdfDocument.Diagnostics`, the one list that layout diagnostics land on too. In strict mode (`PdfDocument.Create(new PdfOptions().UseStrict(), doc => ...)`) the first one throws.

### Profiles

`WithPdfUAConformance(PdfUAConformance.PdfUA1)` and `WithPdfAConformance(PdfAConformance.PdfA2u)` (and the other levels) declare what the document is for:

| Precondition | No profile | With a profile |
|---|---|---|
| A language (`WithLanguage`) | diagnostic | error under PDF/UA |
| A title (`WithTitle`) | diagnostic | error under PDF/UA |
| Tagged output | allowed off | error under PDF/UA when off |
| No skipped heading level | diagnostic | error under PDF/UA-1 |
| Attached files | allowed | error under PDF/A-2 and PDF/A-4 (allowed at PDF/A-3 and PDF/A-4f) |
| PDF/UA and PDF/A on the same base version | n/a | error for PDF/UA-1 with PDF/A-4, or PDF/UA-2 with PDF/A-2 or PDF/A-3 |
| Appending to an untagged document | diagnostic | error under PDF/UA |

An unmet precondition under a profile throws `InvalidOperationException` at `Create`, naming every one. A profile also picks the structure namespace (PDF 1.7 for PDF/UA-1, PDF/A-2 and PDF/A-3; PDF 2.0 for PDF/UA-2 and PDF/A-4) and becomes the document's `DefaultSaveOptions`, so `pdf.Save(stream)` checks and identifies the file without asking twice. Options passed to `Save` explicitly win; a different conformance there is recorded as a `ConformanceOverridden` diagnostic. The save's own PDF/A and PDF/UA checks still run; the builder's are earlier and friendlier, not a replacement.

## Performance

- Builders are `ref struct` handles: adding an element allocates no builder.
- Styles resolve once per distinct look: 10,000 paragraphs in three looks resolve three styles.
- Fonts and images are embedded once per document per source.
- Closures in loops are the cost you control. Use the fast paths for bulk content: `c.Paragraph(string)`, and `t.Row(params ReadOnlySpan<string>)` for plain table rows.
- Layout is CPU-bound and synchronous; read inputs asynchronously before building, and save with `SaveAsync` at the I/O boundary.
- One build is single-threaded, but themes, styles, font families and image sources are immutable: a server builds many documents in parallel from one static theme.

`bench/Broadside.Benchmarks/DocumentBuilderBenchmarks.cs` measures a one-page document, a 100-page report, a 200-row table and 1,000 invoices (serially and in parallel), each against the same document built by hand with the flow engine.

## Escape hatches

Four levels, each one step lower:

```csharp
PdfDocument pdf = PdfDocument.Create(doc => doc
    .WithTitle("Escape hatches")
    .WithLanguage("en")
    .Section(s => s
        // 1. Per-page drawing after layout, as an artifact: crop marks, letterhead art, a page border.
        .Decorate((canvas, page) =>
        {
            canvas.SetStrokeColor(PdfColor.FromGray(0.8f));
            canvas.Rectangle(page.Margins.Left, page.Margins.Bottom, page.ContentWidth, page.ContentHeight);
            canvas.Stroke();
        })
        .Content(c =>
        {
            // 2. Any engine block, built by hand, with a font embedded in the document being built.
            PdfCanvasFont times = c.Document.EmbedFont(Standard14FontResolver.GetProgram(Standard14Font.TimesRoman));
            c.Add(new Paragraph("Built with the engine directly.", new ParagraphStyle(times, 11)));

            // 3. PdfCanvas inside the flow.
            c.Drawing(40.Mm, 40.Mm, "A red square.", (canvas, box) =>
            {
                canvas.SetFillColor(PdfColor.FromRgb(0.8f, 0.1f, 0.1f));
                canvas.Rectangle(0, 0, box.Width, box.Height);
                canvas.Fill();
            });
        })));

// 4. The result is a plain PdfDocument: every core API and the COS layer are available.
pdf.Pages[0].AddTextAnnotation(new PdfRectangle(500, 760, 520, 780), "Reviewed");
```

`Background(color)`, `Background(image)` and `Watermark(text)` on a section are shortcuts over the page template's own entries. `existing.AppendPages(doc => ...)` lays builder content out after the last page of an opened document, under its existing structure tree; save it with `new PdfSaveOptions().WithIncrementalUpdate(true)` to keep its bytes and signatures intact.

## Templates and mail merge

In Broadside the template is code. There is no visual designer, template file format, DOCX or HTML template engine, or data-binding expression language, and none is planned (see the [roadmap](roadmap.md#not-planned)). A template is a method that takes one data record and returns a document. A mail merge is a loop over the records. The code of this section is compiled and run in CI from [`samples/guides/MailMerge`](https://github.com/michaelstonis/Broadside/tree/main/samples/guides/MailMerge), which reads its customers from a CSV file.

<!-- snippet: samples/guides/MailMerge/Program.cs#code-template -->
```csharp
/// <summary>Templates are methods: a data record in, a document out.</summary>
internal static class Templates
{
    public static PdfDocument Invoice(Customer customer) => PdfDocument.Create(doc => doc
        .WithTitle($"Invoice {customer.Number}")
        .WithLanguage("en-US")
        .Content(c =>
        {
            c.Heading(1, $"Invoice {customer.Number}");
            c.Paragraph(customer.Name).Bold();
            c.Paragraph(customer.City);
            c.Table(t =>
            {
                t.Columns(ColumnWidth.Proportional(1), 30.Mm);
                t.Header(h =>
                {
                    h.Cell("Description");
                    h.Cell("Amount").AlignRight();
                });
                t.Row(r =>
                {
                    r.Cell($"{customer.Plan} plan, one year");
                    r.Cell("$" + customer.Amount.ToString("0.00", CultureInfo.InvariantCulture)).AlignRight();
                });
            }).SpaceBefore(6.Mm);
            if (customer.AutoPay)
            {
                c.Paragraph("Paid automatically; no action is needed.");
            }
        }));
}
```
<!-- endsnippet -->

Run the method per record. Append each document to one result, or save each to its own file:

<!-- snippet: samples/guides/MailMerge/Program.cs#code-merge -->
```csharp
// Run the template once per record. Each document is appended to the first and released at once, so the run holds two at a time.
using PdfDocument merged = Templates.Invoice(customers[0]);
foreach (Customer customer in customers.Skip(1))
{
    using PdfDocument invoice = Templates.Invoice(customer);
    merged.AppendPages(invoice);
}

merged.Save("invoices.pdf");
```
<!-- endsnippet -->

The other common template is a fillable PDF form, made in a form designer by someone who does not write code. `PdfFormMerge` in `Broadside.Forms` fills a fresh copy of the form for each record. A record maps fully qualified field names to values. `Merge` returns one document, flattened or not:

<!-- snippet: samples/guides/MailMerge/Program.cs#form-merge -->
```csharp
using PdfDocument template = PdfDocument.Open("renewal-form.pdf");

// Each record maps the form's field names to values: text, a choice's export value or text, a check box's export value or Off.
IEnumerable<IReadOnlyDictionary<string, string>> records = customers.Select(customer => new Dictionary<string, string>
{
    ["name"] = customer.Name,
    ["city"] = customer.City,
    ["plan"] = customer.Plan,
    ["autopay"] = customer.AutoPay ? "Yes" : "Off",
});

// Flattened, the merged file has no fields: each record's values are page content.
using PdfDocument merged = PdfFormMerge.Merge(template, records, new PdfFormMergeOptions().WithFlatten(true));
merged.Save("renewal-forms.pdf");
```
<!-- endsnippet -->

`Fill` yields one copy per record. It makes each copy only when the loop reaches it, so a run of 10,000 records holds one copy at a time:

<!-- snippet: samples/guides/MailMerge/Program.cs#form-fill -->
```csharp
using PdfDocument template = PdfDocument.Open("renewal-form.pdf");
IEnumerable<IReadOnlyDictionary<string, string>> records = customers.Select(customer => new Dictionary<string, string>
{
    ["name"] = customer.Name,
    ["plan"] = customer.Plan,
});

// Fill makes each copy as the loop reaches it; save and dispose it there, and a run of any size holds one copy at a time.
int index = 0;
foreach (PdfDocument copy in PdfFormMerge.Fill(template, records))
{
    using (copy)
    {
        copy.Save($"renewal-{customers[index++].Number}.pdf");
    }
}
```
<!-- endsnippet -->

- **Values.** A text field takes the text. A check box or radio button takes the export value of the widget to turn on, or `Off`. A combo or list box takes an option's export value or its displayed text. An empty value clears the field.
- **Errors.** A key that names no field, a choice that is not in the list, an export value no widget has, a signature field and a push button all throw `ArgumentException`. The message names the key and the record's 0-based index. A key with an empty value that names no field is ignored, so optional CSV columns are harmless.
- **Field names when merging.** One form cannot hold two fields with the same name and different values. So `Merge` renames the fields of record *n* to `name#n` unless the copies are flattened. With `WithRenameFields(false)` the first record keeps the template's names and the others get `_1`, `_2`, and so on.
- **The template** is only read. Each copy carries its pages, fields, outline, structure, title and language, and is filled on the template's engine, so the same font resolvers draw the appearances. Signature fields are left as they are.
- **In parallel.** Reads of a document may run at the same time, so workers can fill from one template while nothing changes it. Giving each worker its own template instance (`PdfDocument.Open` per worker) avoids sharing its caches.

## Testing your templates with Verify

A template is a function, so a test calls it with fixed data and a fixed clock, and snapshots what matters. Raw PDF bytes make poor snapshots; the structure tree and the text read well in a diff, and a hash of the bytes guards against any change:

```csharp
[Fact]
public Task The_invoice_matches_its_snapshot()
{
    var options = new PdfOptions().UseTimeProvider(new FixedTimeProvider(new DateTimeOffset(2026, 11, 14, 9, 30, 0, TimeSpan.Zero)));
    using PdfDocument pdf = Templates.CreateInvoice(options, TestData.Invoice, AcmeTheme.Instance);
    using var stream = new MemoryStream();
    pdf.Save(stream);
    using PdfDocument reopened = PdfDocument.Open(stream.ToArray());
    string text = string.Join("\n--- page ---\n", reopened.Pages.Select(page => page.ExtractText().PlainText));
    return Verify($"{StructureOf(reopened)}\n{text}\n{Convert.ToHexString(SHA256.HashData(stream.ToArray()))}");
}
```

`StructureOf` is a few lines that walk `reopened.StructureTree` and print each element's type, `Alt` and `Lang` indented by depth; `tests/Broadside.Layout.Tests/Builder/BuilderTestSupport.cs` has one to copy. The builder itself ships no Verify dependency.
