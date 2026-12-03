---
title: "Writing"
---

# Writing

This guide draws on pages with the canvas (paths, text, fonts, images, transparency) and lays out flowing content with the `Broadside.Layout` package (paragraphs, lists, tables, headers and footers). The code comes from the [`Writing`](https://github.com/michaelstonis/Broadside/tree/main/samples/guides/Writing) sample, which CI builds and runs on every change, and every file it writes is checked with `qpdf --check`.

For whole documents described as nested content (reports, invoices, forms), the [document builder](building-documents.md) sits on top of the same flow layout.

## Coordinates and versions

A page's coordinates are in points (1/72 inch), with the origin at the bottom-left corner of the page and y growing upward. `PdfDocument.Create()` starts with one empty US Letter page (612 x 792 points).

Every feature you write declares the PDF version it needs, and a save raises the file's version to the highest one used (recording a `VersionRaised` diagnostic), or refuses in strict mode. You never set the version by hand. The minimum versions of the features on this page:

| Feature | Minimum PDF version |
|---|---|
| Paths, text, the Standard 14 fonts | 1.0 |
| Images compressed with Flate | 1.2 |
| An embedded TrueType font (a Type 0 font with `ToUnicode`) | 1.2 |
| An embedded CFF or OpenType CFF font | 1.3 |
| Shadings (gradients) | 1.3 |
| Transparency: alpha, blend modes, soft masks, an image's alpha channel | 1.4 |
| Tagged content from flow layout | 1.4 (1.7 namespace) or 2.0 (2.0 namespace) |
| A portfolio (collection); its folders | 1.7; 2.0 |

A document from `PdfDocument.Create()` is PDF 2.0. When a recipient accepts only an older version (a print shop fixed on 1.4, an archive on 1.6), cap the version on save:

```csharp
document.Save("for-the-printer.pdf", new PdfSaveOptions().WithMaximumVersion(new PdfVersion(1, 4)));
```

The header is lowered to the cap, and the metadata takes the PDF 1.7 layout (the document information dictionary beside the XMP packet). The default classic cross-reference table is kept below 1.5. If anything in the save needs a later version, the save writes nothing and throws a `DiagnosticException` (`VersionCeilingExceeded`) in both lenient and strict mode. The exception names each feature, its minimum version and the option that avoids it. Nothing is downgraded for you: AES-256 encryption under a 1.6 cap is refused, not replaced by AES-128. Choose `PdfEncryptionAlgorithm.Aes128` yourself, or remove the feature. Transparency needs 1.4, so a 1.3 cap refuses it. PDF/A-2 and PDF/A-3 saves are capped at 1.7 already, and a lower cap wins. PDF/A-4, PDF/UA-2 and WTPDF need 2.0 and are refused under a lower cap. An incremental update cannot lower the version of a file already above the cap.

## Paths

A canvas writes the page's content stream. Paths are built with `MoveTo`, `LineTo`, `CurveTo` and `Rectangle`, then painted with `Stroke`, `Fill` or both. `SaveState` and `RestoreState` bracket changes to the graphics state, such as a transformation:

<!-- snippet: samples/guides/Writing/Program.cs#paths -->
```csharp
using PdfDocument document = PdfDocument.Create(); // one empty US Letter page, 612 x 792 points, origin at the bottom left
using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.SetStrokeColor(PdfColor.FromRgb(0.1f, 0.3f, 0.7f));
    canvas.SetLineWidth(4);
    canvas.SetLineJoin(LineJoin.Round);
    canvas.MoveTo(72, 600);
    canvas.LineTo(172, 700);
    canvas.LineTo(272, 600);
    canvas.CurveTo(300, 560, 340, 560, 372, 600);
    canvas.Stroke();

    canvas.SaveState();
    canvas.Translate(400, 600);
    canvas.Rotate(15);
    canvas.SetFillColor(PdfColor.FromHex("#E8A33D"));
    canvas.Rectangle(0, 0, 120, 80);
    canvas.Fill();
    canvas.RestoreState();
}

document.Save("paths.pdf");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §8.4 (graphics state), §8.5 (path construction and painting)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Text

Text is drawn inside `BeginText` and `EndText`. The 14 standard fonts need no font file: every reader has them. `GetStandard14Font` returns one for the document:

<!-- snippet: samples/guides/Writing/Program.cs#text -->
```csharp
using PdfDocument document = PdfDocument.Create();
PdfCanvasFont helvetica = document.GetStandard14Font(Standard14Font.Helvetica);
PdfCanvasFont bold = document.GetStandard14Font(Standard14Font.HelveticaBold);
using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.BeginText();
    canvas.SetFont(bold, 20);
    canvas.MoveText(72, 720);
    canvas.ShowText("Quarterly report");
    canvas.SetFont(helvetica, 11);
    canvas.SetTextLeading(14);
    canvas.MoveText(0, -28);
    canvas.ShowText("A line of text in a Standard 14 font, which every reader has.");
    canvas.ShowTextOnNextLine("The next line starts one leading below.");
    canvas.EndText();
}

document.Save("text.pdf");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §9.4 (text objects), §9.6 (simple fonts)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Fonts and subsetting

The Standard 14 fonts cover Latin text only. For anything else, embed a font program: `EmbedFont` takes TrueType, OpenType (TrueType or CFF outlines) and Type 1 programs and returns a font for the canvas. Text in an embedded font is written as glyph ids with a `ToUnicode` map, so any character the font has can be shown and extracted again. A save keeps only the glyphs the document shows:

<!-- snippet: samples/guides/Writing/Program.cs#fonts -->
```csharp
using PdfDocument document = PdfDocument.Create();
byte[] program = File.ReadAllBytes("LiberationSans-Regular.ttf");
PdfCanvasFont sans = document.EmbedFont(program); // TrueType, OpenType or Type 1; a save keeps only the glyphs shown
using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.BeginText();
    canvas.SetFont(sans, 14);
    canvas.MoveText(72, 720);
    canvas.ShowText("Embedded and subset: déjà vu, Ωμέγα, Ж", kerning: true);
    canvas.EndText();
}

document.Save("fonts.pdf");
```
<!-- endsnippet -->

A font whose license forbids embedding (its `OS/2` `fsType`) is refused with an `ArgumentException`. `EmbedFont(FontQuery)` embeds a font found by the document's font resolver instead of one you load.

Conformance: [ISO 32000-2 §9.7 (Type 0 fonts), §9.8 (font descriptors), §9.9 (embedded font programs), §9.10 (ToUnicode)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Emoji and color fonts

Emoji fonts keep their colors in tables a PDF font cannot carry: `COLR` and `CPAL` (vector layers and gradients, Noto Color Emoji, Segoe UI Emoji), `sbix` (PNG images, Apple Color Emoji) and `CBDT`/`CBLC` (PNG images, the bitmap build of Noto Color Emoji). `EmbedFont` translates them: each glyph that has color data is written once to a companion Type 3 font whose glyph procedure draws it, and the other glyphs stay in the subset Type 0 font. Showing text switches between the two inside a run without moving anything, and each glyph extracts as the characters it was shown for, a whole ZWJ sequence included:

<!-- snippet: samples/guides/Writing/Program.cs#color-fonts -->
```csharp
using PdfDocument document = PdfDocument.Create();
byte[] program = File.ReadAllBytes("NotoColorEmoji.ttf"); // COLR/CPAL, sbix or CBDT/CBLC color glyphs
PdfCanvasFont emoji = document.EmbedFont(program); // ColorGlyphs.Auto: glyphs with color data go to Type 3 fonts
using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.BeginText();
    canvas.SetFont(emoji, 32);
    canvas.MoveText(72, 700);
    canvas.ShowText(emoji.Shape("😀 👨‍👩‍👧", TextShaping.Default)); // shaping joins the ZWJ sequence into one glyph
    canvas.EndText();
}

document.Save("emoji.pdf");
```
<!-- endsnippet -->

`PdfCanvasFont.HasColorGlyphs` says whether a font draws color glyphs; `EmbedFont(program, ColorGlyphs.Monochrome)` embeds the outlines only. In flow layout, give the emoji font as a fallback (`FontFamily.FromPrograms(...).WithFallback(FontFamily.FromPrograms(emoji))`) and runs of emoji pick it up.

`COLR` version 0 layers are filled in palette 0's colors. Version 1 gradients become axial and radial shadings (stops with varying alpha through a soft mask) and composite modes become blend modes; a sweep gradient or a Porter-Duff mode is drawn as close as PDF allows and recorded as `ColorGlyphApproximated`. A bitmap glyph is its image from the strike for the font size (the largest at most four times the size). A malformed color table falls back to the outlines with a `ColorGlyphTableInvalid` warning, which strict mode throws; `SVG ` glyphs are not translated (`ColorGlyphTableUnsupported`). Type 3 fonts are allowed in PDF/A.

Conformance: [ISO 32000-2 §9.6.4 (Type 3 fonts), §9.10.3 (ToUnicode)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Embedding missing fonts

A PDF that names a font without embedding it looks different on every machine, and print shops, archives and e-filing portals often reject it. `EmbedFonts` embeds every non-embedded Type 1 and TrueType font as a subset of the program the document's font resolvers draw it with, without converting the document to PDF/A. Configure where the programs come from: `UseStandard14Fonts()` (package `Broadside.Fonts.Standard14`) for Helvetica, Times, Courier, Symbol and ZapfDingbats, `UseSystemFontResolver` for the machine's fonts, or `UseFontResolver` for your own.

<!-- snippet: samples/guides/Writing/Program.cs#embed-missing-fonts -->
```csharp
// text.pdf uses Helvetica without embedding it. The Standard 14 package supplies the program to embed.
using PdfDocument document = PdfDocument.Open("text.pdf", new PdfOptions().UseStandard14Fonts());
PdfFontEmbedding embedding = document.EmbedFonts();
foreach (string font in embedding.Embedded)
{
    Console.WriteLine($"Embedded {font}"); // Helvetica (TrueType subset of LiberationSans, 27 glyphs)
}

foreach (string font in embedding.NotEmbedded)
{
    Console.WriteLine($"Not embedded: {font}"); // the font name and the reason
}

document.Save("text-embedded.pdf", new PdfSaveOptions { RemoveUnreachableObjects = true });
```
<!-- endsnippet -->

Each font becomes a Type 0 font over the same character codes, with a `ToUnicode` map, so the text renders, extracts and keeps its positions as before. A font several pages share is converted once. `PdfFontEmbeddingOptions` limits the work to some pages (`WithPages(0..3)`) or leaves the Standard 14 fonts as they are (`WithStandard14(false)`). A font is left unembedded, and listed in `NotEmbedded` with the reason, when no resolver has a program for it, when the program is a Type 1 program, or when its `OS/2` `fsType` forbids embedding. In strict mode such a font throws a `FontNotEmbeddable` `DiagnosticException` and the document is left as it was. Fonts over a non-embedded CIDFont (Type 0) are not converted.

Conformance: [ISO 32000-2 §9.9.2 (font subsets)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Searchable scans with your own OCR

Broadside does not run OCR, but it puts the output of the engine you use under a scan, so the page can be searched, selected and copied while it looks the same. Read hOCR (what Tesseract writes) or ALTO (ABBYY, Tesseract, library digitization tools) into `OcrPage`s, or build them from any engine's word boxes, and add one to each page:

<!-- snippet: samples/guides/Writing/Program.cs#ocr -->
```csharp
using PdfDocument document = PdfDocument.Open("scan.pdf"); // one scanned image per page, no text
using FileStream hocr = File.OpenRead("scan.hocr");        // tesseract scan.png scan hocr (or OcrPage.FromAlto for ALTO)
IReadOnlyList<OcrPage> pages = OcrPage.FromHocr(hocr);
for (int index = 0; index < pages.Count; index++)
{
    // Invisible text over each word's box: search, selection and copy work, and the page looks the same.
    document.Pages[index].AddTextLayer(pages[index], new TextLayerOptions().WithMinConfidence(0.5));
}

document.Save("searchable.pdf");
```
<!-- endsnippet -->

Each word becomes invisible text (rendering mode 3) sized and stretched to its box, in a built-in glyphless font that covers every script in a few hundred bytes. OCR coordinates (pixels, top-left origin) map onto the crop box as the page is displayed, so a rotated page works; `WithTarget` maps them onto another area. `WithTagging(true)` makes each line a `P` element with its language. Words the reader cannot use are skipped and listed in `OcrPage.Diagnostics`. A page with a layer saves as PDF/A-2b and 2u.

Conformance: [ISO 32000-2 §9.3.6 (text rendering mode), §14.8.2.4 (invisible content)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Images

`CreateImageFromPng` and `CreateImageFromJpeg` make an image from a file's bytes; a PNG's alpha channel becomes a soft mask, and JPEG data is kept as it is. `CreateImage` takes raw samples with their layout. `DrawImage` places an image in a rectangle:

<!-- snippet: samples/guides/Writing/Program.cs#images -->
```csharp
using PdfDocument document = PdfDocument.Create();
PdfImage logo = document.CreateImageFromPng(File.ReadAllBytes("logo.png")); // CreateImageFromJpeg keeps JPEG data as it is

// Raw samples: a 2 x 2 grey checkerboard, Flate-compressed.
PdfImage checker = document.CreateImage(
    [0, 255, 255, 0],
    new PdfImageLayout(2, 2, PdfDeviceGrayColorSpace.Instance),
    PdfImageCompression.Flate);

using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.DrawImage(logo, 72, 620, 144, 144 * logo.Height / logo.Width); // x, y, width, height in points
    canvas.DrawImage(checker, 300, 620, 100, 100);
}

document.Save("images.pdf");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §8.9 (images), §11.6.5 (soft masks)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Images from scans (TIFF)

`CreateImagesFromTiff` makes one image per page of a TIFF file, and `CreateImageFromGif`, `CreateImageFromBmp` and `CreateImageFromWebP` read the other common formats; `CreateImagesFromGif` and `CreateImagesFromWebP` return every frame of an animation, each composited as a browser shows it. `CreateImages` takes any of JPEG, PNG, TIFF, GIF, BMP and WebP by its signature. `AppendImagePages` turns a file into pages in one call, each page the size of its image at the file's resolution (TIFF and BMP resolution, JPEG's JFIF density, PNG's `pHYs` chunk), with a TIFF `Orientation` applied by the page's matrix:

<!-- snippet: samples/guides/Writing/Program.cs#scans -->
```csharp
using PdfDocument document = PdfDocument.Create();

// One page per TIFF page, sized by its resolution; CCITT G4 and JPEG data are kept as they are.
document.AppendImagePages(File.ReadAllBytes("scans.tif"));

// Or make the images and place them yourself: CreateImages reads JPEG, PNG, TIFF, GIF, BMP and WebP.
IReadOnlyList<PdfImage> pages = document.CreateImagesFromTiff(File.ReadAllBytes("scans.tif"));
using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.DrawImage(pages[0], 72, 72, 200, 200 * pages[0].Height / pages[0].Width);
}

document.Save("scans.pdf");
```
<!-- endsnippet -->

Fax data (CCITT Group 3 and Group 4) is kept as it is, as `CCITTFaxDecode` data, when the page is one strip, so a bitonal scan stays as small as the TIFF; so is JPEG data (compression 7) in one strip. Other data (LZW, Deflate, PackBits, uncompressed, and CCITT or JPEG in several strips) is decoded and compressed again with Flate. An alpha channel becomes a soft mask, a palette an `Indexed` color space, an embedded ICC profile an `ICCBased` space. Malformed files are refused with an `ArgumentException` that says why; old-style JPEG (compression 6), BigTIFF and floating-point samples throw `NotSupportedException`. A repaired oddity, such as a wrong strip byte count, is recorded as an `ImageImportRepaired` diagnostic.

WebP files are decoded by a managed decoder, lossy (VP8) and lossless (VP8L) alike, with their alpha as a soft mask and an embedded ICC profile as an `ICCBased` space. Lossless pixels come out exactly; lossy ones match libwebp's `dwebp`. Every WebP becomes 8-bit RGB compressed with Flate, so a lossy WebP is larger in the PDF than in its file.

Conformance: [ISO 32000-2 §7.4.6 (CCITTFaxDecode), §8.9.5 (image dictionaries)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Gradients and transparency

Shadings paint gradients; `CreateAxialShading` and `CreateRadialShading` take color stops. `SetFillAlpha`, `SetStrokeAlpha` and `SetBlendMode` set transparency for what follows, and `SetSoftMask` applies a mask made with `CreateSoftMask`:

<!-- snippet: samples/guides/Writing/Program.cs#transparency -->
```csharp
using PdfDocument document = PdfDocument.Create();
using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    PdfShading gradient = document.CreateAxialShading(
        new PathPoint(72, 0),
        new PathPoint(540, 0),
        [new PdfGradientStop(0, PdfColor.FromRgb(0.1f, 0.3f, 0.7f)), new PdfGradientStop(1, PdfColor.FromRgb(0.9f, 0.6f, 0.2f))]);
    canvas.SaveState();
    canvas.Rectangle(72, 560, 468, 160);
    canvas.Clip();
    canvas.EndPath();
    canvas.PaintShading(gradient);
    canvas.RestoreState();

    canvas.SetFillAlpha(0.5);               // 50 % opaque
    canvas.SetBlendMode(BlendMode.Multiply);
    canvas.SetFillColor(PdfColor.FromRgb(0.8f, 0.1f, 0.1f));
    canvas.Rectangle(150, 600, 120, 160);
    canvas.Fill();
}

document.Save("transparency.pdf");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §8.7 (patterns and shadings), §11.6 (transparency)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## SVG

`CreateFormXObjectFromSvg` imports an SVG image as a form XObject, so logos, icons and charts stay vector: paths, shapes, gradients, patterns, clipping paths, masks, group opacity, blend modes, style sheets, text (real text, so it extracts) and embedded PNG, JPEG or SVG images. The form is the SVG's size at 0.75 point per CSS pixel (`SvgImportOptions.WithSize` picks another); scale it with `Transform` and paint it with `DrawForm`:

<!-- snippet: samples/guides/Writing/Program.cs#svg -->
```csharp
using PdfDocument document = PdfDocument.Create();
PdfFormXObject badge = document.CreateFormXObjectFromSvg(File.ReadAllBytes("badge.svg")); // 160 x 80 px is 120 x 60 points

using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
{
    canvas.SaveState();
    canvas.Transform(new Matrix(2, 0, 0, 2, 72, 600)); // twice its size, lower-left corner at (72, 600)
    canvas.DrawForm(badge);
    canvas.RestoreState();
}

foreach (Broadside.Diagnostics.Diagnostic diagnostic in document.Diagnostics)
{
    Console.WriteLine(diagnostic); // what the importer skipped or repaired, if anything
}

document.Save("svg.pdf");
```
<!-- endsnippet -->

The importer never reads anything outside the bytes it is given: a document type declaration is refused (so no entity is expanded), `data:` URLs are decoded in place, and any other image `href` goes to the resolver you pass with `SvgImportOptions.WithResourceResolver`, or is not drawn. Text uses the first `font-family` the document's font resolvers find, then `WithDefaultFont`, then Helvetica. Filters, `foreignObject`, animation, scripts and markers are outside the supported subset: each is skipped and recorded as an `SvgDiagnostics` code, and a document in strict mode throws instead.

Conformance: [ISO 32000-2 §8.10 (form XObjects), §11.6.5 (soft masks)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Flow layout

The `Broadside.Layout` package lays out blocks (paragraphs, lists, tables, images, drawings) across as many pages as they need. A `PageTemplate` gives the page size, the margins, and the headers and footers, where `{page}` and `{pages}` are filled in on each page. Header rows of a table repeat on every page the table reaches. With `Tagging` set, the output is tagged: headings, paragraphs, lists and tables get their structure, and headers and footers are artifacts.

<!-- snippet: samples/guides/Writing/Program.cs#flow -->
```csharp
using PdfDocument document = PdfDocument.Create();
document.Pages.RemoveAt(0); // flow layout adds the pages it needs

PdfCanvasFont regular = document.EmbedFont(File.ReadAllBytes("LiberationSans-Regular.ttf"));
PdfCanvasFont bold = document.EmbedFont(File.ReadAllBytes("LiberationSans-Bold.ttf"));
var body = new ParagraphStyle(regular, 10.5).WithSpaceAfter(6);
var heading = new ParagraphStyle(bold, 16).WithSpaceAfter(8);
var small = new TextStyle(regular, 8);

var template = new PageTemplate(PageSetup.A4)
{
    Header = new HeaderFooter(small) { Left = "Field report", Right = "Acme Instruments" },
    Footer = new HeaderFooter(small) { Center = "Page {page} of {pages}" },
};
var flow = new FlowDocument(template) { Tagging = FlowTagging.Default.WithLanguage("en-US").WithTitle("Field report") };

flow.Add(new Paragraph("Field report", heading) { StructureType = "H1" });
flow.Add(new Paragraph(
    "Paragraphs wrap to the page width and break across pages. Text runs can change the style mid-paragraph.",
    body.WithAlignment(TextAlignment.Justify)));

flow.Add(new ListBlock(new ListStyle(new TextStyle(regular, 10.5)).WithNumbering(ListNumbering.Decimal))
    .Add(new ListItem("Calibrate the sensors.", body))
    .Add(new ListItem("Record the readings.", body)));

var table = new Table(ColumnWidth.Proportional(2), ColumnWidth.Fixed(80), ColumnWidth.Fixed(80)) { HeaderRows = 1 }; // header rows repeat
table.AddRow(new TableCell("Region", body), new TableCell("Q3", body), new TableCell("Q4", body));
table.AddRow(new TableCell("North", body), new TableCell("120", body), new TableCell("135", body));
table.AddRow(new TableCell("South", body), new TableCell("98", body), new TableCell("104", body));
flow.Add(table);

FlowLayoutResult result = flow.Render(document);
document.Save("report.pdf");
Console.WriteLine($"Laid out {result.Pages.Count} page(s) with {result.Diagnostics.Count} diagnostic(s)");
```
<!-- endsnippet -->

Paragraphs also take a list of `TextRun`s for mixed styles and links, and `ParagraphStyle.WithDirection(TextDirection.RightToLeft)` sets the base direction of right-to-left text (`TextDirection.Auto` takes it from the first strong character); the Unicode bidirectional algorithm orders the runs of each line. `FlowLayoutResult.Diagnostics` lists anything layout could not do as asked, such as a character no font has.

Conformance: [ISO 32000-2 §14.7 (logical structure), §14.8 (tagged PDF)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md); for accessible output see [Accessibility and conformance](accessibility-and-conformance.md).

## Portfolios

A portfolio (a portable collection) packages related files, such as a claim form with its photos, and readers that support it show them as a list with columns, sorting and folders. `CreateCollection` makes the document a portfolio. `AddField` adds the columns: text, number and date fields hold values you set on each file with `SetCollectionValue`, and the file-property fields (`FileName`, `Description`, `ModificationDate`, `CreationDate`, `Size`, `CompressedSize`) show what the file specification already says. `SetSort` orders the list, and `SetInitialDocument` picks the file shown first. A reader without portfolio support shows the document's own pages, so draw a cover page that says what the portfolio holds:

<!-- snippet: samples/guides/Writing/Program.cs#portfolio -->
```csharp
using PdfDocument document = PdfDocument.Create();
using (PdfCanvas canvas = document.Pages[0].CreateCanvas()) // the cover page, for readers without portfolio support
{
    canvas.BeginText();
    canvas.SetFont(document.GetStandard14Font(Standard14Font.Helvetica), 14);
    canvas.MoveText(72, 720);
    canvas.ShowText("Claim 1042: open the attachments to see the files.");
    canvas.EndText();
}

PdfCollection portfolio = document.CreateCollection(PdfCollectionView.Details);
portfolio.AddField("from", "From", PdfCollectionFieldType.Text);
portfolio.AddField("received", "Received", PdfCollectionFieldType.Date);
portfolio.AddField("size", "Size", PdfCollectionFieldType.Size);
portfolio.SetSort(["received"], ascending: false);

PdfEmbeddedFileEntry photo = document.AddEmbeddedFile("roof.png", File.ReadAllBytes("logo.png"));
photo.SetCollectionValue("from", "Adjuster");
photo.SetCollectionValue("received", new DateTimeOffset(2024, 3, 1, 9, 30, 0, TimeSpan.Zero));

PdfCollectionFolder root = portfolio.CreateRootFolder("Claim 1042"); // folders make the file PDF 2.0
root.AddFolder("Photos").Add(photo);                                 // the key becomes "<1>roof.png"
document.Save("portfolio.pdf");
```
<!-- endsnippet -->

A value must match its field's type (a text value for a text field, and so on), or `SetCollectionValue` throws. `CreateRootFolder` and `AddFolder` build a folder tree, and `PdfCollectionFolder.Add` moves a file into a folder by giving its `EmbeddedFiles` key the folder's `<id>` prefix. Folder and file names follow the file-name rules: 1 to 255 characters, none of `/ \ : * " < > |`, no trailing full stop, and unique within a folder ignoring case.

Collections need PDF 1.7. Folders need PDF 2.0, so a portfolio with folders saves as a PDF 2.0 file; many readers other than Acrobat ignore folders and list every file flat. The navigator view is not written, because it needs a navigator (ISO 32000-2 §12.3.6), which Broadside only preserves.

Conformance: [ISO 32000-2 §12.3.5 (collections), §7.11.6 (collection items)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).
