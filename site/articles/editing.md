---
title: "Editing"
---

# Editing

This guide changes existing files: saving incrementally or in full, page operations, merging and splitting, forms, annotations, metadata, attachments and encryption. The code comes from the [`Editing`](https://github.com/michaelstonis/Broadside/tree/main/samples/guides/Editing) sample, which writes its own input files, then edits them. CI builds and runs it on every change, and checks every file it writes with `qpdf --check` (and the signed ones with poppler's `pdfsig`).

Edits go through the document model: a `PdfPage`, a form field or the document's properties are live views over the file's objects, so a change is a change to the file, written by the next save. Every feature declares the PDF version it needs, and a save raises the file's version to it, with a `VersionRaised` diagnostic.

| Feature | Minimum PDF version |
|---|---|
| Incremental update, page operations, text and link annotations | 1.0 |
| Interactive forms | 1.2 |
| Embedded files, most markup annotations (highlight, free text, stamp, ink) | 1.3 |
| XMP metadata stream | 1.4 |
| Cross-reference streams and object streams | 1.5 |
| AES-128 encryption | 1.6 |
| AES-256 encryption | 2.0 |
| Associated files (`AF`) | 2.0 |

## Incremental and full saves

A full save writes the whole file again. An incremental save appends only what changed after the original bytes, which stay exactly as they were. That is what keeps an existing signature valid: the signature covers the bytes of its revision, and an update after it adds a revision without touching them.

<!-- snippet: samples/guides/Editing/Program.cs#incremental -->
```csharp
byte[] original = File.ReadAllBytes("contract-signed.pdf");
using (PdfDocument document = PdfDocument.Open(original))
{
    document.Pages[0].AddTextAnnotation(new PdfRectangle(500, 720, 520, 740), "Reviewed, no changes needed.");
    document.Save("contract-reviewed.pdf", new PdfSaveOptions().WithIncrementalUpdate(true));
}

// The update is appended: every byte of the signed file is still there, unchanged, and the signature still verifies.
byte[] updated = File.ReadAllBytes("contract-reviewed.pdf");
bool untouched = updated.AsSpan(0, original.Length).SequenceEqual(original);
using PdfDocument reviewed = PdfDocument.Open(updated);
PdfSignatureValidation signature = reviewed.ValidateSignatures(new PdfSignatureValidationOptions().WithTrustAnchors(certificate))[0];
Console.WriteLine($"Original bytes untouched: {untouched}; signature: {signature.Status}; covers the whole file: {signature.CoversWholeFile}");
foreach (PdfModification modification in signature.Modifications)
{
    Console.WriteLine($"  changed after signing: {modification.Description} (permitted: {modification.IsPermitted})");
}
```
<!-- endsnippet -->

The sample checks both claims: the signed file is a byte-for-byte prefix of the updated one, and the signature validates as `Valid`, with the annotation listed as a permitted change made after signing. Saving a signed document in full would rewrite the signed bytes and break its signatures. After an incremental save the document reads from the file it wrote, so the next incremental save appends only what changes after it.

An incremental save keeps the document's encryption, so it is refused with a `NotSupportedException` when that encryption cannot be kept as it is. One case comes from damaged files: when the trailer's `Encrypt` entry (or the one an earlier revision's trailer supplies) is not an encryption dictionary, the document opens as not encrypted with an `EncryptDictionaryInvalid` error, and an update appended to it would repeat the damaged entry and could leave a file that no longer opens. Save such a document as a complete file instead; a full save drops the damaged entry.

An incremental save is also refused, with a `NotSupportedException`, when the file's cross-reference information is damaged and had to be rebuilt: rebuilt by scanning the whole file, or read through a `Prev` or `XRefStm` offset that points at no cross-reference section (the nearest section is read instead) or a `Prev` chain that loops. The update would point back at those damaged sections, and a reader of the updated file can repair them differently, reach stale or damaged entries, or fail to open it. Save a complete file instead: it is written from what the document read. Small repairs that leave the chain as the file states it do not stop an incremental save: a wrong `startxref` offset, a malformed table line, or an entry whose object sits a few bytes from its stated offset. The document's diagnostics show which repairs a file needed.

A full save can also reorganize the file: a cross-reference stream with object streams for smaller files, dropping unreachable objects, or linearizing for fast first-page display on the web (`WithLinearize(true)`):

<!-- snippet: samples/guides/Editing/Program.cs#full-save -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");
document.Properties.Title = "Contract";
PdfSaveOptions options = new PdfSaveOptions()
    .WithCrossReferenceLayout(PdfCrossReferenceLayout.StreamWithObjectStreams) // smaller files; needs PDF 1.5
    .WithRemoveUnreachableObjects(true);                                         // drop objects nothing refers to
document.Save("contract-compact.pdf", options);
```
<!-- endsnippet -->

Merged and generated documents often carry the same logo, font program or form XObject once per source page. `WithMergeDuplicateObjects(true)` writes each such object once: streams that are byte for byte identical (same filters, same `DecodeParms`, same data; `Length` aside), and identical arrays, fonts, font descriptors, encodings, graphics states, shadings and functions, with every reference to a duplicate written as a reference to the copy with the lowest object number. Merging repeats until nothing more merges, so two font dictionaries merge once their font programs have. Pages, annotations, the catalog and other objects whose identity matters are never merged, and the document itself does not change, only what is written. The save records one `DuplicateObjectsMerged` information diagnostic with the counts. It needs a full save: with `IncrementalUpdate`, `Save` throws an `InvalidOperationException`.

Merged and stamped documents also carry one subset of the same font per source document, each holding a few glyphs (`ABCDEF+Calibri`, `GHIJKL+Calibri`). `WithMergeFontSubsets(true)` writes each such set as one subset that holds the glyphs of all of them, and content streams do not change. Type 0 fonts over embedded TrueType (CIDFontType2) or CFF (CIDFontType0) programs with the same name after the subset tag, the same encoding and a ToUnicode CMap are joined by CID. Simple TrueType and Type 1 fonts are joined by character code: the merged font selects the same glyph for every code (a TrueType font through its program's `cmap`, a Type 1 font through a `Differences` encoding and a CFF program; a Type 1 program is converted to CFF, which drops its hints) and gets a ToUnicode CMap with each code's text. Fonts merge only when every CID or code two of them show has the same glyph, width and text in both: subsets whose codes collide stay separate. A font left alone although another shares its name (a Type 3, multiple master or non-embedded font, an embedded CMap, shared objects, incompatible programs or a conflict) is named in a `FontSubsetNotMerged` information diagnostic with the reason, and a save that merged anything records one `FontSubsetsMerged` diagnostic. Combined with `WithMergeDuplicateObjects(true)`, subsets merge first. It needs a full save as well.

Conformance: [ISO 32000-2 §7.5 (file structure, incremental updates §7.5.6, cross-reference streams §7.5.8)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Reducing file size

Scanned and photo-heavy files are often many times larger than a screen or an email needs, because their images are stored at 300 to 600 dpi, or as losslessly compressed photographs. `PdfSaveOptions.WithImageOptimization` caps image resolution and re-encodes photographs as JPEG during a full save, without touching anything else. `PlanImageOptimization` is the dry run: it reports what the save would do and changes nothing.

<!-- snippet: samples/guides/Editing/Program.cs#reduce-size -->
```csharp
using PdfDocument document = PdfDocument.Open("brochure.pdf");

// A dry run first: where each image is painted largest, and what the save would do to it.
var optimization = new PdfImageOptimization()
    .WithMaxResolution(150)        // at most 150 pixels per inch where the image is painted largest
    .WithJpegQuality(80)           // re-encode photographs as JPEG at quality 80
    .WithRecompressLossless();     // also images stored losslessly (Flate)
foreach (PdfImageOptimizationResult image in document.PlanImageOptimization(optimization))
{
    Console.WriteLine($"{image.Image.Width} x {image.Image.Height} at {image.EffectiveResolution:F0} dpi: {image.Actions} to {image.TargetWidth} x {image.TargetHeight}");
}

document.Save("brochure-small.pdf", new PdfSaveOptions().WithImageOptimization(optimization));
```
<!-- endsnippet -->

How it decides:

- **Effective resolution.** The pass walks every page's content (hidden content, image masks, artifacts, forms and tiling pattern cells included) and every annotation appearance, and takes each image's largest placement. Its pixels divided by the inches of that placement give its effective resolution. An image that is painted nowhere is left alone.
- **Resampling.** An image above `MaxResolution` times `ResampleThreshold` (1.5 by default, so a 200 dpi image under a 150 dpi cap is kept) is box-filtered down to `MaxResolution`, keeping its aspect ratio. Its soft or explicit mask is resampled by the same factor. 1-bit images and image masks use `MaxBitonalResolution` instead and stay 1-bit.
- **Re-encoding.** With `JpegQuality`, 8-bit Gray, RGB and CMYK images that are already JPEG are re-encoded at that quality; images stored losslessly become JPEG only with `RecompressLossless`. Everything else that is resampled is written with Flate and PNG predictors.
- **Never larger.** A new encoding replaces the old one only when it is smaller.
- **In place.** The image keeps its object number and its colour space, so every page that shows it gets the smaller version, and a PDF/A save stays conformant.

Indexed images, images with a colour key mask or a `Matte`, JPEG 2000 images and inline images are kept as they are; the plan says why for each one. An image that cannot be decoded is kept, with an `ImageOptimizationSkipped` information diagnostic. The option needs a full save: with `IncrementalUpdate`, `Save` throws an `InvalidOperationException`, because the images of earlier, possibly signed, revisions must stay as they were.

Conformance: [ISO 32000-2 §8.9.5.3 (reduction), §7.4.4 (Flate with predictors), §7.4.8 (DCTDecode)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Pages

`Pages` inserts, moves and removes pages, and a page's `Rotation` turns it in quarter turns:

<!-- snippet: samples/guides/Editing/Program.cs#pages -->
```csharp
using PdfDocument document = PdfDocument.Open("chapter1.pdf");
document.Pages.Insert(0, new PdfRectangle(0, 0, 612, 792));                 // a new, empty first page
document.Pages.Move(2, 1);                                                  // swap the two chapter pages
document.Pages[2].Rotation = 90;                                            // turn the last page a quarter clockwise
document.Pages.RemoveAt(0);                                                 // and remove the cover again
document.Save("chapter1-edited.pdf");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §7.7.3 (page tree)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Merging and splitting

`PdfDocument.Merge` makes one document from several, with their outlines, named destinations, form fields and page labels; names that collide are renamed. `Split` and `ExtractPages` make new documents from page ranges.

<!-- snippet: samples/guides/Editing/Program.cs#merge-split -->
```csharp
using PdfDocument first = PdfDocument.Open("chapter1.pdf");
using PdfDocument second = PdfDocument.Open("chapter2.pdf");
using (PdfDocument book = PdfDocument.Merge(first, second)) // pages, fonts, links, outlines and form fields are copied
{
    book.Save("book.pdf");
}

using PdfDocument whole = PdfDocument.Open("book.pdf");
IReadOnlyList<PdfDocument> parts = whole.Split(0..1, 1..4); // one new document per range
for (int i = 0; i < parts.Count; i++)
{
    using PdfDocument part = parts[i];
    part.Save($"book-part{i + 1}.pdf");
}

using PdfDocument lastPage = whole.ExtractPages(^1..);    // a single range
lastPage.Save("book-last-page.pdf");
```
<!-- endsnippet -->

`AppendPages` adds the pages of another document (or a range of them) to an existing one.

## Drawing a page onto another page

`CreateFormXObject(page)` makes a page, of the same document or another one, into a form XObject that a canvas draws with `DrawForm`, scaled and placed: a letterhead under every page, a 2-up handout, a cover template. The form shows the page's crop box as a viewer shows it (rotated, `UserUnit` applied) with its lower-left corner at the origin, so one `Transform` places it. Making the same page into a form again returns the same form, and pages of one source that share fonts copy them once.

<!-- snippet: samples/guides/Editing/Program.cs#page-as-form -->
```csharp
using PdfDocument letterhead = PdfDocument.Open("chapter1.pdf");
using PdfDocument handout = PdfDocument.Create();
PdfPage sheet = handout.Pages[0];
using (PdfCanvas canvas = sheet.CreateCanvas())
{
    for (int i = 0; i < 2; i++)
    {
        // The page as a form XObject: its crop box, rotated as a viewer shows it, lower-left corner at the origin.
        PdfFormXObject form = handout.CreateFormXObject(letterhead.Pages[i]);
        canvas.SaveState();
        canvas.Transform(new Matrix(0.5, 0, 0, 0.5, 153, 396 - (i * 396)));  // half size, one above the other
        canvas.DrawForm(form);
        canvas.RestoreState();
    }
}

handout.Save("chapter1-2-up.pdf");
```
<!-- endsnippet -->

`PdfPageFormOptions` chooses another box (`WithBoundary`), leaves the rotation out (`WithRotation(false)`), draws the page's printable annotations into the form (`WithAnnotations()`), or keeps its ties to the structure tree (`WithStructure()`). A page of the same document shares its resources with the form; the form's content is a snapshot of the page when it was made.

Conformance: [ISO 32000-2 §8.10.1 (form XObjects)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Reshaping pages

`CreateNUp`, `CreateBooklet` and `CreateTiles` impose pages into a new document: several pages per sheet, a saddle-stitched booklet, or one large page split across several sheets. Each source page is drawn as a form XObject (see above), uniformly scaled into its cell, centered, and turned a quarter when its orientation differs from the cell's. `Resize`, `ScaleContent` and `AddMargins` change a page in place: its content is wrapped in one transformation, its boxes are set, and its annotations move and scale with the content, so a highlight still covers its words.

<!-- snippet: samples/guides/Editing/Program.cs#reshape -->
```csharp
using PdfDocument book = PdfDocument.Open("book.pdf");
using (PdfDocument handout = book.CreateNUp(2, 2, new PdfImpositionOptions().WithMargin(18).WithGutter(12)))
{
    handout.Save("book-4-up.pdf");                              // four pages per sheet, in reading order
}

using (PdfDocument booklet = book.CreateBooklet())
{
    booklet.Save("book-booklet.pdf");                           // print double-sided, fold, staple
}

foreach (PdfPage page in book.Pages)
{
    page.Resize(595, 842);                                      // Letter to A4, content scaled to fit
    page.AddMargins(36, 0, 0, 0);                               // a binding margin; annotations move along
}

book.Save("book-a4.pdf");
```
<!-- endsnippet -->

`PdfImpositionOptions` sets the sheet size (by default derived from the first page: landscape for more columns than rows), the margin at the sheet's edges, the gutter between cells, the order the cells fill (`LeftToRightThenDown`, `RightToLeftThenDown`, `TopToBottomThenRight`), thin frames around the cells, the overlap tiles share, the page box placed, and whether printable annotations are drawn in (the default). A booklet pads the pages to a multiple of four and pairs them for folding: the first sheet's front holds the last and first pages, its back the second and the second-to-last; a document whose viewer preferences read right to left gets the pairs swapped. The imposed documents carry no links, form fields, outline or structure tree: only their appearances, drawn in.

`Resize` takes the new size as the page is displayed and fits the content (`Fit`), covers the page with it (`Fill`), stretches it (`Stretch`) or leaves it unscaled and centered (`None`, which crops a smaller size). `ScaleContent` scales the content about the page's center and keeps the page's size; `AddMargins` grows the page without scaling. Annotations with the `NoZoom` flag, and notes, keep their size and move with their upper-left corner.

## Stamps, watermarks and page numbers

`Stamp` draws text, an image, a form or another page on existing pages: a watermark, a logo, a letterhead. `AddHeaderFooter` adds up to three texts at the top and three at the bottom. Texts may hold `{page}`, `{pages}` and `{label}` (the page label, or the number when the document has none). Each stamp is marked as an artifact, so text extraction and screen readers skip it, and it is placed in the page's box as the page is viewed, so a rotated page gets an upright stamp.

<!-- snippet: samples/guides/Editing/Program.cs#stamps -->
```csharp
using PdfDocument document = PdfDocument.Open("book.pdf");
PdfCanvasFont bold = document.GetStandard14Font(Standard14Font.HelveticaBold);
document.Stamp(PdfStamp.FromText("CONFIDENTIAL", bold, 60)       // centered as the page is viewed
    .WithRotation(45)
    .WithOpacity(0.25)
    .WithTextColor(PdfColor.FromRgb(0.8f, 0, 0)));
document.Stamp(PdfStamp.FromPage(document.Pages[0])               // the cover, small, in the corner of the others
    .WithScale(0.2)
    .WithHorizontalAlignment(PdfStampAlignment.End)
    .WithVerticalAlignment(PdfStampAlignment.Start), 1..);
document.AddHeaderFooter(new PdfHeaderFooter(document.GetStandard14Font(Standard14Font.Helvetica), 9)
{
    HeaderLeft = "Acme Corporation",
    FooterCenter = "Page {page} of {pages}",
});
document.Save("book-stamped.pdf");
```
<!-- endsnippet -->

A stamp draws over the page's content by default. `WithLayer(PdfStampLayer.Background)` puts it under the content instead, but a page that paints an opaque white background hides it; use the foreground with an opacity below 1 for such pages. `WithFitToPage()` scales the stamp to the box, `WithOptionalContentGroup` lets a viewer hide it, and one image, form or font serves every page it is drawn on. In a PDF 2.0 document, a header or footer that shows the page number is marked with the `PageNum` artifact subtype.

### Bates numbers

`AddBatesNumbers` stamps each page with a sequential identifier, such as `ACME000123`, for a legal production. The `PdfBatesNumbering` counter outlives one document: each call numbers the pages it is given and advances `NextNumber`, and returns the first and last number it used for the production log. Numbers go at the bottom right as the page is viewed, 18 points from the edges, by default. Each one is a pagination artifact with the PDF 2.0 `Bates` subtype, or `Footer` in an older document, so numbering never raises the version. A number that needs more digits than `Digits` throws before any page changes.

<!-- snippet: samples/guides/Editing/Program.cs#bates -->
```csharp
var log = new List<string>();
PdfBatesNumbering? bates = null;
foreach (string path in (string[])["chapter1.pdf", "chapter2.pdf", "contract.pdf"])
{
    using PdfDocument document = PdfDocument.Open(path);
    // A Standard 14 font serves every document; set Font per document for an embedded one.
    bates ??= new PdfBatesNumbering(document.GetStandard14Font(Standard14Font.Courier), 9).WithPrefix("ACME").WithDigits(6);
    PdfBatesRange range = document.AddBatesNumbers(bates);        // bates.NextNumber advances past these pages
    document.Save(Path.ChangeExtension(path, ".bates.pdf"));
    log.Add($"{path}: {range.First} to {range.Last}");
}
```
<!-- endsnippet -->

`PdfBatesNumbering` is not thread-safe. To number documents in parallel, give each one its own numbering whose `NextNumber` comes from the page counts of the documents before it:

<!-- snippet: samples/guides/Editing/Program.cs#bates-parallel -->
```csharp
// In parallel, each document gets its own numbering, starting where the page counts before it end.
string[] files = ["chapter1.pdf", "chapter2.pdf", "contract.pdf"];
long[] starts = new long[files.Length];
long next = 1;
for (int i = 0; i < files.Length; i++)
{
    starts[i] = next;
    using PdfDocument counted = PdfDocument.Open(files[i]);
    next += counted.Pages.Count;
}

Parallel.For(0, files.Length, i =>
{
    using PdfDocument document = PdfDocument.Open(files[i]);
    var numbering = new PdfBatesNumbering(document.GetStandard14Font(Standard14Font.Courier), 9)
        .WithPrefix("ACME")
        .WithNextNumber(starts[i]);
    document.AddBatesNumbers(numbering);
    document.Save(Path.ChangeExtension(files[i], ".bates-parallel.pdf"));
});
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §14.8.2.2 (artifacts)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Forms

Fields are found by their fully qualified names. Setting a value regenerates the field's appearance, so the value shows in every reader; `WriteAppearances` does it again for a field you changed through its dictionary. `Flatten` draws every field's appearance into its page and removes the form, for a file that can no longer be filled in; `new PdfFlattenOptions().WithAnnotations(true)` flattens the other annotations too:

<!-- snippet: samples/guides/Editing/Program.cs#forms -->
```csharp
using PdfDocument document = PdfDocument.Open("application.pdf");
PdfAcroForm form = document.AcroForm!;
((PdfTextField)form.FindField("name")!).SetValue("Ada Lovelace"); // regenerates the field's appearance
((PdfCheckBoxField)form.FindField("agree")!).SetChecked(true);
document.Save("application-filled.pdf");

document.Flatten(); // draws every field's appearance into its page and removes the form
document.Save("application-flattened.pdf");
```
<!-- endsnippet -->

`CreateAcroForm` and its `Add*` methods add text fields, check boxes, radio buttons, combo and list boxes, push buttons and signature fields. Forms that carry XFA are read and preserved, not rendered. For a hybrid form (AcroForm plus XFA), fill the AcroForm fields and then copy the values into the XFA data, so viewers that prefer XFA show the same values; the XFA layout is never touched:

```csharp
((PdfTextField)form.FindField("form1[0].name[0]")!).SetValue("Grace");
int copied = form.SynchronizeXfaData();          // fields bound by name or a simple dataRef path
form.Xfa?.Data?.SetValue("form1.notes", "Final"); // or set a data value by path
// form.Xfa?.RemoveFromDocument();               // or drop XFA so every viewer uses the AcroForm
```

Field values move in and out of a form as FDF (ISO 32000-2 §12.7.8) or XFDF (the XML format of ISO 19444-1), for pre-filling a form from a server, collecting submissions or archiving the data apart from the file. `SaveFormData` writes every field value, XFDF by default; `ImportFormData` matches each entry by its fully qualified name, sets it through the same setters as above, so appearances are regenerated, and reports the names it found no field for. A value of the wrong type for its field, or an option the field does not have, is skipped with a diagnostic in the result, or throws in strict mode:

<!-- snippet: samples/guides/Editing/Program.cs#form-data -->
```csharp
using (PdfDocument filled = PdfDocument.Open("application-filled.pdf"))
using (FileStream xfdf = File.Create("application.xfdf"))
{
    filled.SaveFormData(xfdf); // XFDF by default; WithFormat(PdfFormDataFormat.Fdf) writes FDF
}

using PdfDocument blank = PdfDocument.Open("application.pdf");
using (FileStream xfdf = File.OpenRead("application.xfdf"))
{
    PdfFormDataImport import = blank.ImportFormData(xfdf); // the format is sniffed; values regenerate appearances
    Console.WriteLine($"{import.FieldsSet.Count} fields set, {import.FieldsNotFound.Count} names not in this form");
}

blank.Save("application-imported.pdf");
```
<!-- endsnippet -->

FDF template pages and scripts are kept in the file but not applied, and an encrypted FDF file is refused.

### Form scripts

Viewers such as Acrobat run small scripts attached to form fields: a keystroke filter and a display format, a validation, and a calculation from other fields. Without them, a generated invoice shows `1234.5` instead of `$1,234.50`, and its total never updates. `CreateJavaScriptAction` writes a script as an action, and `SetAction` attaches it to a trigger of a field, a widget, a page or the document. `PdfFieldScripts` builds the `AF*` calls of the Acrobat JavaScript API that most forms need. A calculated field also goes into the form's calculation order, and `SetDocumentScript` adds a script the viewer runs when it opens the file:

<!-- snippet: samples/guides/Editing/Program.cs#form-scripts -->
```csharp
using PdfDocument document = PdfDocument.Create();
PdfPage page = document.Pages[0];
PdfAcroForm form = document.CreateAcroForm();
PdfTextField price = form.AddTextField("price", page, new PdfRectangle(72, 700, 222, 720));
PdfTextField tax = form.AddTextField("tax", page, new PdfRectangle(72, 670, 222, 690));
PdfTextField total = form.AddTextField("total", page, new PdfRectangle(72, 640, 222, 660));

(string keystroke, string format) = PdfFieldScripts.Number(2, currency: "$"); // shows 1234.5 as $1,234.50
foreach (PdfTextField field in (PdfTextField[])[price, tax, total])
{
    field.SetAction(PdfFieldTrigger.Keystroke, document.CreateJavaScriptAction(keystroke));
    field.SetAction(PdfFieldTrigger.Format, document.CreateJavaScriptAction(format));
}

price.SetAction(PdfFieldTrigger.Validate, document.CreateJavaScriptAction(PdfFieldScripts.RangeValidate(0, 10_000)));
total.SetAction(PdfFieldTrigger.Calculate, document.CreateJavaScriptAction(PdfFieldScripts.Sum("price", "tax")));
form.SetCalculationOrder([total]); // CO: the order viewers recalculate in
document.SetDocumentScript("init", "var currency = \"USD\";"); // the name dictionary's JavaScript tree
document.Save("invoice-scripted.pdf");
```
<!-- endsnippet -->

Broadside writes these scripts but never runs them. It has no script engine, does not check a script's syntax, and its viewers report a JavaScript action through `ActionRequested` without running it. The `AF*` functions are a convention of the viewers that run form scripts, not part of ISO 32000. Field actions need PDF 1.3, document triggers PDF 1.4, and a save raises the version to match. `Sanitize` and a PDF/A-2 or PDF/A-3 conversion remove every script written this way.

### Recalculating a filled form

A form filled on a server keeps stale totals and unformatted values until a viewer runs its scripts. `form.Recalculate()` brings them up to date without running JavaScript: it recognizes a closed list of the `AF*` calls and computes them in C#, culture-invariant. This is pattern matching of fixed calls, not a script engine. It walks the calculation order (`CO`) once, stores each result through `SetValue`, and writes every formatted field's appearance from its display string while `V` keeps the raw value; `PdfTextField.FormattedValue` returns the same display string. The result lists the fields `Calculated`, `Formatted` and `Unrecognized`.

A script is recognized only when it is exactly one call, with literal arguments and an optional semicolon, to:

- `AFSimple_Calculate` with `SUM`, `PRD`, `AVG`, `MIN` or `MAX`, over the named fields (a non-terminal name counts every field under it; an empty or non-numeric value counts as 0);
- `AFNumber_Format` (decimals, the five separator styles, the four negative styles, a currency symbol before or after), and `AFNumber_Keystroke` only to read a field's value by its separators and currency;
- `AFPercent_Format`;
- `AFDate_FormatEx`, in Acrobat's date letters (`mm/dd/yyyy`, `mmmm d, yyyy`, `h:MM tt`), with English month and day names;
- `AFSpecial_Format` 0 to 3: zip code, zip+4, phone number, social security number.

Anything else (a comment, a second statement, an `event.value` assignment, another function) is left alone and recorded as a `FormScriptNotRecognized` information diagnostic with the field's name and the start of the script. A calculation that names a missing field warns with `FormScriptOperandMissing` and counts it as 0. Keystroke and validate scripts are not evaluated, and the red text of the negative number styles is not applied. The viewers' `FormFilling.RecalculatesOnCommit` runs `Recalculate` after each committed edit, so totals update as the user types.

Conformance: [ISO 32000-2 §12.7 (forms)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Annotations

Each page has `Add*Annotation` methods for the standard types: text notes, free text, lines, squares and circles, polygons, ink, text markup (highlight, underline, squiggly, strike-out), carets, file attachments, stamps and links. Each draws its normal appearance stream, so readers that do not generate appearances show it the same way:

<!-- snippet: samples/guides/Editing/Program.cs#annotations -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");
PdfPage page = document.Pages[0];
var yellow = new PdfDeviceColor(1, 1, 0);

page.AddHighlightAnnotation(
    [new PdfQuadrilateral(new PathPoint(72, 718), new PathPoint(300, 718), new PathPoint(72, 734), new PathPoint(300, 734))],
    new PdfAnnotationOptions().WithColor(yellow).WithTitle("Reviewer").WithContents("Check this clause."));
page.AddFreeTextAnnotation(new PdfRectangle(72, 600, 300, 640), "Approved by legal", new PdfAnnotationOptions().WithFontSize(12));
page.AddLinkAnnotation(new PdfRectangle(72, 560, 200, 580), new Uri("https://example.com/terms"));
document.Save("contract-annotated.pdf");
```
<!-- endsnippet -->

`PdfPage.Annotations` lists a page's annotations, and `RemoveAnnotation` removes one.

A caret (`AddCaretAnnotation`, PDF 1.5) marks an insertion point, with a pilcrow for `PdfCaretSymbol.Paragraph`. A file attachment (`AddFileAttachmentAnnotation`) pins a file from `CreateEmbeddedFile` to the page as a `PushPin`, `Graph`, `Paperclip` or `Tag` icon; a file specification of another document is copied, and the annotation's `Contents` defaults to the file's description, then its name. A stamp (`AddStampAnnotation`) shows its icon name in a frame. `AddImageStampAnnotation` fits an image (a signature, a scanned seal) into its rectangle, and `AddFormStampAnnotation` takes a form XObject you drew in any coordinate system, which the appearance algorithm maps onto the rectangle. On a PDF 2.0 document an image stamp is marked `IT /StampImage`.

Markup annotations travel the same way, as XFDF (how viewers exchange review comments) or FDF: `WithAnnotations()` adds them to `SaveFormData`, with replies and pop-ups kept together. On import an annotation whose name (`NM`) is already on its page replaces that one in place, so syncing comments twice does not duplicate them; the others are added, and those without an appearance get one:

<!-- snippet: samples/guides/Editing/Program.cs#annotation-data -->
```csharp
using (PdfDocument reviewed = PdfDocument.Open("contract-annotated.pdf"))
using (FileStream comments = File.Create("contract-comments.xfdf"))
{
    reviewed.SaveFormData(comments, new PdfFormDataOptions().WithFields(false).WithAnnotations());
}

using PdfDocument copy = PdfDocument.Open("contract.pdf");
using (FileStream comments = File.OpenRead("contract-comments.xfdf"))
{
    // An annotation whose name (NM) is already on its page replaces that one; the others are added.
    copy.ImportFormData(comments, new PdfFormDataOptions().WithFields(false).WithAnnotations());
}

copy.Save("contract-with-comments.pdf");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §12.5 (annotations)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Redacting content

Redaction removes content so that it can no longer be recovered; a box drawn over text is not enough. It takes two steps, as
ISO 32000-2 §12.5.6.23 describes: `AddRedactAnnotation` marks areas with Redact annotations a reviewer can see and change, and
`PdfDocument.Redact` applies every mark and removes it. `PdfPage.Redact` applies areas directly, without annotations:

<!-- snippet: samples/guides/Editing/Program.cs#redaction -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");
PdfPage page = document.Pages[0];

// Mark the area for review, then apply every mark: the glyphs under it leave the content and a black box takes their place.
page.AddRedactAnnotation(new PdfRectangle(70, 712, 190, 736), new PdfRedactionOptions().WithOverlayText("WITHHELD"));
PdfRedactionResult result = document.Redact();

// A full save with the result's options: an incremental update would keep the original content in the file.
document.Save("contract-redacted.pdf", result.CreateSaveOptions());
```
<!-- endsnippet -->

Applying a redaction removes the glyphs under each area from their text-showing operators (the glyphs around them keep their
positions), the images and the subpaths under it (a filled or stroked rectangle is cut exactly), and the replacement text
(`ActualText`, `Alt`) of what was removed. An image that an area covers only in part keeps its other pixels: the covered ones, and
the same pixels of its soft mask or mask, are set to the area's fill (white when there is none) and the image is written again, as
a JPEG when it was one (`PdfRedactionImageMode.RemoveImage` removes such an image whole instead). A form XObject painted over an
area is copied and the copy rewritten, so other pages that show it keep it. Annotations under an area are removed, form fields
under it lose their value, and the page's thumbnail goes. The overlay (the fill, the `RO` form or the overlay text) is then drawn
as a pagination artifact. Whatever cannot be cut exactly, such as a curve, or an image that cannot be decoded and written back, is
removed whole, and a `RedactionDiagnostics` code says so; in strict mode that throws and the document is left as it was.

### Search and redact

Most redaction starts from content, not coordinates. `PdfDocument.Redact(TextQuery)` finds every match of a literal or regular
expression query (see [Extracting text](extracting-text.md)) and removes it at once; `AddRedactAnnotations` marks each match with a
Redact annotation for review instead, one quadrilateral per line, and `PdfDocument.Redact()` applies them later. `TextPatterns`
holds presets for email addresses, phone numbers, US Social Security numbers, card numbers (Luhn-checked), IBANs (mod 97
checked), IPv4 addresses and URLs; several queries share one extraction per page, and overlapping matches merge:

<!-- snippet: samples/guides/Editing/Program.cs#search-redaction -->
```csharp
// Review first: one Redact annotation per match, a quadrilateral per line; nothing is removed until document.Redact().
using PdfDocument review = PdfDocument.Open("contract.pdf");
IReadOnlyList<PdfRedactAnnotation> marks = review.AddRedactAnnotations(new TextQuery("parties"));

// Or apply at once: the presets and the literal share one extraction per page, and exactly the matched glyphs go.
using PdfDocument document = PdfDocument.Open("contract.pdf");
PdfRedactionResult result = document.Redact(
    [TextPatterns.EmailAddress, TextPatterns.CreditCardNumber, new TextQuery("parties")],
    new PdfRedactionOptions().WithOverlayText("WITHHELD"));
document.Save("contract-search-redacted.pdf", result.CreateSaveOptions());
```
<!-- endsnippet -->

Applying a match removes exactly the glyphs it names, found again by character code and position, not everything under its box: a
neighbor that overlaps it through tight kerning or italics stays. A match inside `ActualText` takes every glyph of the replaced
sequence. The search includes hidden content and artifacts, so an invisible OCR layer (rendering mode 3) is removed with the image
it lies over; `PdfRedactionOptions.WithTextExtractionOptions` narrows it. Unless `WithGlyphsOnly()` is set, the images, paths and
annotations under the match quads go too, so text drawn into an image under a match is removed as well. A match whose glyphs cannot
be found again is removed by area instead and recorded as `RedactionMatchNotLocated`. `PdfPage.Redact(IReadOnlyList<TextMatch>)`
applies matches you found yourself with `FindText`.

The presets are starting points: they find the common written forms and will miss some values and match a few that are not
personal data. Review their matches on documents you do not know. `AddRedactAnnotations` writes the matched text into the
annotation's `Contents` only when overlay text is set, so the value being redacted is not copied into the file by default.

> **Never save a redacted document as an incremental update.** An incremental update appends to the original bytes, which still
> hold everything the redaction removed. Save with `PdfRedactionResult.CreateSaveOptions()`: a full rewrite that drops the objects
> the redaction left unreachable.

Conformance: [ISO 32000-2 §12.5.6.23 (redaction annotations)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Editing text

`PdfDocument.ReplaceText` finds every match of a query and puts other text in its place, in the content stream that shows it;
`PdfPage.ReplaceText` does the same for one match from `FindText`, and the `DeleteText` methods remove matches. A regular expression
query's replacement may name its groups (`$1`, `${name}`), as `Regex.Replace` does:

<!-- snippet: samples/guides/Editing/Program.cs#text-replace -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");

// Every match on every page: the glyphs go, the new text takes the first one's place in the same font and size.
PdfTextEditResult result = document.ReplaceText(new TextQuery("Service"), "Support");

// One match, deleted; ShiftLine closes the gap by moving the rest of the line.
PdfPage page = document.Pages[0];
TextMatch below = page.FindText(new TextQuery("below"))[0];
page.DeleteText(below, new PdfTextReplaceOptions().WithFit(PdfTextFit.ShiftLine));

document.Save("contract-edited.pdf", new PdfSaveOptions().WithIncrementalUpdate(false));
```
<!-- endsnippet -->

The matched glyphs are found again by character code and position, as search and redact finds them, and the text-showing operator
that holds the first of them is rewritten: its glyphs before the match stay, the replacement follows in the same font, size and
text state (rendering mode included), then its glyphs after the match. A match that spans several operators is replaced in the first
and removed from the others. Text in a form XObject that other pages also paint is replaced in a copy, so those pages keep the
original. `PdfTextReplaceOptions.Fit` says where the rest of the line goes when the new text is wider or narrower:
`KeepPosition` (the default) leaves it in place, `Compress` squeezes a wider replacement with horizontal scaling (down to half its
width) to fit, and `ShiftLine` moves the later glyphs of the line by the difference.

**Subset fonts and the fallback font.** A replacement is shown in the original font only when that font can draw each of its
characters: the font's encoding must have a code for the character, and the embedded program a glyph for that code. Most PDFs embed
fonts as subsets holding only the glyphs the document used, so a replacement with a new letter often cannot be drawn in the
original font. Those characters are shown in a fallback font instead, switched to inside the same text object at the same size and
baseline: `PdfTextReplaceOptions.FallbackFont` when you set one (an embedded font such as `EmbedTrueTypeFont` returns gives the best
match), otherwise the font resolver's match for the original font's family, weight and style, otherwise Helvetica. An embedded
fallback font gets only the glyphs it shows. `PdfTextEditResult.UsedFallbackFont` counts the matches that needed one, and each is
recorded as `TextEditFallbackFont`. A Type 0 font whose program still has the glyph (its "cmap" maps the character) is used
directly, and its ToUnicode CMap gains the new codes so extraction reads the new text (`TextEditToUnicodeExtended`).

The `ActualText`, `Alt` and `E` entries of the marked content and structure elements around a match have the old text replaced, so
assistive technology reads the new text too; an entry that does not hold the old text is removed (`TextEditReplacementTextRemoved`)
rather than left to contradict the page. `WithUpdateReplacementText(false)` leaves them alone. A match that cannot be found again,
or whose replacement no font can show, is left as it was and recorded; in strict mode the first diagnostic throws and the document
is unchanged. Reflowing a paragraph, changing the font, size or color of existing text, and text in annotation appearances and form
fields are out of scope. As with redaction, the old text stays in the original bytes of the file until a full save.

Conformance: [ISO 32000-2 §9.10.3 (ToUnicode), §9.9.2 (font subsets) and §14.9.4 (replacement text)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Replacing and removing images

`PdfPage.ReplaceImage` swaps one placement that `ExtractImages` returned for another image, and `PdfPage.RemoveImage` removes it.
`PdfDocument.ReplaceImage` and `PdfDocument.RemoveImage` act on every use of an image XObject in the document:

<!-- snippet: samples/guides/Editing/Program.cs#image-replace -->
```csharp
using PdfDocument document = PdfDocument.Open("brochure.pdf");
PdfPage page = document.Pages[0];
IReadOnlyList<ExtractedImage> images = page.ExtractImages();
PdfImage newLogo = document.CreateImage(new byte[32 * 16 * 3], new PdfImageLayout(32, 16, PdfDeviceRgbColorSpace.Instance), PdfImageCompression.Flate);

// One placement: the new logo keeps its aspect ratio inside the old one's square.
page.ReplaceImage(images[0], newLogo, PdfImageFit.Fit);

// Every use of an image in the document: each resource entry that names it now names the replacement.
int retargeted = document.ReplaceImage(images[1].Image, newLogo);

// One placement removed; a marked-content sequence it is the only paint of would go with it.
page.RemoveImage(images[2]);

// The replaced streams are no longer reachable; a full save without them leaves them out.
document.Save("brochure-edited.pdf", new PdfSaveOptions().WithIncrementalUpdate(false).WithRemoveUnreachableObjects(true));
```
<!-- endsnippet -->

A placement is found again by running the page's content: the paint with the same image, resource name or inline flag, CTM and
flags, and, when the same image is stacked twice under the same CTM, the same position among those paints. Its `Do` is rewritten to
name a new resource entry for the replacement, and an inline image (`BI` … `EI`) becomes such a `Do`. The replacement is painted
under the same CTM: `PdfImageFit.Stretch` (the default) fills the old unit square whatever the aspect ratio, `Fit` keeps the
replacement's aspect ratio inside it, centered, and `Fill` keeps the aspect ratio, covers the square and is clipped to it. A
placement inside a form XObject is replaced in a copy of the form (and of each form on the way to it), so whatever else paints the
form keeps the original; each copy is recorded as `ContentFormCopied`. If the page's content changed since the placement was
extracted, the call throws `InvalidOperationException`.

The document-wide `ReplaceImage` retargets each `XObject` resource entry that names the image, in pages, forms, soft-mask groups,
tiling patterns, annotation appearances and Type 3 fonts, and returns how many it changed. The old image stream is never written
into, so `PdfImage` views of it stay valid; once nothing refers to it, a save with `WithRemoveUnreachableObjects(true)` leaves it
out. A replacement from another document is copied in first, and one with its own soft mask (from `CreateImageFromPng` with alpha,
for example) keeps it; the old image's `Alternates`, `OC` and `StructParent` do not carry over.

Removing an image removes its painting operator. When the image is the only paint inside a marked-content sequence
(`BDC` … `EMC`), the whole sequence goes, its marked-content reference leaves the structure tree, and a `Figure` element left with
no content is removed as well. The document-wide `RemoveImage` removes every `Do` of the image and the resource entries that name
it. Replacing an image mask (a stencil painted in the fill color) with a color image is allowed and changes what is painted.
Resampling and recompressing images is [image optimization](#reducing-file-size); images inside annotation appearances are reached
only by the document-wide calls.

Conformance: [ISO 32000-2 §8.9.1 (images) and §8.10.1 (form XObjects)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Converting colors

`PdfDocument.ConvertColors` rewrites the colors of a document's content in one device color model: gray for fax and archive
workflows, CMYK for printers that ask for CMYK-only files, RGB for the screen. The page looks the same afterwards, because every
color goes through the converter rendering uses (`GetColorConverter`), so the document's color management decides: the managed
default, or the ICC engine of `UseIccColorManagement` with the page's output intent.

<!-- snippet: samples/guides/Editing/Program.cs#convert-colors -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");

// Every color operator, image, shading and group in the content, through the conversion rendering uses.
PdfColorConversionResult result = document.ConvertColors(DeviceColorModel.Gray, new PdfColorConversionOptions()
    .WithConvertSpotColors(true)); // spot colors go through their alternate too; by default they are kept and listed

foreach (Broadside.Diagnostics.Diagnostic kept in result.Diagnostics)
{
    Console.WriteLine($"Kept: {kept.Message}");
}

document.Save("contract-gray.pdf", new PdfSaveOptions().WithIncrementalUpdate(false));
```
<!-- endsnippet -->

What changes, in the pages, form XObjects, colored tiling pattern cells, Type 3 glyphs and annotation appearances the conversion
reaches:

- Color operators (`g`, `rg`, `k`, `cs`, `sc`, `scn` and their stroking forms) become the target's `g`, `rg` or `k`. Colors
  already in the target device space stay, and default color spaces (`DefaultRGB` and the others) are honored.
- An Indexed space keeps its codes over a new table in the target space, in the content and in images. An uncolored tiling pattern
  gets its underlying space converted.
- Other images are decoded, converted and written again: with DCT (quality 100, no chroma subsampling) when they were DCT, with
  Flate otherwise. Image masks, soft masks and explicit masks stay.
- Shadings take the target space. A shading function is resampled into a sampled function of 256 samples per input; a mesh without
  a function gets its vertex colors converted.
- Transparency groups take the target space, and a luminosity soft mask's backdrop color is converted with it.

A gray target converts to RGB first and takes the luma, 0.30 R + 0.59 G + 0.11 B: the result looks like the original through the
grayscale color filter of `Broadside.Rendering` (see [Rendering](rendering.md)). Separation and DeviceN colors are kept, so their
plates still print, unless `WithConvertSpotColors(true)` converts them through their alternate space. Each kept spot space, and each
image that cannot be converted (its filter cannot be decoded, or it has a color key mask), is listed in
`PdfColorConversionResult.Diagnostics` as `ColorConversionSpotKept` or `ColorConversionImageKept`. In strict mode the first of them
throws, and the document is unchanged. `WithPages` converts a range of pages; resources and forms they share with other pages are
copied first, so the other pages keep their colors. `WithAddOutputIntent()` adds an output intent for the target device: the
built-in sRGB profile for RGB, or the profile you pass with `WithOutputIntentProfile` for gray and CMYK. Overprint settings are left
as they are; overprint simulation, ink limits and PDF/X output are out of scope.

Conformance: [ISO 32000-2 §8.6.8 (color operators) and §14.11.5 (output intents)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Metadata

`Properties` holds the title, author, subject, keywords, creator, producer and dates. A save writes them to the document information dictionary and to the XMP metadata stream together, so the two agree:

<!-- snippet: samples/guides/Editing/Program.cs#metadata -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");
document.Properties.Title = "Service contract";
document.Properties.Author = "Acme Legal";
document.Properties.Keywords = "contract, services";
document.Save("contract-metadata.pdf"); // writes the document information dictionary and the XMP metadata stream together

using PdfDocument saved = PdfDocument.Open("contract-metadata.pdf");
Console.WriteLine($"{saved.Properties.Title} by {saved.Properties.Author}");
Console.WriteLine($"XMP dc:title: {saved.Metadata?.Packet?.GetLanguageAlternative(XmpNamespaces.DublinCore, "title")}");
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §14.3 (metadata)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Attachments

`AddEmbeddedFile` attaches a file to the document, with a description, a MIME type and dates; `EmbeddedFiles` lists them and `RemoveEmbeddedFile` removes one. `AddAssociatedFile` relates a file to the document or a part of it (PDF 2.0, and PDF/A-3):

<!-- snippet: samples/guides/Editing/Program.cs#attachments -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");
byte[] csv = "item,amount\nconsulting,1200\n"u8.ToArray();
document.AddEmbeddedFile("rates.csv", csv, new PdfEmbeddedFileOptions()
    .WithDescription("The rate card")
    .WithMediaType("text/csv"));
document.Save("contract-attachment.pdf");

using PdfDocument saved = PdfDocument.Open("contract-attachment.pdf");
foreach (PdfEmbeddedFileEntry attachment in saved.EmbeddedFiles)
{
    Console.WriteLine($"Attached: {attachment.FileName}");
}
```
<!-- endsnippet -->

Conformance: [ISO 32000-2 §7.11 (file specifications, embedded files), §14.13 (associated files)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md).

## Encryption

A save encrypts with a user password (needed to open the file; none here) and an owner password (needed to change the permissions). AES-256 is the default. `PdfSaveOptions.WithRemoveEncryption(true)` saves an encrypted document without encryption, and `WithPublicKeyEncryption` encrypts for certificates instead of passwords:

<!-- snippet: samples/guides/Editing/Program.cs#encryption -->
```csharp
using PdfDocument document = PdfDocument.Open("contract.pdf");
PdfEncryptionOptions encryption = new PdfEncryptionOptions(userPassword: null, ownerPassword: "owner-secret")
    .WithAlgorithm(PdfEncryptionAlgorithm.Aes256)          // the default; AES-128 and RC4 exist for old readers
    .WithPermissions(PdfPermissions.Print | PdfPermissions.PrintHighQuality);
document.Save("contract-encrypted.pdf", new PdfSaveOptions().WithEncryption(encryption));
```
<!-- endsnippet -->

Permissions are honored by readers, not enforced by the cryptography: anyone with the file and no user password can read it. Use a user password to keep a file private. Opening encrypted files is covered in [Reading](reading.md#passwords-and-certificates).

Conformance: [ISO 32000-2 §7.6 (encryption)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md), [ISO/TS 32003 (AES-GCM)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-ts-32003.md) and [ISO/TS 32004 (integrity protection)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-ts-32004.md).
