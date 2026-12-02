# Changelog

Every release of the Broadside packages, newest first. Each section is written by `tools/ReleaseNotes` from the Conventional Commit titles merged since the previous tag (see the [versioning policy](https://michaelstonis.github.io/Broadside/articles/versioning/)). The GitHub release of each tag carries the same notes and the packages.

## 1.1.0 (2026-12-02)

Changes since [`v1.0.0-rc.1`](https://github.com/michaelstonis/Broadside/releases/tag/v1.0.0-rc.1). Full diff: [`v1.0.0-rc.1...v1.1.0`](https://github.com/michaelstonis/Broadside/compare/v1.0.0-rc.1...v1.1.0).

### Features

- **actions:** author JavaScript actions for documents, pages and form fields ([#681](https://github.com/michaelstonis/Broadside/issues/681))
- **annotations:** create caret, file attachment and image or form stamp annotations ([#661](https://github.com/michaelstonis/Broadside/issues/661))
- **annotations:** comment threads and review status in the viewers ([#666](https://github.com/michaelstonis/Broadside/issues/666))
- **color:** convert page content colors to gray, RGB or CMYK ([#670](https://github.com/michaelstonis/Broadside/issues/670))
- **files:** create PDF portfolios ([#682](https://github.com/michaelstonis/Broadside/issues/682))
- **fonts:** embed non-embedded fonts without a PDF/A conversion ([#669](https://github.com/michaelstonis/Broadside/issues/669))
- **fonts:** embed non-embedded Type 0 fonts with EmbedFonts ([#768](https://github.com/michaelstonis/Broadside/issues/768))
- **fonts:** write color font glyphs as Type 3 fonts ([#685](https://github.com/michaelstonis/Broadside/issues/685))
- **forms:** import and export form data and annotations as FDF and XFDF ([#626](https://github.com/michaelstonis/Broadside/issues/626)) ([#705](https://github.com/michaelstonis/Broadside/issues/705))
- **graphics:** make a page into a form XObject ([#628](https://github.com/michaelstonis/Broadside/issues/628)) ([#702](https://github.com/michaelstonis/Broadside/issues/702))
- **graphics:** stamp text, images, forms and pages on existing pages ([#627](https://github.com/michaelstonis/Broadside/issues/627)) ([#707](https://github.com/michaelstonis/Broadside/issues/707))
- **graphics:** add Bates numbering across one or more documents ([#646](https://github.com/michaelstonis/Broadside/issues/646)) ([#719](https://github.com/michaelstonis/Broadside/issues/719))
- **graphics:** add n-up, booklet, tiling, page resizing and margins ([#647](https://github.com/michaelstonis/Broadside/issues/647)) ([#722](https://github.com/michaelstonis/Broadside/issues/722))
- **graphics:** import SVG as a form XObject and a flow layout figure ([#643](https://github.com/michaelstonis/Broadside/issues/643))
- **images:** downsample and recompress images when saving ([#625](https://github.com/michaelstonis/Broadside/issues/625)) ([#703](https://github.com/michaelstonis/Broadside/issues/703))
- **images:** import TIFF, GIF and BMP images ([#642](https://github.com/michaelstonis/Broadside/issues/642))
- **images:** replace and remove images in existing page content ([#668](https://github.com/michaelstonis/Broadside/issues/668))
- **images:** import WebP and animated GIF frames, size JPEG and PNG pages by density ([#751](https://github.com/michaelstonis/Broadside/issues/751))
- **layout:** vector barcodes and QR codes on any canvas and in the flow ([#631](https://github.com/michaelstonis/Broadside/issues/631)) ([#708](https://github.com/michaelstonis/Broadside/issues/708))
- **layout:** serialize the layout tree to Markdown and JSON ([#629](https://github.com/michaelstonis/Broadside/issues/629)) ([#711](https://github.com/michaelstonis/Broadside/issues/711))
- **layout:** parse CommonMark 0.31 and the GFM extensions ([#645](https://github.com/michaelstonis/Broadside/issues/645))
- **layout:** convert Markdown to tagged PDF through the document builder ([#645](https://github.com/michaelstonis/Broadside/issues/645))
- **layout:** export tables to CSV and measure borderless-table detection ([#659](https://github.com/michaelstonis/Broadside/issues/659))
- **layout:** export the layout tree to semantic, reflowable HTML ([#658](https://github.com/michaelstonis/Broadside/issues/658))
- **layout:** encode PDF417 barcodes ([#730](https://github.com/michaelstonis/Broadside/issues/730))
- **layout:** hyphenate words in flow layout with Liang patterns per language ([#675](https://github.com/michaelstonis/Broadside/issues/675))
- **layout:** ship the Basque and Croatian hyphenation patterns ([#675](https://github.com/michaelstonis/Broadside/issues/675))
- **layout:** add footnotes, floats and grid placement to flow layout ([#684](https://github.com/michaelstonis/Broadside/issues/684))
- **layout:** lay out vertical CJK text in flow sections with Identity-V fonts ([#688](https://github.com/michaelstonis/Broadside/issues/688)) ([#802](https://github.com/michaelstonis/Broadside/issues/802))
- **redaction:** apply redaction to text, paths, forms and annotations ([#624](https://github.com/michaelstonis/Broadside/issues/624)) ([#706](https://github.com/michaelstonis/Broadside/issues/706))
- **redaction:** search and redact with regex queries and PII presets ([#633](https://github.com/michaelstonis/Broadside/issues/633)) ([#713](https://github.com/michaelstonis/Broadside/issues/713))
- **redaction:** blank the covered samples of a partly covered image ([#624](https://github.com/michaelstonis/Broadside/issues/624))
- **rendering:** export rendered pages to multipage TIFF, BMP and GIF ([#656](https://github.com/michaelstonis/Broadside/issues/656))
- **rendering:** render pages to SVG through a vector display-list backend ([#657](https://github.com/michaelstonis/Broadside/issues/657))
- **rendering:** write page thumbnail images from rendered pages ([#690](https://github.com/michaelstonis/Broadside/issues/690))
- **security:** sanitize a document before it is passed on ([#648](https://github.com/michaelstonis/Broadside/issues/648))
- **security:** sanitize optional content in patterns, Type 3 glyphs and image alternates ([#750](https://github.com/michaelstonis/Broadside/issues/750))
- **signatures:** split signing into prepare and complete for deferred signatures ([#640](https://github.com/michaelstonis/Broadside/issues/640)) ([#721](https://github.com/michaelstonis/Broadside/issues/721))
- **signatures:** clear signed fields and remove signatures ([#660](https://github.com/michaelstonis/Broadside/issues/660))
- **signatures:** create self-signed digital IDs ([#686](https://github.com/michaelstonis/Broadside/issues/686))
- **signatures:** validate signatures against EU trusted lists ([#677](https://github.com/michaelstonis/Broadside/issues/677))
- **signatures:** ECDSA lists, XAdES signer check, SKI identities and LOTL digest pins for EU trusted lists ([#677](https://github.com/michaelstonis/Broadside/issues/677))
- **structure:** validate any document against PDF/UA without saving it ([#652](https://github.com/michaelstonis/Broadside/issues/652))
- **structure:** write ActualText on Bates number artifacts
- **text:** search text with match quads and regex in the core library ([#623](https://github.com/michaelstonis/Broadside/issues/623)) ([#704](https://github.com/michaelstonis/Broadside/issues/704))
- **text:** add an invisible text layer from external OCR output ([#649](https://github.com/michaelstonis/Broadside/issues/649)) ([#735](https://github.com/michaelstonis/Broadside/issues/735))
- **text:** compare two documents by words and by pixels ([#644](https://github.com/michaelstonis/Broadside/issues/644))
- **text:** replace and delete text in existing page content ([#641](https://github.com/michaelstonis/Broadside/issues/641))
- **viewer:** add a headless toolbar model and a PdfToolbar in every shell ([#632](https://github.com/michaelstonis/Broadside/issues/632)) ([#709](https://github.com/michaelstonis/Broadside/issues/709))
- **viewer:** add an undo and redo history for viewer edits ([#638](https://github.com/michaelstonis/Broadside/issues/638)) ([#718](https://github.com/michaelstonis/Broadside/issues/718))
- **viewer:** side-panel models in the viewer core and panels in every shell ([#636](https://github.com/michaelstonis/Broadside/issues/636)) ([#723](https://github.com/michaelstonis/Broadside/issues/723))
- **viewer:** add interactive annotation tools ([#637](https://github.com/michaelstonis/Broadside/issues/637))
- **viewer:** route pointer input to the annotation tools in the Avalonia, WPF and MAUI shells ([#637](https://github.com/michaelstonis/Broadside/issues/637))
- **viewer:** route pointer input to the annotation tools in the Uno and WinUI shells ([#637](https://github.com/michaelstonis/Broadside/issues/637))
- **viewer:** route pointer input to the annotation tools in the Blazor shell ([#637](https://github.com/michaelstonis/Broadside/issues/637))
- **viewer:** capture and place signatures, and sign digitally from the viewer ([#639](https://github.com/michaelstonis/Broadside/issues/639))
- **viewer:** add a signature dialog and digital signing to every shell ([#639](https://github.com/michaelstonis/Broadside/issues/639))
- **viewer:** page organizer model with undoable page edits ([#654](https://github.com/michaelstonis/Broadside/issues/654))
- **viewer:** page organizer control in every shell ([#654](https://github.com/michaelstonis/Broadside/issues/654))
- **viewer:** save, modified state and password prompt in the document session
- **viewer:** add a redaction mode that marks, previews and applies ([#653](https://github.com/michaelstonis/Broadside/issues/653))
- **viewer:** add redaction apply, confirmation and mark-all-results to the shells ([#653](https://github.com/michaelstonis/Broadside/issues/653))
- **viewer:** sign documents opened over HTTP range requests ([#753](https://github.com/michaelstonis/Broadside/issues/753))
- **viewer:** add a localizable text table and a color theme to the viewer core ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **viewer:** localize and theme every viewer shell ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **viewer:** edit free text annotations in place through AnnotationTools ([#752](https://github.com/michaelstonis/Broadside/issues/752))
- **viewer:** edit free text in the field editor overlay of every shell ([#752](https://github.com/michaelstonis/Broadside/issues/752))
- **viewer:** page labels, drag auto-scroll and warnings in the page organizer
- **viewer:** import and export annotations and form data as XFDF and FDF ([#663](https://github.com/michaelstonis/Broadside/issues/663))
- **viewer:** add a form designer mode to the viewers ([#678](https://github.com/michaelstonis/Broadside/issues/678))
- **viewer:** draft translations for nine languages ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **viewer:** fill the translations' missing keys with English marked for review
- **viewer:** compare two documents in the viewer core: page alignment, changes, overlay composer and view sync ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** PdfCompareView for Avalonia: synced side-by-side views, change highlights and list, overlay mode ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** PdfCompareView for Uno and WinUI, compare highlights in their frames ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** PdfCompareView for WPF, compare highlights in its frames ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** PdfCompareView for MAUI, compare highlights in its frames ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** PdfCompareView for Blazor and a compare mode in the sample ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** content-editing mode model: read, move, resize, delete, insert and replace text
- **viewer:** route the six shells to the content-editing mode, with an editor in place and docs
- **viewer:** add a reflow reading mode model over the layout tree ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **viewer-avalonia:** password dialog, storage pickers and closing guard
- **viewer-avalonia:** show the reading mode as selectable text blocks ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **viewer-blazor:** open-file through InputFile, DownloadAsync, password overlay and OnClosing
- **viewer-blazor:** show the reading mode as semantic HTML ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **viewer-maui:** password sheet, file picker, share-sheet save and closing guard
- **viewer-maui:** show the reading mode as native labels ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **viewer-uno:** password dialog, pickers and closing guard
- **viewer-uno,viewer-winui:** show the reading mode as selectable text blocks ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **viewer-winui:** password dialog, pickers and closing guard
- **viewer-wpf:** password dialog, open-file, save-as and closing guard
- **viewer-wpf:** show the reading mode as native text blocks ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **writing:** merge duplicate objects on a full save ([#634](https://github.com/michaelstonis/Broadside/issues/634)) ([#712](https://github.com/michaelstonis/Broadside/issues/712))
- **writing:** attach and extract Factur-X and ZUGFeRD e-invoices ([#630](https://github.com/michaelstonis/Broadside/issues/630)) ([#710](https://github.com/michaelstonis/Broadside/issues/710))
- **writing:** write PDF/A level A (2a, 3a) and PDF/A-4e ([#650](https://github.com/michaelstonis/Broadside/issues/650))
- **writing:** validate any document against PDF/A without converting it ([#651](https://github.com/michaelstonis/Broadside/issues/651))
- **writing:** validate PDF/A-2a, 3a and 4e files with the level A rules of [#650](https://github.com/michaelstonis/Broadside/issues/650)
- **writing:** merge font subsets of one program on save ([#731](https://github.com/michaelstonis/Broadside/issues/731))
- **writing:** merge simple and CFF font subsets on save ([#731](https://github.com/michaelstonis/Broadside/issues/731))

### Fixes

- **annotations:** give the new creators overloads instead of defaulted options ([#661](https://github.com/michaelstonis/Broadside/issues/661))
- **annotations:** pick the free text font by the characters drawn, not the line breaks ([#752](https://github.com/michaelstonis/Broadside/issues/752))
- **content:** keep events flowing after a nested stream every processor skips ([#748](https://github.com/michaelstonis/Broadside/issues/748))
- **forms:** skip FDF entries naming an object whose body is a reference ([#715](https://github.com/michaelstonis/Broadside/issues/715))
- **images:** name the benchmark size constant consistently ([#642](https://github.com/michaelstonis/Broadside/issues/642))
- **images:** keep no per-document state for image placement ([#642](https://github.com/michaelstonis/Broadside/issues/642))
- **images:** format the WebP reader and keep the writing guide sample in sync ([#751](https://github.com/michaelstonis/Broadside/issues/751))
- **layout:** keep the Markdown parser linear under deep nesting, write code as plain spans ([#645](https://github.com/michaelstonis/Broadside/issues/645))
- **layout:** split close date columns and keep subtotal rows in borderless tables
- **rendering:** SVG backend CI fixes ([#657](https://github.com/michaelstonis/Broadside/issues/657))
- **rendering:** fix the figure rasterizer scale at 2x ([#658](https://github.com/michaelstonis/Broadside/issues/658))
- **rendering:** write the TIFF IFD pad byte through the page buffer
- **security:** prune a Next chain that no action entry names
- **signatures:** name the PKCS [#12](https://github.com/michaelstonis/Broadside/issues/12) writer SavePfx ([#686](https://github.com/michaelstonis/Broadside/issues/686))
- **signatures:** keep SignedXml's algorithms under Native AOT ([#677](https://github.com/michaelstonis/Broadside/issues/677))
- **viewer:** drive the MAUI toolbar test's view from one UI thread ([#632](https://github.com/michaelstonis/Broadside/issues/632)) ([#714](https://github.com/michaelstonis/Broadside/issues/714))
- **viewer:** take a cancellation token when showing the signature dialog ([#639](https://github.com/michaelstonis/Broadside/issues/639))
- **viewer:** SaveAsync overloads instead of an optional options parameter
- **viewer:** Blazor organizer auto-scroll scrolls whatever scrolls the grid
- **viewer:** name the Chinese translations in lower case so Linux finds them ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **viewer:** MAUI overlay PNG as read-only memory; test(corpus): page counts and gate baseline for the compare pair ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** apply the MAUI compare view's changes on its UI thread only ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** report a comparison stopped by a closing session as canceled

### Performance

- **bench:** record the per-document allocation of footnote and float state ([#684](https://github.com/michaelstonis/Broadside/issues/684))
- **bench:** record allocation baseline for redact-mixed.pdf ([#624](https://github.com/michaelstonis/Broadside/issues/624))
- **bench:** record allocation baseline for subset merge cases ([#731](https://github.com/michaelstonis/Broadside/issues/731))
- **fonts:** pack the Standard 14 programs with Brotli, not Deflate
- **fonts:** keep Type 0 embedding trimmable for apps that never call EmbedFonts ([#768](https://github.com/michaelstonis/Broadside/issues/768))
- **fonts:** skip color table parsing for programs without color tables ([#685](https://github.com/michaelstonis/Broadside/issues/685))
- **fonts:** keep a document's color programs in a weak table, not a field ([#685](https://github.com/michaelstonis/Broadside/issues/685))
- **forms:** make PdfField.Containers a method ([#660](https://github.com/michaelstonis/Broadside/issues/660))
- **layout:** cache an imported SVG on its source so the assembler allocates as before ([#643](https://github.com/michaelstonis/Broadside/issues/643))
- **layout:** gather LayoutTree.Tables on each read instead of keeping a field ([#659](https://github.com/michaelstonis/Broadside/issues/659))
- **layout:** allocate float and footnote state only when used ([#684](https://github.com/michaelstonis/Broadside/issues/684))
- **structure:** keep the Matterhorn table out of the PDF/UA save path ([#652](https://github.com/michaelstonis/Broadside/issues/652))
- **structure:** run the validation-only checks outside the save's walk ([#652](https://github.com/michaelstonis/Broadside/issues/652))
- **viewer:** shrink the Blazor WebAssembly bundle
- **viewer:** compile the English text in and trim the resource reader from the browser build ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **viewer:** keep the compiled English table as data, not a switch ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **writing:** keep the PDF/A read mode out of saves so trimming drops it ([#651](https://github.com/michaelstonis/Broadside/issues/651))
- **writing:** reach the font subset pass only through its option ([#731](https://github.com/michaelstonis/Broadside/issues/731))
- **writing:** keep plain saves and subsets at their old allocations ([#731](https://github.com/michaelstonis/Broadside/issues/731))
- **xmp:** keep SVG text runs in a subclass so XMP elements allocate as before ([#643](https://github.com/michaelstonis/Broadside/issues/643))

### Refactoring

- **annotations:** name the image and form stamp creators apart from AddStampAnnotation ([#661](https://github.com/michaelstonis/Broadside/issues/661))
- **fonts:** keep color fonts with the shared subsets and format ([#685](https://github.com/michaelstonis/Broadside/issues/685))
- **structure:** derive PDF/UA validation from the shared validation shape ([#652](https://github.com/michaelstonis/Broadside/issues/652))
- **viewer-wpf:** share the file-flow helpers
- **writing:** share the validation result and violation shape with PDF/UA ([#651](https://github.com/michaelstonis/Broadside/issues/651))

### Documentation

- **actions:** state the repair rule without an ADR reference ([#681](https://github.com/michaelstonis/Broadside/issues/681))
- **conformance:** keep FieldRemoval off the field-names row ([#678](https://github.com/michaelstonis/Broadside/issues/678))
- **diagnostics:** regenerate the catalog page after merging release/1.1.0 ([#642](https://github.com/michaelstonis/Broadside/issues/642))
- **diagnostics:** regenerate the catalog page for integration batch 1
- **fonts:** state the leniency rule without an ADR reference ([#685](https://github.com/michaelstonis/Broadside/issues/685))
- **graphics:** state the SVG leniency rule without an ADR reference ([#643](https://github.com/michaelstonis/Broadside/issues/643))
- **images:** state the unchanged-stream decision without an ADR reference ([#668](https://github.com/michaelstonis/Broadside/issues/668))
- **layout:** describe the Markdown conversion and its PDF/UA-2 sample ([#645](https://github.com/michaelstonis/Broadside/issues/645))
- **layout:** attribute the CommonMark spec examples used as test data ([#645](https://github.com/michaelstonis/Broadside/issues/645))
- **layout:** cite the table clause on CsvSpanMode ([#659](https://github.com/michaelstonis/Broadside/issues/659))
- **rendering:** drop the ADR reference from thumbnail docs and refresh conformance counts ([#690](https://github.com/michaelstonis/Broadside/issues/690))
- **structure:** state the lenient-reading decision without an ADR reference ([#652](https://github.com/michaelstonis/Broadside/issues/652))
- **viewer:** document the annotation tools and map them in the conformance rows ([#637](https://github.com/michaelstonis/Broadside/issues/637))
- **viewer:** drop ADR references from the tools' XML docs ([#637](https://github.com/michaelstonis/Broadside/issues/637))
- **viewer:** drop ADR references from the signing XML docs ([#639](https://github.com/michaelstonis/Broadside/issues/639))
- **viewer:** saving, opening and passwords
- **viewer:** document the redaction mode and map it in the conformance row ([#653](https://github.com/michaelstonis/Broadside/issues/653))
- **viewer:** state the data exchange decisions without ADR numbers ([#663](https://github.com/michaelstonis/Broadside/issues/663))
- **viewer:** state the overlay composer's design without ADR numbers ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** document the reading mode and its conformance rows ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **writing:** state the leniency decision in plain words ([#651](https://github.com/michaelstonis/Broadside/issues/651))
- **writing:** keep the shared validation types free of format-specific references ([#651](https://github.com/michaelstonis/Broadside/issues/651))

### Tests

- **api:** guard the new hyphenation package as unreleased ([#675](https://github.com/michaelstonis/Broadside/issues/675))
- **bench:** record the gate's per-page allocation of two TIFF write cases ([#656](https://github.com/michaelstonis/Broadside/issues/656))
- **bench:** record the pdfa4e-3d corpus baselines and the viewer size budget ([#650](https://github.com/michaelstonis/Broadside/issues/650))
- **bench:** record allocations for collection-folders-nested.pdf ([#682](https://github.com/michaelstonis/Broadside/issues/682))
- **corpus:** optional-content-type3.pdf has two pages ([#750](https://github.com/michaelstonis/Broadside/issues/750))
- **corpus:** snapshot and golden images for the compare pair ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **corpus:** redact-mixed.pdf has two pages ([#624](https://github.com/michaelstonis/Broadside/issues/624))
- **fuzz:** add the markdown target with the pathological inputs as seeds ([#645](https://github.com/michaelstonis/Broadside/issues/645))
- **graphics:** compare SVG import against the resvg test suite ([#749](https://github.com/michaelstonis/Broadside/issues/749))
- **layout:** refuse a WebP source now that GIF, TIFF and BMP sources are accepted
- **layout:** round-trip barcodes through ZXing.Net
- **layout:** WebP sources are accepted since [#751](https://github.com/michaelstonis/Broadside/issues/751); JPEG 2000 stays refused
- **layout:** read PDF417 back with ZXing in the barcode round trips
- **rendering:** render the comparison snapshot with the bundled fonts ([#644](https://github.com/michaelstonis/Broadside/issues/644))
- **rendering:** run the font subset merge render test in the heavy collection ([#731](https://github.com/michaelstonis/Broadside/issues/731))
- **text:** corpus, snapshots, fuzz target and benchmark for text replace ([#641](https://github.com/michaelstonis/Broadside/issues/641))
- **viewer:** cover the redaction mode in each shell ([#653](https://github.com/michaelstonis/Broadside/issues/653))
- **viewer:** render the redaction snapshot with the bundled Standard 14 fonts ([#653](https://github.com/michaelstonis/Broadside/issues/653))
- **viewer:** edit a free text in place in the Blazor sample ([#752](https://github.com/michaelstonis/Broadside/issues/752))
- **viewer:** name the scroller query as a local
- **viewer:** overlay composer benchmark and allocation test; docs: compare view ([#680](https://github.com/michaelstonis/Broadside/issues/680))
- **viewer:** wait for the WPF view's session to release its file before deleting it
- **viewer:** raise the Blazor sample's uncompressed budget to 43 MiB
- **viewer-blazor:** switch the reading mode from the sample's toolbar ([#693](https://github.com/michaelstonis/Broadside/issues/693))
- **webgl:** wait for the redrawn page's ink before counting it in the view panel test
- **writing:** read a PDF/A validation through the shared shape ([#651](https://github.com/michaelstonis/Broadside/issues/651))

### Benchmarks

- **gate:** re-record the Windows and Linux size probes ([#644](https://github.com/michaelstonis/Broadside/issues/644))
- **gate:** record the comparison corpus pair ([#644](https://github.com/michaelstonis/Broadside/issues/644))
- **gate:** record allocations for text-replace.pdf ([#641](https://github.com/michaelstonis/Broadside/issues/641))
- **gate:** record allocations for batch 4

### Build and CI

- run the SVG browser comparison with the ubuntu-24.04 Chromium ([#657](https://github.com/michaelstonis/Broadside/issues/657))
- **writing:** validate Factur-X/ZUGFeRD output with Mustang ([#732](https://github.com/michaelstonis/Broadside/issues/732))

### Reverts

- **fonts:** keep the Standard 14 programs unpacked

### Chores

- **bench:** record allocations of the page-restore fields ([#654](https://github.com/michaelstonis/Broadside/issues/654))
- **bench:** re-record the gate allocations for integration batch 1
- **bench:** record the walk allocations after signature removal ([#660](https://github.com/michaelstonis/Broadside/issues/660))
- **bench:** record the gate allocations for layout-type3-shows.pdf ([#748](https://github.com/michaelstonis/Broadside/issues/748))
- **bench:** record the gate allocations for font subset merging ([#731](https://github.com/michaelstonis/Broadside/issues/731))
- **bench:** record the session's first-paint allocation (+176 B per document)
- **bench:** re-record the gate allocations for integration batch 3
- **bench:** gate baseline for the [#750](https://github.com/michaelstonis/Broadside/issues/750) corpus files
- **bench:** baseline the WebP image import benchmarks ([#751](https://github.com/michaelstonis/Broadside/issues/751))
- **bench:** record the document builder's allocations with hyphenation support ([#675](https://github.com/michaelstonis/Broadside/issues/675))
- **bench:** record the session's first-paint allocation for the viewer text and theme ([#665](https://github.com/michaelstonis/Broadside/issues/665))
- **bench:** re-record the gate allocations for integration batch 6
- **graphics:** fix whitespace in the SVG paint server loops ([#643](https://github.com/michaelstonis/Broadside/issues/643))
- **layout:** make the ZXing crop margin a class constant
- **signatures:** format trusted list changes ([#677](https://github.com/michaelstonis/Broadside/issues/677))
- **viewer:** local constant naming ([#680](https://github.com/michaelstonis/Broadside/issues/680))

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v1.0.0-rc.1...v1.1.0)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 1038 | 0 |
| `Broadside.Layout` | 174 | 0 |
| `Broadside.Layout.Hyphenation` | 4 | 0 |
| `Broadside.Rendering` | 161 | 0 |
| `Broadside.Signatures.TrustedLists` | 19 | 0 |
| `Broadside.Viewer` | 1156 | 0 |
| `Broadside.Viewer.Avalonia` | 170 | 0 |
| `Broadside.Viewer.Blazor` | 185 | 0 |
| `Broadside.Viewer.Maui` | 141 | 0 |
| `Broadside.Viewer.Uno` | 159 | 0 |
| `Broadside.Viewer.WinUI` | 167 | 0 |
| `Broadside.Viewer.Wpf` | 169 | 0 |

<details><summary><code>Broadside</code>: 1038 added, 0 removed</summary>

```diff
+ Broadside.Annotations.PdfAnnotationStateModel
+ Broadside.Annotations.PdfAnnotationStateModel.Marked = 0 -> Broadside.Annotations.PdfAnnotationStateModel
+ Broadside.Annotations.PdfAnnotationStateModel.Review = 1 -> Broadside.Annotations.PdfAnnotationStateModel
+ Broadside.Annotations.PdfAnnotationStates
+ Broadside.Annotations.PdfWidgetAnnotation.SetAction(Broadside.PdfAnnotationTrigger trigger, Broadside.PdfAction? action) -> void
+ Broadside.Content.ContentOptions.RedactionPreview.get -> bool
+ Broadside.Content.ContentOptions.RedactionPreview.set -> void
+ Broadside.Content.ContentOptions.WithRedactionPreview(bool preview) -> Broadside.Content.ContentOptions!
+ Broadside.Diagnostics.DiagnosticArea.Redaction = 32 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Svg = 33 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.TextEdit = 34 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.RedactionDiagnostics
+ Broadside.Diagnostics.SvgDiagnostics
+ Broadside.Diagnostics.TextEditDiagnostics
+ Broadside.Filters.CcittFaxEncoder
+ Broadside.Filters.CcittFaxEncoder.BlackIs1.get -> bool
+ Broadside.Filters.CcittFaxEncoder.CcittFaxEncoder(int columns, bool blackIs1 = false) -> void
+ Broadside.Filters.CcittFaxEncoder.Columns.get -> int
+ Broadside.Filters.CcittFaxEncoder.Encode(System.ReadOnlySpan<byte> data, System.Buffers.IBufferWriter<byte>! output, Broadside.Filters.StreamEncoderContext! context) -> void
+ Broadside.Filters.CcittFaxEncoder.Name.get -> Broadside.Objects.CosName!
+ Broadside.Fonts.ColorGlyphs
+ Broadside.Fonts.ColorGlyphs.Auto = 0 -> Broadside.Fonts.ColorGlyphs
+ Broadside.Fonts.ColorGlyphs.Monochrome = 1 -> Broadside.Fonts.ColorGlyphs
+ Broadside.Fonts.PdfCanvasFont.HasColorGlyphs.get -> bool
+ Broadside.Forms.PdfAcroForm.RemoveField(Broadside.Forms.PdfField! field) -> bool
+ Broadside.Forms.PdfAcroForm.RemoveField(Broadside.Forms.PdfSignatureField! field) -> void
+ Broadside.Forms.PdfAcroForm.RenameField(Broadside.Forms.PdfField! field, string! partialName) -> bool
+ Broadside.Forms.PdfAcroForm.SetCalculationOrder(System.Collections.Generic.IEnumerable<Broadside.Forms.PdfField!>! fields) -> void
+ Broadside.Forms.PdfField.SetAction(Broadside.PdfFieldTrigger trigger, Broadside.PdfAction? action) -> void
+ Broadside.Forms.PdfFieldScripts
+ Broadside.Forms.PdfFormDataFormat
+ Broadside.Forms.PdfFormDataFormat.Fdf = 0 -> Broadside.Forms.PdfFormDataFormat
+ Broadside.Forms.PdfFormDataFormat.Xfdf = 1 -> Broadside.Forms.PdfFormDataFormat
+ Broadside.Forms.PdfFormDataImport
+ Broadside.Forms.PdfFormDataImport.AnnotationsAdded.get -> System.Collections.Generic.IReadOnlyList<Broadside.Annotations.PdfAnnotation!>!
+ Broadside.Forms.PdfFormDataImport.AnnotationsReplaced.get -> System.Collections.Generic.IReadOnlyList<Broadside.Annotations.PdfAnnotation!>!
+ Broadside.Forms.PdfFormDataImport.AnnotationsSkipped.get -> System.Collections.Generic.IReadOnlyList<Broadside.Annotations.PdfAnnotation!>!
+ Broadside.Forms.PdfFormDataImport.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
+ Broadside.Forms.PdfFormDataImport.FieldsNotFound.get -> System.Collections.Generic.IReadOnlyList<string!>!
+ Broadside.Forms.PdfFormDataImport.FieldsSet.get -> System.Collections.Generic.IReadOnlyList<Broadside.Forms.PdfField!>!
+ Broadside.Forms.PdfFormDataImport.SourceFile.get -> string?
+ Broadside.Forms.PdfFormDataOptions
+ Broadside.Forms.PdfFormDataOptions.AnnotationFilter.get -> System.Func<Broadside.Annotations.PdfAnnotation!, bool>?
+ Broadside.Forms.PdfFormDataOptions.AnnotationFilter.set -> void
+ Broadside.Forms.PdfFormDataOptions.FieldNames.get -> System.Collections.Generic.IReadOnlyList<string!>?
+ Broadside.Forms.PdfFormDataOptions.FieldNames.set -> void
+ Broadside.Forms.PdfFormDataOptions.Format.get -> Broadside.Forms.PdfFormDataFormat
+ Broadside.Forms.PdfFormDataOptions.Format.set -> void
+ Broadside.Forms.PdfFormDataOptions.IncludeAnnotations.get -> bool
+ Broadside.Forms.PdfFormDataOptions.IncludeAnnotations.set -> void
+ Broadside.Forms.PdfFormDataOptions.IncludeFields.get -> bool
+ Broadside.Forms.PdfFormDataOptions.IncludeFields.set -> void
+ Broadside.Forms.PdfFormDataOptions.PdfFormDataOptions() -> void
+ Broadside.Forms.PdfFormDataOptions.ReplaceExisting.get -> bool
+ Broadside.Forms.PdfFormDataOptions.ReplaceExisting.set -> void
+ Broadside.Forms.PdfFormDataOptions.SourceFile.get -> string?
+ Broadside.Forms.PdfFormDataOptions.SourceFile.set -> void
+ Broadside.Forms.PdfFormDataOptions.WithAnnotationFilter(System.Func<Broadside.Annotations.PdfAnnotation!, bool>? filter) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfFormDataOptions.WithAnnotations(bool include = true) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfFormDataOptions.WithFieldNames(params System.Collections.Generic.IEnumerable<string!>! names) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfFormDataOptions.WithFields(bool include = true) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfFormDataOptions.WithFormat(Broadside.Forms.PdfFormDataFormat format) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfFormDataOptions.WithReplaceExisting(bool replace = true) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfFormDataOptions.WithSourceFile(string? file) -> Broadside.Forms.PdfFormDataOptions!
+ Broadside.Forms.PdfPushButtonField.WriteAppearances() -> void
+ Broadside.Forms.PdfSignatureField.ClearSignature() -> void
+ Broadside.Forms.PdfSignatureField.WriteAppearances() -> void
+ Broadside.Graphics.PdfCanvas.BeginArtifact(Broadside.Structure.PdfArtifactType type, string? subtype, Broadside.Structure.PdfArtifactEdges attached, Broadside.PdfRectangle? boundingBox, string? actualText) -> void
+ Broadside.Graphics.SvgImportOptions
+ Broadside.Graphics.SvgImportOptions.DefaultFont.get -> Broadside.Fonts.FontQuery?
+ Broadside.Graphics.SvgImportOptions.Height.get -> double?
+ Broadside.Graphics.SvgImportOptions.ResourceResolver.get -> System.Func<string!, System.ReadOnlyMemory<byte>?>?
+ Broadside.Graphics.SvgImportOptions.SvgImportOptions() -> void
+ Broadside.Graphics.SvgImportOptions.Width.get -> double?
+ Broadside.Graphics.SvgImportOptions.WithDefaultFont(Broadside.Fonts.FontQuery! query) -> Broadside.Graphics.SvgImportOptions!
+ Broadside.Graphics.SvgImportOptions.WithResourceResolver(System.Func<string!, System.ReadOnlyMemory<byte>?>! resolver) -> Broadside.Graphics.SvgImportOptions!
+ Broadside.Graphics.SvgImportOptions.WithSize(double width, double height) -> Broadside.Graphics.SvgImportOptions!
+ Broadside.IPdfRuleViolation
+ Broadside.IPdfRuleViolation.Clause.get -> string!
+ Broadside.IPdfRuleViolation.Message.get -> string!
+ Broadside.IPdfRuleViolation.Reference.get -> Broadside.Objects.CosReference?
+ Broadside.IPdfRuleViolation.Rule.get -> string!
+ Broadside.Images.PdfImageOptimization
+ Broadside.Images.PdfImageOptimization.JpegQuality.get -> int?
+ Broadside.Images.PdfImageOptimization.JpegQuality.set -> void
+ Broadside.Images.PdfImageOptimization.MaxBitonalResolution.get -> double?
+ Broadside.Images.PdfImageOptimization.MaxBitonalResolution.set -> void
+ Broadside.Images.PdfImageOptimization.MaxResolution.get -> double?
+ Broadside.Images.PdfImageOptimization.MaxResolution.set -> void
+ Broadside.Images.PdfImageOptimization.PdfImageOptimization() -> void
+ Broadside.Images.PdfImageOptimization.RecompressLossless.get -> bool
+ Broadside.Images.PdfImageOptimization.RecompressLossless.set -> void
+ Broadside.Images.PdfImageOptimization.ResampleThreshold.get -> double
+ Broadside.Images.PdfImageOptimization.ResampleThreshold.set -> void
+ Broadside.Images.PdfImageOptimization.WithJpegQuality(int? quality) -> Broadside.Images.PdfImageOptimization!
+ Broadside.Images.PdfImageOptimization.WithMaxBitonalResolution(double? dpi) -> Broadside.Images.PdfImageOptimization!
+ Broadside.Images.PdfImageOptimization.WithMaxResolution(double? dpi) -> Broadside.Images.PdfImageOptimization!
+ Broadside.Images.PdfImageOptimization.WithRecompressLossless(bool allow = true) -> Broadside.Images.PdfImageOptimization!
+ Broadside.Images.PdfImageOptimization.WithResampleThreshold(double factor) -> Broadside.Images.PdfImageOptimization!
+ Broadside.Images.PdfImageOptimizationActions
+ Broadside.Images.PdfImageOptimizationActions.None = 0 -> Broadside.Images.PdfImageOptimizationActions
+ Broadside.Images.PdfImageOptimizationActions.Recompress = 2 -> Broadside.Images.PdfImageOptimizationActions
+ Broadside.Images.PdfImageOptimizationActions.Resample = 1 -> Broadside.Images.PdfImageOptimizationActions
+ Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.ColorKeyMask = 5 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.DecodeFailed = 7 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.InlineImage = 2 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.Matte = 6 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.None = 0 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.NotPlaced = 1 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.Unsupported = 4 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.VersionTooLow = 9 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.WithinLimits = 3 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationReason.WouldGrow = 8 -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationResult
+ Broadside.Images.PdfImageOptimizationResult.Actions.get -> Broadside.Images.PdfImageOptimizationActions
+ Broadside.Images.PdfImageOptimizationResult.EffectiveResolution.get -> double?
+ Broadside.Images.PdfImageOptimizationResult.Image.get -> Broadside.Images.PdfImage!
+ Broadside.Images.PdfImageOptimizationResult.OptimizedLength.get -> long
+ Broadside.Images.PdfImageOptimizationResult.OriginalLength.get -> long
+ Broadside.Images.PdfImageOptimizationResult.Placements.get -> int
+ Broadside.Images.PdfImageOptimizationResult.Reason.get -> Broadside.Images.PdfImageOptimizationReason
+ Broadside.Images.PdfImageOptimizationResult.Reference.get -> Broadside.Objects.CosReference?
+ Broadside.Images.PdfImageOptimizationResult.TargetFilter.get -> Broadside.Objects.CosName?
+ Broadside.Images.PdfImageOptimizationResult.TargetHeight.get -> int
+ Broadside.Images.PdfImageOptimizationResult.TargetWidth.get -> int
+ Broadside.Layout.CsvSaveOptions
+ Broadside.Layout.CsvSaveOptions.CsvSaveOptions() -> void
+ Broadside.Layout.CsvSaveOptions.Delimiter.get -> char
+ Broadside.Layout.CsvSaveOptions.IncludeHeader.get -> bool
+ Broadside.Layout.CsvSaveOptions.NewLine.get -> string!
+ Broadside.Layout.CsvSaveOptions.Spans.get -> Broadside.Layout.CsvSpanMode
+ Broadside.Layout.CsvSaveOptions.WithDelimiter(char delimiter) -> Broadside.Layout.CsvSaveOptions!
+ Broadside.Layout.CsvSaveOptions.WithHeader(bool include) -> Broadside.Layout.CsvSaveOptions!
+ Broadside.Layout.CsvSaveOptions.WithNewLine(string! newLine) -> Broadside.Layout.CsvSaveOptions!
+ Broadside.Layout.CsvSaveOptions.WithSpans(Broadside.Layout.CsvSpanMode mode) -> Broadside.Layout.CsvSaveOptions!
+ Broadside.Layout.CsvSpanMode
+ Broadside.Layout.CsvSpanMode.FirstCellOnly = 1 -> Broadside.Layout.CsvSpanMode
+ Broadside.Layout.CsvSpanMode.Repeat = 0 -> Broadside.Layout.CsvSpanMode
+ Broadside.Layout.HtmlFigure
+ Broadside.Layout.HtmlFigure.Image.get -> Broadside.Images.ExtractedImage?
+ Broadside.Layout.HtmlFigure.Page.get -> Broadside.PdfPage!
+ Broadside.Layout.HtmlFigure.Region.get -> Broadside.PdfRectangle
+ Broadside.Layout.HtmlImage
+ Broadside.Layout.HtmlImage.FileName.get -> string!
+ Broadside.Layout.HtmlImage.MediaType.get -> string!
+ Broadside.Layout.HtmlImage.PageIndex.get -> int
+ Broadside.Layout.HtmlImageMode
+ Broadside.Layout.HtmlImageMode.Embedded = 0 -> Broadside.Layout.HtmlImageMode
+ Broadside.Layout.HtmlImageMode.External = 1 -> Broadside.Layout.HtmlImageMode
+ Broadside.Layout.HtmlImageMode.None = 2 -> Broadside.Layout.HtmlImageMode
+ Broadside.Layout.HtmlSaveOptions
+ Broadside.Layout.HtmlSaveOptions.FigureRenderer.get -> System.Func<Broadside.Layout.HtmlFigure!, System.IO.Stream!, bool>?
+ Broadside.Layout.HtmlSaveOptions.Fragment.get -> bool
+ Broadside.Layout.HtmlSaveOptions.HtmlSaveOptions() -> void
+ Broadside.Layout.HtmlSaveOptions.ImageSink.get -> System.Func<Broadside.Layout.HtmlImage!, System.IO.Stream!>?
+ Broadside.Layout.HtmlSaveOptions.Images.get -> Broadside.Layout.HtmlImageMode
+ Broadside.Layout.HtmlSaveOptions.IncludeStyles.get -> bool
+ Broadside.Layout.HtmlSaveOptions.InlineEmphasis.get -> bool
+ Broadside.Layout.HtmlSaveOptions.PageAnchors.get -> bool
+ Broadside.Layout.HtmlSaveOptions.UseFigureRenderer(System.Func<Broadside.Layout.HtmlFigure!, System.IO.Stream!, bool>! renderer) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.HtmlSaveOptions.WithFragment(bool fragment) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.HtmlSaveOptions.WithImageSink(System.Func<Broadside.Layout.HtmlImage!, System.IO.Stream!>! sink) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.HtmlSaveOptions.WithImages(Broadside.Layout.HtmlImageMode mode) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.HtmlSaveOptions.WithInlineEmphasis(bool include) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.HtmlSaveOptions.WithPageAnchors(bool include) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.HtmlSaveOptions.WithStyles(bool include) -> Broadside.Layout.HtmlSaveOptions!
+ Broadside.Layout.LayoutJsonOptions
+ Broadside.Layout.LayoutJsonOptions.IncludeBounds.get -> bool
+ Broadside.Layout.LayoutJsonOptions.Indented.get -> bool
+ Broadside.Layout.LayoutJsonOptions.LayoutJsonOptions() -> void
+ Broadside.Layout.LayoutJsonOptions.WithBounds(bool include) -> Broadside.Layout.LayoutJsonOptions!
+ Broadside.Layout.LayoutJsonOptions.WithIndented(bool indented) -> Broadside.Layout.LayoutJsonOptions!
+ Broadside.Layout.LayoutTable.SaveCsv(System.IO.TextWriter! writer, Broadside.Layout.CsvSaveOptions? options = null) -> void
+ Broadside.Layout.LayoutTable.ToCsv(Broadside.Layout.CsvSaveOptions? options = null) -> string!
+ Broadside.Layout.LayoutTable.ToGrid(Broadside.Layout.CsvSpanMode spans = Broadside.Layout.CsvSpanMode.FirstCellOnly) -> System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<string!>!>!
+ Broadside.Layout.LayoutTree.SaveHtml(System.IO.TextWriter! writer, Broadside.Layout.HtmlSaveOptions? options = null) -> void
+ Broadside.Layout.LayoutTree.SaveJson(System.IO.Stream! stream, Broadside.Layout.LayoutJsonOptions? options = null) -> void
+ Broadside.Layout.LayoutTree.SaveMarkdown(System.IO.TextWriter! writer, Broadside.Layout.MarkdownSaveOptions? options = null) -> void
+ Broadside.Layout.LayoutTree.Tables.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.LayoutTable!>!
+ Broadside.Layout.LayoutTree.ToHtml(Broadside.Layout.HtmlSaveOptions? options = null) -> string!
+ Broadside.Layout.LayoutTree.ToMarkdown(Broadside.Layout.MarkdownSaveOptions? options = null) -> string!
+ Broadside.Layout.MarkdownSaveOptions
+ Broadside.Layout.MarkdownSaveOptions.IncludeImages.get -> bool
+ Broadside.Layout.MarkdownSaveOptions.IncludePageBreaks.get -> bool
+ Broadside.Layout.MarkdownSaveOptions.InlineEmphasis.get -> bool
+ Broadside.Layout.MarkdownSaveOptions.MarkdownSaveOptions() -> void
+ Broadside.Layout.MarkdownSaveOptions.Tables.get -> Broadside.Layout.MarkdownTableStyle
+ Broadside.Layout.MarkdownSaveOptions.WithImages(bool include) -> Broadside.Layout.MarkdownSaveOptions!
+ Broadside.Layout.MarkdownSaveOptions.WithInlineEmphasis(bool include) -> Broadside.Layout.MarkdownSaveOptions!
+ Broadside.Layout.MarkdownSaveOptions.WithPageBreaks(bool include) -> Broadside.Layout.MarkdownSaveOptions!
+ Broadside.Layout.MarkdownSaveOptions.WithTables(Broadside.Layout.MarkdownTableStyle style) -> Broadside.Layout.MarkdownSaveOptions!
+ Broadside.Layout.MarkdownTableStyle
+ Broadside.Layout.MarkdownTableStyle.Html = 1 -> Broadside.Layout.MarkdownTableStyle
+ Broadside.Layout.MarkdownTableStyle.Pipe = 0 -> Broadside.Layout.MarkdownTableStyle
+ Broadside.PdfAConformance.PdfA2a = 7 -> Broadside.PdfAConformance
+ Broadside.PdfAConformance.PdfA3a = 8 -> Broadside.PdfAConformance
+ Broadside.PdfAConformance.PdfA4e = 9 -> Broadside.PdfAConformance
+ Broadside.PdfARuleViolation.Clause.get -> string!
+ Broadside.PdfARuleViolation.Reference.get -> Broadside.Objects.CosReference?
# 838 more in the full diff
```

</details>

<details><summary><code>Broadside.Layout</code>: 174 added, 0 removed</summary>

```diff
+ Broadside.Layout.Flow.Barcode
+ Broadside.Layout.Flow.Barcode.Columns.get -> int
+ Broadside.Layout.Flow.Barcode.Data.get -> string!
+ Broadside.Layout.Flow.Barcode.HumanReadableText.get -> string?
+ Broadside.Layout.Flow.Barcode.IsDark(int column, int row) -> bool
+ Broadside.Layout.Flow.Barcode.IsLinear.get -> bool
+ Broadside.Layout.Flow.Barcode.Kind.get -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.Barcode.QuietZone.get -> int
+ Broadside.Layout.Flow.Barcode.Rows.get -> int
+ Broadside.Layout.Flow.BarcodeCanvasExtensions
+ Broadside.Layout.Flow.BarcodeCanvasExtensions.extension(Broadside.Graphics.PdfCanvas!)
+ Broadside.Layout.Flow.BarcodeCanvasExtensions.extension(Broadside.Graphics.PdfCanvas!).DrawBarcode(Broadside.Layout.Flow.Barcode! barcode, Broadside.PdfRectangle box, Broadside.Layout.Flow.BarcodeOptions? options = null) -> void
+ Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.Code128 = 0 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.Code39 = 2 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.DataMatrix = 6 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.Ean13 = 3 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.Gs1128 = 1 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.Pdf417 = 7 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.QrCode = 5 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeKind.UpcA = 4 -> Broadside.Layout.Flow.BarcodeKind
+ Broadside.Layout.Flow.BarcodeOptions
+ Broadside.Layout.Flow.BarcodeOptions.Background.get -> Broadside.Graphics.PdfColor?
+ Broadside.Layout.Flow.BarcodeOptions.BarcodeOptions() -> void
+ Broadside.Layout.Flow.BarcodeOptions.Font.get -> Broadside.Fonts.PdfCanvasFont?
+ Broadside.Layout.Flow.BarcodeOptions.FontSize.get -> double
+ Broadside.Layout.Flow.BarcodeOptions.Foreground.get -> Broadside.Graphics.PdfColor
+ Broadside.Layout.Flow.BarcodeOptions.IncludeQuietZone.get -> bool
+ Broadside.Layout.Flow.BarcodeOptions.ShowText.get -> bool
+ Broadside.Layout.Flow.BarcodeOptions.WithBackground(Broadside.Graphics.PdfColor? color) -> Broadside.Layout.Flow.BarcodeOptions!
+ Broadside.Layout.Flow.BarcodeOptions.WithFont(Broadside.Fonts.PdfCanvasFont! font, double size) -> Broadside.Layout.Flow.BarcodeOptions!
+ Broadside.Layout.Flow.BarcodeOptions.WithForeground(Broadside.Graphics.PdfColor color) -> Broadside.Layout.Flow.BarcodeOptions!
+ Broadside.Layout.Flow.BarcodeOptions.WithQuietZone(bool include) -> Broadside.Layout.Flow.BarcodeOptions!
+ Broadside.Layout.Flow.BarcodeOptions.WithText(bool show) -> Broadside.Layout.Flow.BarcodeOptions!
+ Broadside.Layout.Flow.ContainerBuilder.Barcode(Broadside.Layout.Flow.Barcode! barcode, Broadside.Layout.Flow.Length width, Broadside.Layout.Flow.Length height, string? alternateText = null, Broadside.Layout.Flow.BarcodeOptions? options = null) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.ContainerBuilder.Float(Broadside.Layout.Flow.FloatSide side, Broadside.Layout.Flow.Length width, System.Action<Broadside.Layout.Flow.ContainerBuilder>! build) -> Broadside.Layout.Flow.FloatElement
+ Broadside.Layout.Flow.ContainerBuilder.Grid(System.Action<Broadside.Layout.Flow.GridBuilder>! build) -> Broadside.Layout.Flow.GridElement
+ Broadside.Layout.Flow.ContainerBuilder.Markdown(string! markdown, Broadside.Layout.Flow.MarkdownOptions? options = null) -> void
+ Broadside.Layout.Flow.ContainerBuilder.Svg(Broadside.Layout.Flow.ImageSource! source, string! alternateText, Broadside.Layout.Flow.Length? width = null, Broadside.Layout.Flow.Length? height = null) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DocumentBuilder.WithFootnotes(Broadside.Layout.Flow.FootnoteStyle! style) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithHyphenation(Broadside.Layout.Flow.Hyphenation! hyphenation) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.FloatBlock
+ Broadside.Layout.Flow.FloatBlock.Blocks.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FlowBlock!>!
+ Broadside.Layout.Flow.FloatBlock.FloatBlock(Broadside.Layout.Flow.FloatSide side, double width, params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowBlock!>! blocks) -> void
+ Broadside.Layout.Flow.FloatBlock.Gap.get -> double
+ Broadside.Layout.Flow.FloatBlock.Gap.init -> void
+ Broadside.Layout.Flow.FloatBlock.Side.get -> Broadside.Layout.Flow.FloatSide
+ Broadside.Layout.Flow.FloatBlock.Width.get -> double
+ Broadside.Layout.Flow.FloatElement
+ Broadside.Layout.Flow.FloatElement.FloatElement() -> void
+ Broadside.Layout.Flow.FloatElement.Gap(Broadside.Layout.Flow.Length gap) -> Broadside.Layout.Flow.FloatElement
+ Broadside.Layout.Flow.FloatElement.KeepWithNext() -> Broadside.Layout.Flow.FloatElement
+ Broadside.Layout.Flow.FloatSide
+ Broadside.Layout.Flow.FloatSide.Left = 0 -> Broadside.Layout.Flow.FloatSide
+ Broadside.Layout.Flow.FloatSide.Right = 1 -> Broadside.Layout.Flow.FloatSide
+ Broadside.Layout.Flow.FlowDocument.Footnotes.get -> Broadside.Layout.Flow.FootnoteStyle!
+ Broadside.Layout.Flow.FlowDocument.Footnotes.set -> void
+ Broadside.Layout.Flow.FlowWritingMode
+ Broadside.Layout.Flow.FlowWritingMode.HorizontalTopToBottom = 0 -> Broadside.Layout.Flow.FlowWritingMode
+ Broadside.Layout.Flow.FlowWritingMode.VerticalRightToLeft = 1 -> Broadside.Layout.Flow.FlowWritingMode
+ Broadside.Layout.Flow.Footnote
+ Broadside.Layout.Flow.Footnote.Blocks.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FlowBlock!>!
+ Broadside.Layout.Flow.Footnote.Footnote(params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowBlock!>! blocks) -> void
+ Broadside.Layout.Flow.Footnote.Footnote(string! text, Broadside.Layout.Flow.ParagraphStyle! style) -> void
+ Broadside.Layout.Flow.Footnote.Id.get -> string?
+ Broadside.Layout.Flow.Footnote.Id.init -> void
+ Broadside.Layout.Flow.Footnote.Style.get -> Broadside.Layout.Flow.TextStyle?
+ Broadside.Layout.Flow.Footnote.Style.init -> void
+ Broadside.Layout.Flow.FootnoteStyle
+ Broadside.Layout.Flow.FootnoteStyle.Numbering.get -> Broadside.Layout.Flow.ListNumbering
+ Broadside.Layout.Flow.FootnoteStyle.RestartEachPage.get -> bool
+ Broadside.Layout.Flow.FootnoteStyle.Separator.get -> Broadside.Layout.Flow.Length
+ Broadside.Layout.Flow.FootnoteStyle.WithNumbering(Broadside.Layout.Flow.ListNumbering numbering) -> Broadside.Layout.Flow.FootnoteStyle!
+ Broadside.Layout.Flow.FootnoteStyle.WithRestartEachPage(bool restart) -> Broadside.Layout.Flow.FootnoteStyle!
+ Broadside.Layout.Flow.FootnoteStyle.WithSeparator(Broadside.Layout.Flow.Length width) -> Broadside.Layout.Flow.FootnoteStyle!
+ Broadside.Layout.Flow.GridBlock
+ Broadside.Layout.Flow.GridBlock.Cells.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.GridCell!>!
+ Broadside.Layout.Flow.GridBlock.ColumnGap.get -> double
+ Broadside.Layout.Flow.GridBlock.ColumnGap.init -> void
+ Broadside.Layout.Flow.GridBlock.Columns.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.ColumnWidth>!
+ Broadside.Layout.Flow.GridBlock.GridBlock(System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.ColumnWidth>! columns, params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.GridCell!>! cells) -> void
+ Broadside.Layout.Flow.GridBlock.RowCount.get -> int
+ Broadside.Layout.Flow.GridBlock.RowGap.get -> double
+ Broadside.Layout.Flow.GridBlock.RowGap.init -> void
+ Broadside.Layout.Flow.GridBlock.SpaceAfter.get -> double
+ Broadside.Layout.Flow.GridBlock.SpaceAfter.init -> void
+ Broadside.Layout.Flow.GridBlock.SpaceBefore.get -> double
+ Broadside.Layout.Flow.GridBlock.SpaceBefore.init -> void
+ Broadside.Layout.Flow.GridBuilder
+ Broadside.Layout.Flow.GridBuilder.Cell(int row, int column, System.Action<Broadside.Layout.Flow.ContainerBuilder>! build, int rowSpan = 1, int columnSpan = 1) -> void
+ Broadside.Layout.Flow.GridBuilder.Columns(params System.ReadOnlySpan<Broadside.Layout.Flow.ColumnWidth> columns) -> void
+ Broadside.Layout.Flow.GridBuilder.Gap(Broadside.Layout.Flow.Length rowGap, Broadside.Layout.Flow.Length columnGap) -> void
+ Broadside.Layout.Flow.GridBuilder.GridBuilder() -> void
+ Broadside.Layout.Flow.GridCell
+ Broadside.Layout.Flow.GridCell.Blocks.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FlowBlock!>!
+ Broadside.Layout.Flow.GridCell.Column.get -> int
+ Broadside.Layout.Flow.GridCell.ColumnSpan.get -> int
+ Broadside.Layout.Flow.GridCell.ColumnSpan.init -> void
+ Broadside.Layout.Flow.GridCell.GridCell(int row, int column, params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowBlock!>! blocks) -> void
+ Broadside.Layout.Flow.GridCell.Row.get -> int
+ Broadside.Layout.Flow.GridCell.RowSpan.get -> int
+ Broadside.Layout.Flow.GridCell.RowSpan.init -> void
+ Broadside.Layout.Flow.GridElement
+ Broadside.Layout.Flow.GridElement.GridElement() -> void
+ Broadside.Layout.Flow.GridElement.KeepTogether() -> Broadside.Layout.Flow.GridElement
+ Broadside.Layout.Flow.GridElement.KeepWithNext() -> Broadside.Layout.Flow.GridElement
+ Broadside.Layout.Flow.GridElement.SpaceAfter(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.GridElement
+ Broadside.Layout.Flow.GridElement.SpaceBefore(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.GridElement
+ Broadside.Layout.Flow.GroupElement.Hyphenate(bool enabled = true) -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.Hyphenation
+ Broadside.Layout.Flow.Hyphenation.Find(string? language) -> Broadside.Layout.Flow.Hyphenator?
+ Broadside.Layout.Flow.Hyphenation.Languages.get -> System.Collections.Generic.IReadOnlyCollection<string!>!
+ Broadside.Layout.Flow.Hyphenation.MaxConsecutiveLines.get -> int
+ Broadside.Layout.Flow.Hyphenation.MinWordLength.get -> int
+ Broadside.Layout.Flow.Hyphenation.WithHyphenator(string! language, Broadside.Layout.Flow.Hyphenator! hyphenator) -> Broadside.Layout.Flow.Hyphenation!
+ Broadside.Layout.Flow.Hyphenation.WithHyphenator(string! language, System.Func<Broadside.Layout.Flow.Hyphenator!>! load) -> Broadside.Layout.Flow.Hyphenation!
+ Broadside.Layout.Flow.Hyphenation.WithMaxConsecutiveLines(int lines) -> Broadside.Layout.Flow.Hyphenation!
+ Broadside.Layout.Flow.Hyphenation.WithMinWordLength(int characters) -> Broadside.Layout.Flow.Hyphenation!
+ Broadside.Layout.Flow.Hyphenator
+ Broadside.Layout.Flow.Hyphenator.ExceptionCount.get -> int
+ Broadside.Layout.Flow.Hyphenator.FindHyphenationPoints(System.ReadOnlySpan<char> word, System.Span<bool> points) -> void
+ Broadside.Layout.Flow.Hyphenator.Language.get -> string!
+ Broadside.Layout.Flow.Hyphenator.LeftMin.get -> int
+ Broadside.Layout.Flow.Hyphenator.PatternCount.get -> int
+ Broadside.Layout.Flow.Hyphenator.RightMin.get -> int
+ Broadside.Layout.Flow.Hyphenator.Save(System.IO.Stream! stream) -> void
+ Broadside.Layout.Flow.Hyphenator.WithLanguage(string! language) -> Broadside.Layout.Flow.Hyphenator!
+ Broadside.Layout.Flow.Hyphenator.WithLeftMin(int characters) -> Broadside.Layout.Flow.Hyphenator!
+ Broadside.Layout.Flow.Hyphenator.WithRightMin(int characters) -> Broadside.Layout.Flow.Hyphenator!
+ Broadside.Layout.Flow.MarkdownOptions
+ Broadside.Layout.Flow.MarkdownOptions.BaseDirectory.get -> string?
+ Broadside.Layout.Flow.MarkdownOptions.GitHubExtensions.get -> bool
+ Broadside.Layout.Flow.MarkdownOptions.ImageResolver.get -> System.Func<string!, Broadside.Layout.Flow.ImageSource?>?
+ Broadside.Layout.Flow.MarkdownOptions.MarkdownOptions() -> void
+ Broadside.Layout.Flow.MarkdownOptions.WithBaseDirectory(string? directory) -> Broadside.Layout.Flow.MarkdownOptions!
+ Broadside.Layout.Flow.MarkdownOptions.WithGitHubExtensions(bool enabled) -> Broadside.Layout.Flow.MarkdownOptions!
+ Broadside.Layout.Flow.MarkdownOptions.WithImageResolver(System.Func<string!, Broadside.Layout.Flow.ImageSource?>? resolver) -> Broadside.Layout.Flow.MarkdownOptions!
+ Broadside.Layout.Flow.PageTemplate.WritingMode.get -> Broadside.Layout.Flow.FlowWritingMode
+ Broadside.Layout.Flow.PageTemplate.WritingMode.init -> void
+ Broadside.Layout.Flow.ParagraphElement.Hyphenate(bool enabled = true) -> Broadside.Layout.Flow.ParagraphElement
+ Broadside.Layout.Flow.ParagraphStyle.Hyphenation.get -> Broadside.Layout.Flow.Hyphenation?
+ Broadside.Layout.Flow.ParagraphStyle.WithHyphenation(Broadside.Layout.Flow.Hyphenation? hyphenation) -> Broadside.Layout.Flow.ParagraphStyle!
+ Broadside.Layout.Flow.PdfDocumentMarkdownExtensions
+ Broadside.Layout.Flow.PdfDocumentMarkdownExtensions.extension(Broadside.PdfDocument!)
+ Broadside.Layout.Flow.QrErrorCorrection
+ Broadside.Layout.Flow.QrErrorCorrection.High = 3 -> Broadside.Layout.Flow.QrErrorCorrection
+ Broadside.Layout.Flow.QrErrorCorrection.Low = 0 -> Broadside.Layout.Flow.QrErrorCorrection
+ Broadside.Layout.Flow.QrErrorCorrection.Medium = 1 -> Broadside.Layout.Flow.QrErrorCorrection
+ Broadside.Layout.Flow.QrErrorCorrection.Quartile = 2 -> Broadside.Layout.Flow.QrErrorCorrection
+ Broadside.Layout.Flow.SectionBuilder.WritingMode(Broadside.Layout.Flow.FlowWritingMode mode) -> Broadside.Layout.Flow.SectionBuilder
+ Broadside.Layout.Flow.SpanElement.Upright() -> Broadside.Layout.Flow.SpanElement
+ Broadside.Layout.Flow.Style.Hyphenation.get -> Broadside.Layout.Flow.Hyphenation?
+ Broadside.Layout.Flow.Style.Hyphenation.init -> void
+ Broadside.Layout.Flow.TextBuilder.Footnote(System.Action<Broadside.Layout.Flow.ContainerBuilder>! note) -> Broadside.Layout.Flow.SpanElement
+ Broadside.Layout.Flow.TextBuilder.Footnote(string! note) -> Broadside.Layout.Flow.SpanElement
+ Broadside.Layout.Flow.TextRun.Upright.get -> bool
+ Broadside.Layout.Flow.TextRun.Upright.init -> void
+ static Broadside.Layout.Flow.Barcode.Code128(string! data) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.Code39(string! data, bool checkDigit = false) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.DataMatrix(string! data) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.Ean13(string! digits) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.Gs1128(string! data) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.Pdf417(string! data, int errorCorrectionLevel = 2) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.QrCode(System.ReadOnlySpan<byte> data) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.QrCode(System.ReadOnlySpan<byte> data, Broadside.Layout.Flow.QrErrorCorrection level) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.QrCode(string! data) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.QrCode(string! data, Broadside.Layout.Flow.QrErrorCorrection level) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.Barcode.UpcA(string! digits) -> Broadside.Layout.Flow.Barcode!
+ static Broadside.Layout.Flow.FootnoteStyle.Default.get -> Broadside.Layout.Flow.FootnoteStyle!
+ static Broadside.Layout.Flow.Hyphenation.None.get -> Broadside.Layout.Flow.Hyphenation!
+ static Broadside.Layout.Flow.Hyphenator.FromPatterns(string! language, System.IO.TextReader! patterns, System.IO.TextReader? exceptions = null) -> Broadside.Layout.Flow.Hyphenator!
+ static Broadside.Layout.Flow.Hyphenator.Open(System.IO.Stream! stream) -> Broadside.Layout.Flow.Hyphenator!
+ static Broadside.Layout.Flow.Hyphenator.Open(System.ReadOnlySpan<byte> data) -> Broadside.Layout.Flow.Hyphenator!
+ static Broadside.Layout.Flow.PdfDocumentMarkdownExtensions.extension(Broadside.PdfDocument!).CreateFromMarkdown(string! markdown, Broadside.Layout.Flow.MarkdownOptions? options = null, System.Action<Broadside.Layout.Flow.DocumentBuilder>? configure = null) -> Broadside.PdfDocument!
```

</details>

<details><summary><code>Broadside.Layout.Hyphenation</code>: 4 added, 0 removed</summary>

```diff
+ Broadside.Layout.Flow.HyphenationPatterns
+ static Broadside.Layout.Flow.HyphenationPatterns.Default.get -> Broadside.Layout.Flow.Hyphenation!
+ static Broadside.Layout.Flow.HyphenationPatterns.For(string! language) -> Broadside.Layout.Flow.Hyphenator?
+ static Broadside.Layout.Flow.HyphenationPatterns.Languages.get -> System.Collections.Generic.IReadOnlyList<string!>!
```

</details>

<details><summary><code>Broadside.Rendering</code>: 161 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Binarization
+ Broadside.Rendering.Binarization.FloydSteinberg = 1 -> Broadside.Rendering.Binarization
+ Broadside.Rendering.Binarization.Threshold = 0 -> Broadside.Rendering.Binarization
+ Broadside.Rendering.Bitmap.SaveBmp(System.IO.Stream! stream) -> void
+ Broadside.Rendering.Bitmap.SaveBmp(string! path) -> void
+ Broadside.Rendering.Bitmap.SaveGif(System.IO.Stream! stream) -> void
+ Broadside.Rendering.Bitmap.SaveGif(string! path) -> void
+ Broadside.Rendering.Bitmap.SaveTiff(System.IO.Stream! stream) -> void
+ Broadside.Rendering.Bitmap.SaveTiff(System.IO.Stream! stream, Broadside.Rendering.TiffOptions? options) -> void
+ Broadside.Rendering.Bitmap.SaveTiff(string! path) -> void
+ Broadside.Rendering.Bitmap.SaveTiff(string! path, Broadside.Rendering.TiffOptions? options) -> void
+ Broadside.Rendering.ColorFilter.Grayscale = 2 -> Broadside.Rendering.ColorFilter
+ Broadside.Rendering.HtmlRenderingExtensions
+ Broadside.Rendering.PdfDocumentTiffExtensions
+ Broadside.Rendering.PdfDocumentTiffExtensions.extension(Broadside.PdfDocument!)
+ Broadside.Rendering.PdfDocumentTiffExtensions.extension(Broadside.PdfDocument!).SaveTiff(System.IO.Stream! stream, Broadside.Rendering.RenderOptions? render = null, Broadside.Rendering.TiffOptions? tiff = null) -> void
+ Broadside.Rendering.PdfPageSvgExtensions
+ Broadside.Rendering.PdfPageSvgExtensions.extension(Broadside.PdfPage!)
+ Broadside.Rendering.PdfPageSvgExtensions.extension(Broadside.PdfPage!).SaveSvg(System.IO.Stream! stream) -> void
+ Broadside.Rendering.PdfPageSvgExtensions.extension(Broadside.PdfPage!).SaveSvg(System.IO.Stream! stream, Broadside.Rendering.SvgOptions? options) -> void
+ Broadside.Rendering.PdfPageSvgExtensions.extension(Broadside.PdfPage!).SaveSvg(string! path) -> void
+ Broadside.Rendering.PdfPageSvgExtensions.extension(Broadside.PdfPage!).SaveSvg(string! path, Broadside.Rendering.SvgOptions? options) -> void
+ Broadside.Rendering.PdfThumbnailExtensions
+ Broadside.Rendering.SvgBackend
+ Broadside.Rendering.SvgBackend.BeginAnnotation(in Broadside.Rendering.DisplayAnnotation annotation) -> void
+ Broadside.Rendering.SvgBackend.Complete() -> void
+ Broadside.Rendering.SvgBackend.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
+ Broadside.Rendering.SvgBackend.Dispose() -> void
+ Broadside.Rendering.SvgBackend.DrawGlyphs(in Broadside.Rendering.GlyphRun run) -> void
+ Broadside.Rendering.SvgBackend.DrawGroup(in Broadside.Rendering.DisplayGroup group) -> void
+ Broadside.Rendering.SvgBackend.DrawImage(Broadside.Rendering.DisplayImage! image, Broadside.Graphics.PdfDefaultColorSpaces! defaultColorSpaces, Broadside.Graphics.ColorConversion conversion) -> void
+ Broadside.Rendering.SvgBackend.DrawShading(in Broadside.Rendering.DisplayShading shading) -> void
+ Broadside.Rendering.SvgBackend.EndAnnotation() -> void
+ Broadside.Rendering.SvgBackend.FillImageMask(Broadside.Rendering.DisplayImageMask! mask, in Broadside.Rendering.DisplayColor color) -> void
+ Broadside.Rendering.SvgBackend.FillPath(Broadside.Graphics.PathView path, Broadside.Graphics.FillRule rule, in Broadside.Rendering.DisplayColor color) -> void
+ Broadside.Rendering.SvgBackend.FillPathWithShading(Broadside.Graphics.PathView path, Broadside.Graphics.FillRule rule, in Broadside.Rendering.DisplayShading shading) -> void
+ Broadside.Rendering.SvgBackend.FillPathWithTilingPattern(Broadside.Graphics.PathView path, Broadside.Graphics.FillRule rule, in Broadside.Rendering.DisplayTilingPattern pattern) -> void
+ Broadside.Rendering.SvgBackend.IntersectClip(Broadside.Graphics.PathView path, Broadside.Graphics.FillRule rule) -> void
+ Broadside.Rendering.SvgBackend.RestoreState() -> void
+ Broadside.Rendering.SvgBackend.SaveState() -> void
+ Broadside.Rendering.SvgBackend.SetCompositing(double strokeAlpha, double fillAlpha, Broadside.Graphics.BlendMode blendMode) -> void
+ Broadside.Rendering.SvgBackend.SetDeviceParameters(in Broadside.Rendering.DisplayDeviceParameters parameters) -> void
+ Broadside.Rendering.SvgBackend.SetSoftMask(in Broadside.Rendering.DisplaySoftMask mask) -> void
+ Broadside.Rendering.SvgBackend.SetTransform(in Broadside.Graphics.Matrix transform) -> void
+ Broadside.Rendering.SvgBackend.StrokePath(Broadside.Graphics.PathView path, in Broadside.Rendering.StrokeStyle style, in Broadside.Rendering.DisplayColor color) -> void
+ Broadside.Rendering.SvgBackend.StrokePathWithShading(Broadside.Graphics.PathView path, in Broadside.Rendering.StrokeStyle style, in Broadside.Rendering.DisplayShading shading) -> void
+ Broadside.Rendering.SvgBackend.StrokePathWithTilingPattern(Broadside.Graphics.PathView path, in Broadside.Rendering.StrokeStyle style, in Broadside.Rendering.DisplayTilingPattern pattern) -> void
+ Broadside.Rendering.SvgBackend.SvgBackend(System.IO.TextWriter! writer, Broadside.PdfDocument! document, Broadside.PdfRectangle pageBox, Broadside.Rendering.SvgOptions? options = null) -> void
+ Broadside.Rendering.SvgBackend.WriteSelectableText(Broadside.Rendering.HitTestIndex! text) -> void
+ Broadside.Rendering.SvgOptions
+ Broadside.Rendering.SvgOptions.EmbedImages.get -> bool
+ Broadside.Rendering.SvgOptions.ImageHref.get -> System.Func<int, string!, string!>?
+ Broadside.Rendering.SvgOptions.ImageSink.get -> System.Func<int, string!, System.IO.Stream!>?
+ Broadside.Rendering.SvgOptions.Intent.get -> Broadside.Rendering.DisplayIntent
+ Broadside.Rendering.SvgOptions.Layers.get -> Broadside.Rendering.DisplayLayers
+ Broadside.Rendering.SvgOptions.Precision.get -> int
+ Broadside.Rendering.SvgOptions.RasterDpi.get -> double
+ Broadside.Rendering.SvgOptions.SvgOptions() -> void
+ Broadside.Rendering.SvgOptions.Text.get -> Broadside.Rendering.SvgTextMode
+ Broadside.Rendering.SvgOptions.TransparentBackground.get -> bool
+ Broadside.Rendering.SvgOptions.WithEmbeddedImages(bool embed) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithImageSink(System.Func<int, string!, System.IO.Stream!>! sink, System.Func<int, string!, string!>? href = null) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithIntent(Broadside.Rendering.DisplayIntent intent) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithLayers(Broadside.Rendering.DisplayLayers layers) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithPrecision(int decimals) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithRasterDpi(double dpi) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithText(Broadside.Rendering.SvgTextMode mode) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgOptions.WithTransparentBackground(bool transparent) -> Broadside.Rendering.SvgOptions!
+ Broadside.Rendering.SvgTextMode
+ Broadside.Rendering.SvgTextMode.Paths = 0 -> Broadside.Rendering.SvgTextMode
+ Broadside.Rendering.SvgTextMode.PathsWithSelectableText = 1 -> Broadside.Rendering.SvgTextMode
+ Broadside.Rendering.ThumbnailWritingOptions
+ Broadside.Rendering.ThumbnailWritingOptions.Compression.get -> Broadside.Images.PdfImageCompression
+ Broadside.Rendering.ThumbnailWritingOptions.Compression.set -> void
+ Broadside.Rendering.ThumbnailWritingOptions.Grayscale.get -> bool
+ Broadside.Rendering.ThumbnailWritingOptions.Grayscale.set -> void
+ Broadside.Rendering.ThumbnailWritingOptions.MaxSize.get -> int
+ Broadside.Rendering.ThumbnailWritingOptions.MaxSize.set -> void
+ Broadside.Rendering.ThumbnailWritingOptions.Quality.get -> int
+ Broadside.Rendering.ThumbnailWritingOptions.Quality.set -> void
+ Broadside.Rendering.ThumbnailWritingOptions.ThumbnailWritingOptions() -> void
+ Broadside.Rendering.ThumbnailWritingOptions.WithCompression(Broadside.Images.PdfImageCompression compression) -> Broadside.Rendering.ThumbnailWritingOptions!
+ Broadside.Rendering.ThumbnailWritingOptions.WithGrayscale(bool grayscale) -> Broadside.Rendering.ThumbnailWritingOptions!
+ Broadside.Rendering.ThumbnailWritingOptions.WithMaxSize(int maxSize) -> Broadside.Rendering.ThumbnailWritingOptions!
+ Broadside.Rendering.ThumbnailWritingOptions.WithQuality(int quality) -> Broadside.Rendering.ThumbnailWritingOptions!
+ Broadside.Rendering.TiffColor
+ Broadside.Rendering.TiffColor.Bitonal = 2 -> Broadside.Rendering.TiffColor
+ Broadside.Rendering.TiffColor.Gray = 1 -> Broadside.Rendering.TiffColor
+ Broadside.Rendering.TiffColor.Rgb = 0 -> Broadside.Rendering.TiffColor
+ Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffCompression.CcittGroup4 = 4 -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffCompression.Deflate = 2 -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffCompression.Jpeg = 5 -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffCompression.Lzw = 1 -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffCompression.None = 0 -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffCompression.PackBits = 3 -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffOptions
+ Broadside.Rendering.TiffOptions.Alpha.get -> bool
+ Broadside.Rendering.TiffOptions.Alpha.set -> void
+ Broadside.Rendering.TiffOptions.Binarization.get -> Broadside.Rendering.Binarization
+ Broadside.Rendering.TiffOptions.Binarization.set -> void
+ Broadside.Rendering.TiffOptions.Color.get -> Broadside.Rendering.TiffColor
+ Broadside.Rendering.TiffOptions.Color.set -> void
+ Broadside.Rendering.TiffOptions.Compression.get -> Broadside.Rendering.TiffCompression
+ Broadside.Rendering.TiffOptions.Compression.set -> void
+ Broadside.Rendering.TiffOptions.Dpi.get -> double
+ Broadside.Rendering.TiffOptions.Dpi.set -> void
+ Broadside.Rendering.TiffOptions.Threshold.get -> byte
+ Broadside.Rendering.TiffOptions.Threshold.set -> void
+ Broadside.Rendering.TiffOptions.TiffOptions() -> void
+ Broadside.Rendering.TiffOptions.WithAlpha(bool alpha) -> Broadside.Rendering.TiffOptions!
+ Broadside.Rendering.TiffOptions.WithBinarization(Broadside.Rendering.Binarization method) -> Broadside.Rendering.TiffOptions!
+ Broadside.Rendering.TiffOptions.WithColor(Broadside.Rendering.TiffColor color) -> Broadside.Rendering.TiffOptions!
+ Broadside.Rendering.TiffOptions.WithCompression(Broadside.Rendering.TiffCompression compression) -> Broadside.Rendering.TiffOptions!
+ Broadside.Rendering.TiffOptions.WithDpi(double dpi) -> Broadside.Rendering.TiffOptions!
+ Broadside.Rendering.TiffOptions.WithThreshold(byte threshold) -> Broadside.Rendering.TiffOptions!
+ Broadside.Rendering.TiffWriter
+ Broadside.Rendering.TiffWriter.AddPage(Broadside.Rendering.Bitmap! bitmap) -> void
+ Broadside.Rendering.TiffWriter.Complete() -> void
+ Broadside.Rendering.TiffWriter.Dispose() -> void
+ Broadside.Rendering.TiffWriter.PageCount.get -> int
+ Broadside.Rendering.TiffWriter.TiffWriter(System.IO.Stream! stream, Broadside.Rendering.TiffOptions? options = null) -> void
+ Broadside.Rendering.VisualAlignment
+ Broadside.Rendering.VisualAlignment.Center = 1 -> Broadside.Rendering.VisualAlignment
+ Broadside.Rendering.VisualAlignment.TopLeft = 0 -> Broadside.Rendering.VisualAlignment
+ Broadside.Rendering.VisualComparison
+ Broadside.Rendering.VisualComparison.ChangedFraction.get -> double
+ Broadside.Rendering.VisualComparison.ChangedRegions.get -> System.Collections.Generic.IReadOnlyList<Broadside.PdfRectangle>!
+ Broadside.Rendering.VisualComparison.Difference.get -> Broadside.Rendering.Bitmap!
+ Broadside.Rendering.VisualComparison.Dispose() -> void
+ Broadside.Rendering.VisualComparison.Overlay.get -> Broadside.Rendering.Bitmap!
+ Broadside.Rendering.VisualComparisonOptions
+ Broadside.Rendering.VisualComparisonOptions.Alignment.get -> Broadside.Rendering.VisualAlignment
+ Broadside.Rendering.VisualComparisonOptions.Alignment.set -> void
+ Broadside.Rendering.VisualComparisonOptions.Dpi.get -> double
+ Broadside.Rendering.VisualComparisonOptions.Dpi.set -> void
+ Broadside.Rendering.VisualComparisonOptions.MinRegionArea.get -> int
+ Broadside.Rendering.VisualComparisonOptions.MinRegionArea.set -> void
+ Broadside.Rendering.VisualComparisonOptions.Tolerance.get -> int
+ Broadside.Rendering.VisualComparisonOptions.Tolerance.set -> void
+ Broadside.Rendering.VisualComparisonOptions.VisualComparisonOptions() -> void
+ Broadside.Rendering.VisualComparisonOptions.WithAlignment(Broadside.Rendering.VisualAlignment alignment) -> Broadside.Rendering.VisualComparisonOptions!
+ Broadside.Rendering.VisualComparisonOptions.WithDpi(double dpi) -> Broadside.Rendering.VisualComparisonOptions!
+ Broadside.Rendering.VisualComparisonOptions.WithMinRegionArea(int pixels) -> Broadside.Rendering.VisualComparisonOptions!
+ Broadside.Rendering.VisualComparisonOptions.WithTolerance(int levels) -> Broadside.Rendering.VisualComparisonOptions!
+ const Broadside.Rendering.SvgBackend.RasterFallbackCode = "SvgRasterFallback" -> string!
+ const Broadside.Rendering.SvgOptions.DefaultPrecision = 3 -> int
+ const Broadside.Rendering.SvgOptions.DefaultRasterDpi = 144 -> double
+ const Broadside.Rendering.ThumbnailWritingOptions.DefaultMaxSize = 128 -> int
+ const Broadside.Rendering.ThumbnailWritingOptions.MaxMaxSize = 1024 -> int
+ const Broadside.Rendering.ThumbnailWritingOptions.MinMaxSize = 8 -> int
+ const Broadside.Rendering.TiffOptions.DefaultDpi = 72 -> double
+ const Broadside.Rendering.TiffOptions.DefaultThreshold = 128 -> byte
+ const Broadside.Rendering.TiffOptions.MaxDpi = 1000000 -> double
+ const Broadside.Rendering.VisualComparisonOptions.DefaultDpi = 96 -> double
+ const Broadside.Rendering.VisualComparisonOptions.DefaultMinRegionArea = 16 -> int
+ const Broadside.Rendering.VisualComparisonOptions.DefaultTolerance = 16 -> int
+ static Broadside.Rendering.HtmlRenderingExtensions.UseFigureRasterizer(this Broadside.Layout.HtmlSaveOptions! options) -> Broadside.Layout.HtmlSaveOptions!
+ static Broadside.Rendering.PdfThumbnailExtensions.CreateThumbnail(this Broadside.PdfPage! page, Broadside.Rendering.ThumbnailWritingOptions? options = null) -> void
+ static Broadside.Rendering.PdfThumbnailExtensions.CreateThumbnails(this Broadside.PdfDocument! document, Broadside.Rendering.ThumbnailWritingOptions? options = null, System.Range? pages = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> int
+ static Broadside.Rendering.VisualComparison.Compare(Broadside.PdfPage! oldPage, Broadside.PdfPage! newPage, Broadside.Rendering.VisualComparisonOptions? options = null) -> Broadside.Rendering.VisualComparison!
```

</details>

<details><summary><code>Broadside.Signatures.TrustedLists</code>: 19 added, 0 removed</summary>

```diff
+ Broadside.Signatures.PdfTrustedListOptions
+ Broadside.Signatures.PdfTrustedListOptions.LotlLocation.get -> System.Uri!
+ Broadside.Signatures.PdfTrustedListOptions.LotlLocation.set -> void
+ Broadside.Signatures.PdfTrustedListOptions.LotlSigningCertificateDigests.get -> System.Collections.Generic.IReadOnlyList<string!>?
+ Broadside.Signatures.PdfTrustedListOptions.LotlSigningCertificateDigests.set -> void
+ Broadside.Signatures.PdfTrustedListOptions.LotlSigningCertificates.get -> System.Collections.Generic.IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2!>?
+ Broadside.Signatures.PdfTrustedListOptions.LotlSigningCertificates.set -> void
+ Broadside.Signatures.PdfTrustedListOptions.PdfTrustedListOptions() -> void
+ Broadside.Signatures.PdfTrustedListOptions.Territories.get -> System.Collections.Generic.IReadOnlyList<string!>?
+ Broadside.Signatures.PdfTrustedListOptions.Territories.set -> void
+ Broadside.Signatures.PdfTrustedListOptions.WithLotlLocation(System.Uri! location) -> Broadside.Signatures.PdfTrustedListOptions!
+ Broadside.Signatures.PdfTrustedListOptions.WithLotlSigningCertificateDigests(params System.Collections.Generic.IEnumerable<string!>! sha256Digests) -> Broadside.Signatures.PdfTrustedListOptions!
+ Broadside.Signatures.PdfTrustedListOptions.WithLotlSigningCertificates(params System.Collections.Generic.IEnumerable<System.Security.Cryptography.X509Certificates.X509Certificate2!>! certificates) -> Broadside.Signatures.PdfTrustedListOptions!
+ Broadside.Signatures.PdfTrustedListOptions.WithTerritories(params System.Collections.Generic.IEnumerable<string!>! codes) -> Broadside.Signatures.PdfTrustedListOptions!
+ Broadside.Signatures.PdfTrustedLists
+ static Broadside.Signatures.PdfTrustedLists.OpenEuAsync(System.Net.Http.HttpClient! httpClient, Broadside.Signatures.PdfTrustedListOptions? options = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Signatures.PdfTrustedList!>!
+ static Broadside.Signatures.PdfTrustedLists.OpenSigned(System.IO.Stream! tsl, System.Collections.Generic.IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2!>! signingCertificates) -> Broadside.Signatures.PdfTrustedList!
+ static Broadside.Signatures.PdfTrustedLists.OpenSigned(System.IO.Stream! tsl, System.Collections.Generic.IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2!>! signingCertificates, System.Collections.Generic.IReadOnlyList<string!>! signingCertificateDigests) -> Broadside.Signatures.PdfTrustedList!
+ static readonly Broadside.Signatures.PdfTrustedListOptions.EuListOfTrustedListsLocation -> System.Uri!
```

</details>

<details><summary><code>Broadside.Viewer</code>: 1156 added, 0 removed</summary>

```diff
+ Broadside.Viewer.AnnotationLayer.History.get -> Broadside.Viewer.EditHistory?
+ Broadside.Viewer.AnnotationLayer.History.set -> void
+ Broadside.Viewer.AnnotationList
+ Broadside.Viewer.AnnotationList.AnnotationList(Broadside.Viewer.AnnotationLayer! layer) -> void
+ Broadside.Viewer.AnnotationList.Changed -> System.EventHandler?
+ Broadside.Viewer.AnnotationList.FindItem(Broadside.Viewer.AnnotationTarget target) -> Broadside.Viewer.AnnotationListItem?
+ Broadside.Viewer.AnnotationList.IsComplete.get -> bool
+ Broadside.Viewer.AnnotationList.Items.get -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.AnnotationListItem!>!
+ Broadside.Viewer.AnnotationList.Layer.get -> Broadside.Viewer.AnnotationLayer!
+ Broadside.Viewer.AnnotationList.RefreshAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask
+ Broadside.Viewer.AnnotationList.Reveal(Broadside.Viewer.AnnotationListItem! item, Broadside.Viewer.IDocumentViewer? viewer) -> void
+ Broadside.Viewer.AnnotationListItem
+ Broadside.Viewer.AnnotationListItem.AnnotationListItem(Broadside.Viewer.AnnotationTarget Target, Broadside.Viewer.AnnotationRole Role, string! Kind, string? Author, string? Text, string? Modified, int ReplyCount, Broadside.PdfRectangle Rectangle) -> void
+ Broadside.Viewer.AnnotationListItem.Author.get -> string?
+ Broadside.Viewer.AnnotationListItem.Author.init -> void
+ Broadside.Viewer.AnnotationListItem.IsRemovable.get -> bool
+ Broadside.Viewer.AnnotationListItem.Kind.get -> string!
+ Broadside.Viewer.AnnotationListItem.Kind.init -> void
+ Broadside.Viewer.AnnotationListItem.Modified.get -> string?
+ Broadside.Viewer.AnnotationListItem.Modified.init -> void
+ Broadside.Viewer.AnnotationListItem.Rectangle.get -> Broadside.PdfRectangle
+ Broadside.Viewer.AnnotationListItem.Rectangle.init -> void
+ Broadside.Viewer.AnnotationListItem.ReplyCount.get -> int
+ Broadside.Viewer.AnnotationListItem.ReplyCount.init -> void
+ Broadside.Viewer.AnnotationListItem.Role.get -> Broadside.Viewer.AnnotationRole
+ Broadside.Viewer.AnnotationListItem.Role.init -> void
+ Broadside.Viewer.AnnotationListItem.Target.get -> Broadside.Viewer.AnnotationTarget
+ Broadside.Viewer.AnnotationListItem.Target.init -> void
+ Broadside.Viewer.AnnotationListItem.Text.get -> string?
+ Broadside.Viewer.AnnotationListItem.Text.init -> void
+ Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Arrow = 4 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Ellipse = 6 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Eraser = 16 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.FreeText = 14 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Highlight = 9 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Highlighter = 2 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Ink = 1 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Line = 3 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.None = 0 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Note = 13 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.PolyLine = 8 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Polygon = 7 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Rectangle = 5 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Redact = 17 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Squiggly = 12 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Stamp = 15 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.StrikeOut = 11 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolKind.Underline = 10 -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolPreview
+ Broadside.Viewer.AnnotationToolPreview.Argb.get -> uint
+ Broadside.Viewer.AnnotationToolPreview.GetStrokeQuads(Broadside.Viewer.PageLayout! layout, in Broadside.Viewer.Viewport viewport, System.Span<Broadside.Graphics.Quad> destination) -> int
+ Broadside.Viewer.AnnotationToolPreview.IsClosed.get -> bool
+ Broadside.Viewer.AnnotationToolPreview.Kind.get -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationToolPreview.PageIndex.get -> int
+ Broadside.Viewer.AnnotationToolPreview.Points.get -> System.ReadOnlySpan<Broadside.Graphics.PathPoint>
+ Broadside.Viewer.AnnotationToolPreview.Style.get -> Broadside.Viewer.AnnotationToolStyle!
+ Broadside.Viewer.AnnotationToolPreviewEventArgs
+ Broadside.Viewer.AnnotationToolPreviewEventArgs.Preview.get -> Broadside.Viewer.AnnotationToolPreview?
+ Broadside.Viewer.AnnotationToolStyle
+ Broadside.Viewer.AnnotationToolStyle.AnnotationToolStyle(Broadside.Annotations.PdfDeviceColor! Color, Broadside.Annotations.PdfDeviceColor? Interior, double Width, double Opacity, double FontSize, string? Author, Broadside.Annotations.PdfLineEnding LineEnd = Broadside.Annotations.PdfLineEnding.None) -> void
+ Broadside.Viewer.AnnotationToolStyle.Author.get -> string?
+ Broadside.Viewer.AnnotationToolStyle.Author.init -> void
+ Broadside.Viewer.AnnotationToolStyle.Color.get -> Broadside.Annotations.PdfDeviceColor!
+ Broadside.Viewer.AnnotationToolStyle.Color.init -> void
+ Broadside.Viewer.AnnotationToolStyle.FontSize.get -> double
+ Broadside.Viewer.AnnotationToolStyle.FontSize.init -> void
+ Broadside.Viewer.AnnotationToolStyle.Interior.get -> Broadside.Annotations.PdfDeviceColor?
+ Broadside.Viewer.AnnotationToolStyle.Interior.init -> void
+ Broadside.Viewer.AnnotationToolStyle.LineEnd.get -> Broadside.Annotations.PdfLineEnding
+ Broadside.Viewer.AnnotationToolStyle.LineEnd.init -> void
+ Broadside.Viewer.AnnotationToolStyle.Opacity.get -> double
+ Broadside.Viewer.AnnotationToolStyle.Opacity.init -> void
+ Broadside.Viewer.AnnotationToolStyle.Width.get -> double
+ Broadside.Viewer.AnnotationToolStyle.Width.init -> void
+ Broadside.Viewer.AnnotationTools
+ Broadside.Viewer.AnnotationTools.Active.get -> Broadside.Viewer.AnnotationToolKind
+ Broadside.Viewer.AnnotationTools.Active.set -> void
+ Broadside.Viewer.AnnotationTools.AnnotationTools(Broadside.Viewer.AnnotationLayer! layer, Broadside.Viewer.TextSelection! selection, Broadside.Viewer.EditHistory? history = null) -> void
+ Broadside.Viewer.AnnotationTools.ApplyToSelection() -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.AnnotationTools.BeginEdit(Broadside.Viewer.AnnotationTarget target) -> bool
+ Broadside.Viewer.AnnotationTools.CancelEdit() -> bool
+ Broadside.Viewer.AnnotationTools.Changed -> System.EventHandler?
+ Broadside.Viewer.AnnotationTools.CommitEdit() -> bool
+ Broadside.Viewer.AnnotationTools.Constrain.get -> bool
+ Broadside.Viewer.AnnotationTools.Constrain.set -> void
+ Broadside.Viewer.AnnotationTools.Editing.get -> Broadside.Viewer.FreeTextEdit?
+ Broadside.Viewer.AnnotationTools.EditingChanged -> System.EventHandler?
+ Broadside.Viewer.AnnotationTools.Finish() -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.AnnotationTools.GesturePage.get -> int?
+ Broadside.Viewer.AnnotationTools.GetToolStyle(Broadside.Viewer.AnnotationToolKind kind) -> Broadside.Viewer.AnnotationToolStyle!
+ Broadside.Viewer.AnnotationTools.IsReadOnly.get -> bool
+ Broadside.Viewer.AnnotationTools.IsSticky.get -> bool
+ Broadside.Viewer.AnnotationTools.IsSticky.set -> void
+ Broadside.Viewer.AnnotationTools.LastError.get -> string?
+ Broadside.Viewer.AnnotationTools.PlaceStamp(int pageIndex, Broadside.PdfRectangle area, string! name) -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.AnnotationTools.PointerCancel() -> void
+ Broadside.Viewer.AnnotationTools.PointerDown(in Broadside.Viewer.PagePoint point, Broadside.Viewer.PointerKind kind, double pressure = 0.5, bool eraser = false) -> bool
+ Broadside.Viewer.AnnotationTools.PointerMove(in Broadside.Viewer.PagePoint point, double pressure = 0.5) -> bool
+ Broadside.Viewer.AnnotationTools.PointerUp(in Broadside.Viewer.PagePoint point) -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.AnnotationTools.Preview.get -> Broadside.Viewer.AnnotationToolPreview?
+ Broadside.Viewer.AnnotationTools.PreviewChanged -> System.EventHandler<Broadside.Viewer.AnnotationToolPreviewEventArgs!>?
+ Broadside.Viewer.AnnotationTools.Redaction.get -> Broadside.Viewer.RedactionSession!
+ Broadside.Viewer.AnnotationTools.SetEditText(string! text) -> bool
+ Broadside.Viewer.AnnotationTools.SetToolStyle(Broadside.Viewer.AnnotationToolKind kind, Broadside.Viewer.AnnotationToolStyle! style) -> void
+ Broadside.Viewer.AnnotationTools.StampName.get -> string!
+ Broadside.Viewer.AnnotationTools.StampName.set -> void
+ Broadside.Viewer.AnnotationTools.Style.get -> Broadside.Viewer.AnnotationToolStyle!
+ Broadside.Viewer.AnnotationTools.Style.set -> void
+ Broadside.Viewer.AnnotationTools.UserNameAsAuthor.get -> bool
+ Broadside.Viewer.AnnotationTools.UserNameAsAuthor.set -> void
+ Broadside.Viewer.AnnotationTools.Zoom.get -> double
+ Broadside.Viewer.AnnotationTools.Zoom.set -> void
+ Broadside.Viewer.AttachmentAction
+ Broadside.Viewer.AttachmentAction.Open = 0 -> Broadside.Viewer.AttachmentAction
+ Broadside.Viewer.AttachmentAction.Save = 1 -> Broadside.Viewer.AttachmentAction
+ Broadside.Viewer.AttachmentItem
+ Broadside.Viewer.AttachmentItem.Annotation.get -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.AttachmentItem.Annotation.init -> void
+ Broadside.Viewer.AttachmentItem.AttachmentItem(string! FileName, string? Description, string? MediaType, long? Size, int? PageIndex, Broadside.Viewer.AnnotationTarget? Annotation, Broadside.PdfCheckSumStatus CheckSum) -> void
+ Broadside.Viewer.AttachmentItem.CheckSum.get -> Broadside.PdfCheckSumStatus
+ Broadside.Viewer.AttachmentItem.CheckSum.init -> void
+ Broadside.Viewer.AttachmentItem.Description.get -> string?
+ Broadside.Viewer.AttachmentItem.Description.init -> void
+ Broadside.Viewer.AttachmentItem.FileName.get -> string!
+ Broadside.Viewer.AttachmentItem.FileName.init -> void
+ Broadside.Viewer.AttachmentItem.IsEmbedded.get -> bool
+ Broadside.Viewer.AttachmentItem.IsEmbedded.init -> void
+ Broadside.Viewer.AttachmentItem.MediaType.get -> string?
+ Broadside.Viewer.AttachmentItem.MediaType.init -> void
+ Broadside.Viewer.AttachmentItem.PageIndex.get -> int?
+ Broadside.Viewer.AttachmentItem.PageIndex.init -> void
+ Broadside.Viewer.AttachmentItem.Size.get -> long?
+ Broadside.Viewer.AttachmentItem.Size.init -> void
+ Broadside.Viewer.AttachmentItem.Specification.get -> Broadside.PdfFileSpecification?
+ Broadside.Viewer.AttachmentItem.Specification.init -> void
+ Broadside.Viewer.AttachmentOpeningEventArgs
+ Broadside.Viewer.AttachmentOpeningEventArgs.Action.get -> Broadside.Viewer.AttachmentAction
+ Broadside.Viewer.AttachmentOpeningEventArgs.AttachmentOpeningEventArgs(Broadside.Viewer.AttachmentItem! item, System.ReadOnlyMemory<byte> data, Broadside.Viewer.AttachmentAction action) -> void
+ Broadside.Viewer.AttachmentOpeningEventArgs.Data.get -> System.ReadOnlyMemory<byte>
+ Broadside.Viewer.AttachmentOpeningEventArgs.Item.get -> Broadside.Viewer.AttachmentItem!
+ Broadside.Viewer.CertificateRequestedEventArgs
+ Broadside.Viewer.CertificateRequestedEventArgs.CertificateRequestedEventArgs(Broadside.Viewer.SigningRequest! request) -> void
+ Broadside.Viewer.CertificateRequestedEventArgs.PendingSigner.get -> System.Threading.Tasks.Task<Broadside.Signatures.IPdfSigner?>?
+ Broadside.Viewer.CertificateRequestedEventArgs.PendingSigner.set -> void
+ Broadside.Viewer.CertificateRequestedEventArgs.Request.get -> Broadside.Viewer.SigningRequest!
+ Broadside.Viewer.CertificateRequestedEventArgs.Request.set -> void
+ Broadside.Viewer.CertificateRequestedEventArgs.Signer.get -> Broadside.Signatures.IPdfSigner?
+ Broadside.Viewer.CertificateRequestedEventArgs.Signer.set -> void
+ Broadside.Viewer.CommentEditing
+ Broadside.Viewer.CommentEditing.Author.get -> string?
+ Broadside.Viewer.CommentEditing.CommentEditing(Broadside.Viewer.AnnotationLayer! layer, string? author = null) -> void
+ Broadside.Viewer.CommentEditing.Delete(Broadside.Viewer.CommentItem! comment) -> bool
+ Broadside.Viewer.CommentEditing.EditText(Broadside.Viewer.CommentItem! comment, string! text) -> bool
+ Broadside.Viewer.CommentEditing.Layer.get -> Broadside.Viewer.AnnotationLayer!
+ Broadside.Viewer.CommentEditing.Read(Broadside.Viewer.AnnotationTarget root) -> Broadside.Viewer.CommentThread!
+ Broadside.Viewer.CommentEditing.Reply(Broadside.Viewer.AnnotationTarget parent, string! text) -> Broadside.Annotations.PdfTextAnnotation?
+ Broadside.Viewer.CommentEditing.SetReviewState(Broadside.Viewer.AnnotationTarget parent, string! state) -> Broadside.Annotations.PdfTextAnnotation?
+ Broadside.Viewer.CommentItem
+ Broadside.Viewer.CommentItem.Annotation.get -> Broadside.Annotations.PdfAnnotation!
+ Broadside.Viewer.CommentItem.Annotation.init -> void
+ Broadside.Viewer.CommentItem.Author.get -> string?
+ Broadside.Viewer.CommentItem.Author.init -> void
+ Broadside.Viewer.CommentItem.CommentItem(Broadside.Annotations.PdfAnnotation! Annotation, int PageIndex, Broadside.Viewer.AnnotationTarget? Target, string? Author, string? Text, string? RichText, Broadside.PdfDate? Created, Broadside.PdfDate? Modified, bool IsMine) -> void
+ Broadside.Viewer.CommentItem.Created.get -> Broadside.PdfDate?
+ Broadside.Viewer.CommentItem.Created.init -> void
+ Broadside.Viewer.CommentItem.IsMine.get -> bool
+ Broadside.Viewer.CommentItem.IsMine.init -> void
+ Broadside.Viewer.CommentItem.Modified.get -> Broadside.PdfDate?
+ Broadside.Viewer.CommentItem.Modified.init -> void
+ Broadside.Viewer.CommentItem.PageIndex.get -> int
+ Broadside.Viewer.CommentItem.PageIndex.init -> void
+ Broadside.Viewer.CommentItem.RichText.get -> string?
+ Broadside.Viewer.CommentItem.RichText.init -> void
+ Broadside.Viewer.CommentItem.Target.get -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.CommentItem.Target.init -> void
+ Broadside.Viewer.CommentItem.Text.get -> string?
+ Broadside.Viewer.CommentItem.Text.init -> void
+ Broadside.Viewer.CommentThread
+ Broadside.Viewer.CommentThread.Items.get -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.CommentItem!>!
+ Broadside.Viewer.CommentThread.ReviewState.get -> string?
+ Broadside.Viewer.CommentThread.Root.get -> Broadside.Viewer.AnnotationTarget
+ Broadside.Viewer.CommentThread.StatesByAuthor.get -> System.Collections.Generic.IReadOnlyDictionary<string!, string!>!
+ Broadside.Viewer.CompareChange
+ Broadside.Viewer.CompareChange.CompareChange(Broadside.Viewer.CompareChangeKind Kind, int? OriginalPage, int? RevisedPage, string? OldText, string? NewText, Broadside.PdfRectangle? OriginalArea, Broadside.PdfRectangle? RevisedArea) -> void
+ Broadside.Viewer.CompareChange.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
+ Broadside.Viewer.CompareChange.Diagnostics.init -> void
+ Broadside.Viewer.CompareChange.Kind.get -> Broadside.Viewer.CompareChangeKind
+ Broadside.Viewer.CompareChange.Kind.init -> void
+ Broadside.Viewer.CompareChange.NewText.get -> string?
+ Broadside.Viewer.CompareChange.NewText.init -> void
+ Broadside.Viewer.CompareChange.OldText.get -> string?
+ Broadside.Viewer.CompareChange.OldText.init -> void
+ Broadside.Viewer.CompareChange.OriginalArea.get -> Broadside.PdfRectangle?
+ Broadside.Viewer.CompareChange.OriginalArea.init -> void
+ Broadside.Viewer.CompareChange.OriginalPage.get -> int?
+ Broadside.Viewer.CompareChange.OriginalPage.init -> void
+ Broadside.Viewer.CompareChange.RevisedArea.get -> Broadside.PdfRectangle?
+ Broadside.Viewer.CompareChange.RevisedArea.init -> void
+ Broadside.Viewer.CompareChange.RevisedPage.get -> int?
# 956 more in the full diff
```

</details>

<details><summary><code>Broadside.Viewer.Avalonia</code>: 170 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.CommentAuthor.get -> string?
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.CommentAuthor.set -> void
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.Count.get -> int
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.OpenThread.get -> Broadside.Viewer.CommentThread?
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.PdfAnnotationsPanel() -> void
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.ThreadCount.get -> int
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfAnnotationsPanel.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.Count.get -> int
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.Opening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.PdfAttachmentsPanel() -> void
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfAttachmentsPanel.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfCompareView
+ Broadside.Viewer.Avalonia.PdfCompareView.CompareAsync(Broadside.Viewer.DocumentSession! original, Broadside.Viewer.DocumentSession! revised, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Avalonia.PdfCompareView.CompareFilesAsync(string! originalPath, string! revisedPath, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Avalonia.PdfCompareView.CompareOptions.get -> Broadside.Viewer.CompareOptions?
+ Broadside.Viewer.Avalonia.PdfCompareView.CompareOptions.set -> void
+ Broadside.Viewer.Avalonia.PdfCompareView.Comparison.get -> Broadside.Viewer.DocumentComparison?
+ Broadside.Viewer.Avalonia.PdfCompareView.ComparisonChanged -> System.EventHandler?
+ Broadside.Viewer.Avalonia.PdfCompareView.CurrentChange.get -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Avalonia.PdfCompareView.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfCompareView.GoTo(Broadside.Viewer.CompareChange? change) -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Avalonia.PdfCompareView.Mode.get -> Broadside.Viewer.CompareMode
+ Broadside.Viewer.Avalonia.PdfCompareView.Mode.set -> void
+ Broadside.Viewer.Avalonia.PdfCompareView.NextChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Avalonia.PdfCompareView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Avalonia.PdfCompareView.Options.set -> void
+ Broadside.Viewer.Avalonia.PdfCompareView.OriginalView.get -> Broadside.Viewer.Avalonia.PdfView!
+ Broadside.Viewer.Avalonia.PdfCompareView.OverlayImage.get -> Avalonia.Media.Imaging.WriteableBitmap?
+ Broadside.Viewer.Avalonia.PdfCompareView.OverlayOpacity.get -> double
+ Broadside.Viewer.Avalonia.PdfCompareView.OverlayOpacity.set -> void
+ Broadside.Viewer.Avalonia.PdfCompareView.OverlayPair.get -> int
+ Broadside.Viewer.Avalonia.PdfCompareView.PdfCompareView() -> void
+ Broadside.Viewer.Avalonia.PdfCompareView.PreviousChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Avalonia.PdfCompareView.RevisedView.get -> Broadside.Viewer.Avalonia.PdfView!
+ Broadside.Viewer.Avalonia.PdfCompareView.Sync.get -> Broadside.Viewer.CompareViewSync?
+ Broadside.Viewer.Avalonia.PdfFormDesignerPane
+ Broadside.Viewer.Avalonia.PdfFormDesignerPane.Apply() -> bool
+ Broadside.Viewer.Avalonia.PdfFormDesignerPane.PdfFormDesignerPane() -> void
+ Broadside.Viewer.Avalonia.PdfFormDesignerPane.Shown.get -> Broadside.Viewer.FormFieldProperties?
+ Broadside.Viewer.Avalonia.PdfFormDesignerPane.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfFormDesignerPane.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfLayersPanel
+ Broadside.Viewer.Avalonia.PdfLayersPanel.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfLayersPanel.PdfLayersPanel() -> void
+ Broadside.Viewer.Avalonia.PdfLayersPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfLayersPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfLayersPanel.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfOutlinePanel
+ Broadside.Viewer.Avalonia.PdfOutlinePanel.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfOutlinePanel.PdfOutlinePanel() -> void
+ Broadside.Viewer.Avalonia.PdfOutlinePanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfOutlinePanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfOutlinePanel.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfOutlinePanel.VisibleCount.get -> int
+ Broadside.Viewer.Avalonia.PdfPageOrganizer
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.DeleteSelected() -> bool
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.InsertBlank(int atIndex) -> int
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.InsertFromFileAsync(int atIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.OpenRequested -> System.EventHandler<Broadside.Viewer.PageOpenRequestedEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.Organizer.get -> Broadside.Viewer.PageOrganizer?
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.PdfPageOrganizer() -> void
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.RotateSelected(int quarterTurns) -> bool
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.Viewer.get -> Broadside.Viewer.Avalonia.PdfView?
+ Broadside.Viewer.Avalonia.PdfPageOrganizer.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfSearchPanel
+ Broadside.Viewer.Avalonia.PdfSearchPanel.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfSearchPanel.PdfSearchPanel() -> void
+ Broadside.Viewer.Avalonia.PdfSearchPanel.ResultCount.get -> int
+ Broadside.Viewer.Avalonia.PdfSearchPanel.Search(string! query) -> void
+ Broadside.Viewer.Avalonia.PdfSearchPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfSearchPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfSearchPanel.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfSidebar
+ Broadside.Viewer.Avalonia.PdfSidebar.AttachmentOpening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfSidebar.CommentAuthor.get -> string?
+ Broadside.Viewer.Avalonia.PdfSidebar.CommentAuthor.set -> void
+ Broadside.Viewer.Avalonia.PdfSidebar.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfSidebar.PdfSidebar() -> void
+ Broadside.Viewer.Avalonia.PdfSidebar.SelectedPanel.get -> Broadside.Viewer.SidebarPanels
+ Broadside.Viewer.Avalonia.PdfSidebar.SelectedPanel.set -> void
+ Broadside.Viewer.Avalonia.PdfSidebar.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfSidebar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfSidebar.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.PageCount.get -> int
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.PdfThumbnailsPanel() -> void
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.RenderedCount.get -> int
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfThumbnailsPanel.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfToolbar
+ Broadside.Viewer.Avalonia.PdfToolbar.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfToolbar.ItemTemplate.get -> Avalonia.Controls.Templates.IDataTemplate?
+ Broadside.Viewer.Avalonia.PdfToolbar.ItemTemplate.set -> void
+ Broadside.Viewer.Avalonia.PdfToolbar.Options.get -> Broadside.Viewer.ViewerToolbarOptions?
+ Broadside.Viewer.Avalonia.PdfToolbar.Options.set -> void
+ Broadside.Viewer.Avalonia.PdfToolbar.PdfToolbar() -> void
+ Broadside.Viewer.Avalonia.PdfToolbar.Toolbar.get -> Broadside.Viewer.ViewerToolbar?
+ Broadside.Viewer.Avalonia.PdfToolbar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Avalonia.PdfToolbar.Viewer.set -> void
+ Broadside.Viewer.Avalonia.PdfView.ApplyRedactionsAsync(System.IO.Stream! output, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.RedactionResult?>!
+ Broadside.Viewer.Avalonia.PdfView.CertificateRequested -> System.EventHandler<Broadside.Viewer.CertificateRequestedEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.Closing -> System.EventHandler<Broadside.Viewer.DocumentClosingEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.ContentEditing.get -> Broadside.Viewer.ContentEditing?
+ Broadside.Viewer.Avalonia.PdfView.DataExchange.get -> Broadside.Viewer.DocumentDataExchange?
+ Broadside.Viewer.Avalonia.PdfView.DataImportOptions.get -> Broadside.Viewer.DataImportOptions?
+ Broadside.Viewer.Avalonia.PdfView.DataImportOptions.set -> void
+ Broadside.Viewer.Avalonia.PdfView.FormDesigner.get -> Broadside.Viewer.FormDesigner?
+ Broadside.Viewer.Avalonia.PdfView.ImportDataAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DataImportResult?>!
+ Broadside.Viewer.Avalonia.PdfView.OpenFileAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Avalonia.PdfView.PasswordPrompt.get -> Broadside.Viewer.IPasswordPrompt?
+ Broadside.Viewer.Avalonia.PdfView.PasswordPrompt.set -> void
+ Broadside.Viewer.Avalonia.PdfView.Redaction.get -> Broadside.Viewer.RedactionSession?
+ Broadside.Viewer.Avalonia.PdfView.RedactionConfirmationRequested -> System.EventHandler<Broadside.Viewer.RedactionConfirmationEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.ReflowTextScale.get -> double
+ Broadside.Viewer.Avalonia.PdfView.ReflowTextScale.set -> void
+ Broadside.Viewer.Avalonia.PdfView.SaveAsAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Avalonia.PdfView.SaveDataAsync(Broadside.Viewer.ViewerDataContent content, Broadside.Viewer.ViewerDataFormat format, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Avalonia.PdfView.ShowSignatureDialogAsync(Broadside.Viewer.SignaturePlacement? placement = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Avalonia.PdfView.SignAsync(Broadside.Signatures.IPdfSigner! signer, Broadside.Viewer.SigningRequest! request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Avalonia.PdfView.SignatureRequested -> System.EventHandler<Broadside.Viewer.SignaturePlacementEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.Signing.get -> Broadside.Viewer.SigningFlow?
+ Broadside.Viewer.Avalonia.PdfView.Tools.get -> Broadside.Viewer.AnnotationTools?
+ Broadside.Viewer.Avalonia.PdfView.ViewMode.get -> Broadside.Viewer.ViewMode
+ Broadside.Viewer.Avalonia.PdfView.ViewMode.set -> void
+ Broadside.Viewer.Avalonia.SignatureDialog
+ Broadside.Viewer.Avalonia.SignatureDialog.Completed -> System.EventHandler?
+ Broadside.Viewer.Avalonia.SignatureDialog.Model.get -> Broadside.Viewer.SignatureDialogModel!
+ Broadside.Viewer.Avalonia.SignatureDialog.Result.get -> Broadside.Viewer.Avalonia.SignatureDialogResult
+ Broadside.Viewer.Avalonia.SignatureDialog.SignatureDialog(Broadside.Viewer.SignatureDialogModel! model) -> void
+ Broadside.Viewer.Avalonia.SignatureDialogResult
+ Broadside.Viewer.Avalonia.SignatureDialogResult.Canceled = 0 -> Broadside.Viewer.Avalonia.SignatureDialogResult
+ Broadside.Viewer.Avalonia.SignatureDialogResult.Digital = 2 -> Broadside.Viewer.Avalonia.SignatureDialogResult
+ Broadside.Viewer.Avalonia.SignatureDialogResult.Electronic = 1 -> Broadside.Viewer.Avalonia.SignatureDialogResult
+ Broadside.Viewer.Avalonia.ViewerThemeKeys
+ const Broadside.Viewer.Avalonia.PdfCompareView.NarrowWidth = 640 -> double
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.AccentBrush = "BroadsideViewerAccentBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.BackgroundBrush = "BroadsideViewerBackgroundBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.ChromeBrush = "BroadsideViewerChromeBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.ChromeTextBrush = "BroadsideViewerChromeTextBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.CurrentMatchBrush = "BroadsideViewerCurrentMatchBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.FocusBrush = "BroadsideViewerFocusBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.PaperBrush = "BroadsideViewerPaperBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.SearchMatchBrush = "BroadsideViewerSearchMatchBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.SelectionBrush = "BroadsideViewerSelectionBrush" -> string!
+ const Broadside.Viewer.Avalonia.ViewerThemeKeys.ShadowBrush = "BroadsideViewerShadowBrush" -> string!
+ static readonly Broadside.Viewer.Avalonia.PdfAnnotationsPanel.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfAttachmentsPanel.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfFormDesignerPane.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfLayersPanel.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfOutlinePanel.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfPageOrganizer.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.Avalonia.PdfView?>!
+ static readonly Broadside.Viewer.Avalonia.PdfSearchPanel.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfSidebar.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfThumbnailsPanel.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfToolbar.ItemTemplateProperty -> Avalonia.StyledProperty<Avalonia.Controls.Templates.IDataTemplate?>!
+ static readonly Broadside.Viewer.Avalonia.PdfToolbar.OptionsProperty -> Avalonia.StyledProperty<Broadside.Viewer.ViewerToolbarOptions?>!
+ static readonly Broadside.Viewer.Avalonia.PdfToolbar.ViewerProperty -> Avalonia.StyledProperty<Broadside.Viewer.IDocumentViewer?>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.ReflowTextScaleProperty -> Avalonia.StyledProperty<double>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.ViewModeProperty -> Avalonia.StyledProperty<Broadside.Viewer.ViewMode>!
```

</details>

<details><summary><code>Broadside.Viewer.Blazor</code>: 185 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.CommentAuthor.get -> string?
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.CommentAuthor.set -> void
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.Model.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.Model.set -> void
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.OpenThread.get -> Broadside.Viewer.CommentThread?
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.PdfAnnotationsPanel() -> void
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.ThreadCount.get -> int
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfAnnotationsPanel.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Model.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Model.set -> void
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Opening.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.AttachmentOpeningEventArgs!>
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Opening.set -> void
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.PdfAttachmentsPanel() -> void
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfAttachmentsPanel.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView
+ Broadside.Viewer.Blazor.PdfCompareView.Class.get -> string?
+ Broadside.Viewer.Blazor.PdfCompareView.Class.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView.CompareOptions.get -> Broadside.Viewer.CompareOptions?
+ Broadside.Viewer.Blazor.PdfCompareView.CompareOptions.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView.Comparison.get -> Broadside.Viewer.DocumentComparison?
+ Broadside.Viewer.Blazor.PdfCompareView.CurrentChange.get -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Blazor.PdfCompareView.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfCompareView.GoTo(Broadside.Viewer.CompareChange? change) -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Blazor.PdfCompareView.Mode.get -> Broadside.Viewer.CompareMode
+ Broadside.Viewer.Blazor.PdfCompareView.Mode.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView.NextChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Blazor.PdfCompareView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Blazor.PdfCompareView.Options.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView.Original.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Blazor.PdfCompareView.Original.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView.OriginalView.get -> Broadside.Viewer.Blazor.PdfViewer?
+ Broadside.Viewer.Blazor.PdfCompareView.PdfCompareView() -> void
+ Broadside.Viewer.Blazor.PdfCompareView.PreviousChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Blazor.PdfCompareView.Revised.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Blazor.PdfCompareView.Revised.set -> void
+ Broadside.Viewer.Blazor.PdfCompareView.RevisedView.get -> Broadside.Viewer.Blazor.PdfViewer?
+ Broadside.Viewer.Blazor.PdfCompareView.Sync.get -> Broadside.Viewer.CompareViewSync?
+ Broadside.Viewer.Blazor.PdfFormDesignerPane
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Apply() -> bool
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Class.get -> string?
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Class.set -> void
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.PdfFormDesignerPane() -> void
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Shown.get -> Broadside.Viewer.FormFieldProperties?
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfFormDesignerPane.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfLayersPanel
+ Broadside.Viewer.Blazor.PdfLayersPanel.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfLayersPanel.Model.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfLayersPanel.Model.set -> void
+ Broadside.Viewer.Blazor.PdfLayersPanel.PdfLayersPanel() -> void
+ Broadside.Viewer.Blazor.PdfLayersPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfLayersPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfLayersPanel.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfOutlinePanel
+ Broadside.Viewer.Blazor.PdfOutlinePanel.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfOutlinePanel.Model.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfOutlinePanel.Model.set -> void
+ Broadside.Viewer.Blazor.PdfOutlinePanel.PdfOutlinePanel() -> void
+ Broadside.Viewer.Blazor.PdfOutlinePanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfOutlinePanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfOutlinePanel.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfPageOrganizer
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Class.get -> string?
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Class.set -> void
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Columns.get -> int
+ Broadside.Viewer.Blazor.PdfPageOrganizer.DeleteSelected() -> bool
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfPageOrganizer.HandleKey(Broadside.Viewer.InputKey key, Broadside.Viewer.InputModifiers modifiers) -> bool
+ Broadside.Viewer.Blazor.PdfPageOrganizer.InsertBlank(int atIndex) -> int
+ Broadside.Viewer.Blazor.PdfPageOrganizer.InsertFromFileAsync(int atIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Label.get -> string?
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Label.set -> void
+ Broadside.Viewer.Blazor.PdfPageOrganizer.OpenRequested -> System.EventHandler<Broadside.Viewer.PageOpenRequestedEventArgs!>?
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Organizer.get -> Broadside.Viewer.PageOrganizer?
+ Broadside.Viewer.Blazor.PdfPageOrganizer.PageCount.get -> int
+ Broadside.Viewer.Blazor.PdfPageOrganizer.PdfPageOrganizer() -> void
+ Broadside.Viewer.Blazor.PdfPageOrganizer.RenderedCount.get -> int
+ Broadside.Viewer.Blazor.PdfPageOrganizer.RotateSelected(int quarterTurns) -> bool
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Select(int pageIndex, Broadside.Viewer.InputModifiers modifiers = Broadside.Viewer.InputModifiers.None) -> void
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Viewer.get -> Broadside.Viewer.Blazor.PdfViewer?
+ Broadside.Viewer.Blazor.PdfPageOrganizer.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfSearchPanel
+ Broadside.Viewer.Blazor.PdfSearchPanel.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfSearchPanel.Model.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfSearchPanel.Model.set -> void
+ Broadside.Viewer.Blazor.PdfSearchPanel.PdfSearchPanel() -> void
+ Broadside.Viewer.Blazor.PdfSearchPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfSearchPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfSearchPanel.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfSidebar
+ Broadside.Viewer.Blazor.PdfSidebar.AttachmentOpening.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.AttachmentOpeningEventArgs!>
+ Broadside.Viewer.Blazor.PdfSidebar.AttachmentOpening.set -> void
+ Broadside.Viewer.Blazor.PdfSidebar.Class.get -> string?
+ Broadside.Viewer.Blazor.PdfSidebar.Class.set -> void
+ Broadside.Viewer.Blazor.PdfSidebar.CommentAuthor.get -> string?
+ Broadside.Viewer.Blazor.PdfSidebar.CommentAuthor.set -> void
+ Broadside.Viewer.Blazor.PdfSidebar.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfSidebar.PdfSidebar() -> void
+ Broadside.Viewer.Blazor.PdfSidebar.SelectedPanel.get -> Broadside.Viewer.SidebarPanels
+ Broadside.Viewer.Blazor.PdfSidebar.SelectedPanel.set -> void
+ Broadside.Viewer.Blazor.PdfSidebar.SelectedPanelChanged.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.SidebarPanels>
+ Broadside.Viewer.Blazor.PdfSidebar.SelectedPanelChanged.set -> void
+ Broadside.Viewer.Blazor.PdfSidebar.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfSidebar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfSidebar.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.Model.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.Model.set -> void
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.PdfThumbnailsPanel() -> void
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfThumbnailsPanel.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfToolbar
+ Broadside.Viewer.Blazor.PdfToolbar.Class.get -> string?
+ Broadside.Viewer.Blazor.PdfToolbar.Class.set -> void
+ Broadside.Viewer.Blazor.PdfToolbar.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfToolbar.ItemTemplate.get -> Microsoft.AspNetCore.Components.RenderFragment<Broadside.Viewer.ViewerCommand!>?
+ Broadside.Viewer.Blazor.PdfToolbar.ItemTemplate.set -> void
+ Broadside.Viewer.Blazor.PdfToolbar.Label.get -> string?
+ Broadside.Viewer.Blazor.PdfToolbar.Label.set -> void
+ Broadside.Viewer.Blazor.PdfToolbar.Options.get -> Broadside.Viewer.ViewerToolbarOptions?
+ Broadside.Viewer.Blazor.PdfToolbar.Options.set -> void
+ Broadside.Viewer.Blazor.PdfToolbar.PdfToolbar() -> void
+ Broadside.Viewer.Blazor.PdfToolbar.Toolbar.get -> Broadside.Viewer.ViewerToolbar?
+ Broadside.Viewer.Blazor.PdfToolbar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfToolbar.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfToolbarItem
+ Broadside.Viewer.Blazor.PdfToolbarItem.Command.get -> Broadside.Viewer.ViewerCommand?
+ Broadside.Viewer.Blazor.PdfToolbarItem.Command.set -> void
+ Broadside.Viewer.Blazor.PdfToolbarItem.Dispose() -> void
+ Broadside.Viewer.Blazor.PdfToolbarItem.PdfToolbarItem() -> void
+ Broadside.Viewer.Blazor.PdfToolbarItem.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.PdfToolbarItem.Viewer.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.ApplyRedactionsAsync(System.IO.Stream! output, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.RedactionResult?>!
+ Broadside.Viewer.Blazor.PdfViewer.ContentEditing.get -> Broadside.Viewer.ContentEditing?
+ Broadside.Viewer.Blazor.PdfViewer.DataExchange.get -> Broadside.Viewer.DocumentDataExchange?
+ Broadside.Viewer.Blazor.PdfViewer.DataImportOptions.get -> Broadside.Viewer.DataImportOptions?
+ Broadside.Viewer.Blazor.PdfViewer.DataImportOptions.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.DownloadAsync(string! fileName, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Blazor.PdfViewer.FormDesigner.get -> Broadside.Viewer.FormDesigner?
+ Broadside.Viewer.Blazor.PdfViewer.ImportDataAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DataImportResult?>!
+ Broadside.Viewer.Blazor.PdfViewer.OnCertificateRequested.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.CertificateRequestedEventArgs!>
+ Broadside.Viewer.Blazor.PdfViewer.OnCertificateRequested.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.OnClosing.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.DocumentClosingEventArgs!>
+ Broadside.Viewer.Blazor.PdfViewer.OnClosing.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.OnRedactionConfirmationRequested.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.RedactionConfirmationEventArgs!>
+ Broadside.Viewer.Blazor.PdfViewer.OnRedactionConfirmationRequested.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.OnSignatureRequested.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.SignaturePlacementEventArgs!>
+ Broadside.Viewer.Blazor.PdfViewer.OnSignatureRequested.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.OpenFileAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Blazor.PdfViewer.PasswordPrompt.get -> Broadside.Viewer.IPasswordPrompt?
+ Broadside.Viewer.Blazor.PdfViewer.PasswordPrompt.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.Redaction.get -> Broadside.Viewer.RedactionSession?
+ Broadside.Viewer.Blazor.PdfViewer.ReflowTextScale.get -> double
+ Broadside.Viewer.Blazor.PdfViewer.ReflowTextScale.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.SaveAsAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Blazor.PdfViewer.SaveDataAsync(Broadside.Viewer.ViewerDataContent content, Broadside.Viewer.ViewerDataFormat format, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Blazor.PdfViewer.ShowSignatureDialog(Broadside.Viewer.SignaturePlacement? placement = null) -> void
+ Broadside.Viewer.Blazor.PdfViewer.SignAsync(Broadside.Signatures.IPdfSigner! signer, Broadside.Viewer.SigningRequest! request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Blazor.PdfViewer.Signing.get -> Broadside.Viewer.SigningFlow?
+ Broadside.Viewer.Blazor.PdfViewer.Tools.get -> Broadside.Viewer.AnnotationTools?
+ Broadside.Viewer.Blazor.PdfViewer.ViewMode.get -> Broadside.Viewer.ViewMode
+ Broadside.Viewer.Blazor.PdfViewer.ViewMode.set -> void
+ Broadside.Viewer.Blazor.SignatureDialog
+ Broadside.Viewer.Blazor.SignatureDialog.Model.get -> Broadside.Viewer.SignatureDialogModel!
+ Broadside.Viewer.Blazor.SignatureDialog.Model.set -> void
+ Broadside.Viewer.Blazor.SignatureDialog.OnCompleted.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.Blazor.SignatureDialogResult>
+ Broadside.Viewer.Blazor.SignatureDialog.OnCompleted.set -> void
+ Broadside.Viewer.Blazor.SignatureDialog.SignatureDialog() -> void
+ Broadside.Viewer.Blazor.SignatureDialog.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Blazor.SignatureDialog.Viewer.set -> void
+ Broadside.Viewer.Blazor.SignatureDialogResult
+ Broadside.Viewer.Blazor.SignatureDialogResult.Canceled = 0 -> Broadside.Viewer.Blazor.SignatureDialogResult
+ Broadside.Viewer.Blazor.SignatureDialogResult.Digital = 2 -> Broadside.Viewer.Blazor.SignatureDialogResult
+ Broadside.Viewer.Blazor.SignatureDialogResult.Electronic = 1 -> Broadside.Viewer.Blazor.SignatureDialogResult
```

</details>

<details><summary><code>Broadside.Viewer.Maui</code>: 141 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.CommentAuthor.get -> string?
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.CommentAuthor.set -> void
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.OpenThread.get -> Broadside.Viewer.CommentThread?
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.ThreadCount.get -> int
+ Broadside.Viewer.Maui.PdfAttachmentsPanel
+ Broadside.Viewer.Maui.PdfAttachmentsPanel.Count.get -> int
+ Broadside.Viewer.Maui.PdfAttachmentsPanel.Opening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Maui.PdfAttachmentsPanel.PdfAttachmentsPanel() -> void
+ Broadside.Viewer.Maui.PdfAttachmentsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Maui.PdfAttachmentsPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfAttachmentsPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfCompareView
+ Broadside.Viewer.Maui.PdfCompareView.CompareAsync(Broadside.Viewer.DocumentSession! original, Broadside.Viewer.DocumentSession! revised, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfCompareView.CompareFilesAsync(string! originalPath, string! revisedPath, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfCompareView.CompareOptions.get -> Broadside.Viewer.CompareOptions?
+ Broadside.Viewer.Maui.PdfCompareView.CompareOptions.set -> void
+ Broadside.Viewer.Maui.PdfCompareView.Comparison.get -> Broadside.Viewer.DocumentComparison?
+ Broadside.Viewer.Maui.PdfCompareView.ComparisonChanged -> System.EventHandler?
+ Broadside.Viewer.Maui.PdfCompareView.CurrentChange.get -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Maui.PdfCompareView.Dispose() -> void
+ Broadside.Viewer.Maui.PdfCompareView.GoTo(Broadside.Viewer.CompareChange? change) -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Maui.PdfCompareView.Mode.get -> Broadside.Viewer.CompareMode
+ Broadside.Viewer.Maui.PdfCompareView.Mode.set -> void
+ Broadside.Viewer.Maui.PdfCompareView.NextChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Maui.PdfCompareView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Maui.PdfCompareView.Options.set -> void
+ Broadside.Viewer.Maui.PdfCompareView.OriginalView.get -> Broadside.Viewer.Maui.PdfView!
+ Broadside.Viewer.Maui.PdfCompareView.OverlayOpacity.get -> double
+ Broadside.Viewer.Maui.PdfCompareView.OverlayOpacity.set -> void
+ Broadside.Viewer.Maui.PdfCompareView.OverlayPng.get -> System.ReadOnlyMemory<byte>
+ Broadside.Viewer.Maui.PdfCompareView.PdfCompareView() -> void
+ Broadside.Viewer.Maui.PdfCompareView.PreviousChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Maui.PdfCompareView.RevisedView.get -> Broadside.Viewer.Maui.PdfView!
+ Broadside.Viewer.Maui.PdfCompareView.Sync.get -> Broadside.Viewer.CompareViewSync?
+ Broadside.Viewer.Maui.PdfFormDesignerPane
+ Broadside.Viewer.Maui.PdfFormDesignerPane.Apply() -> bool
+ Broadside.Viewer.Maui.PdfFormDesignerPane.PdfFormDesignerPane() -> void
+ Broadside.Viewer.Maui.PdfFormDesignerPane.Shown.get -> Broadside.Viewer.FormFieldProperties?
+ Broadside.Viewer.Maui.PdfFormDesignerPane.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Maui.PdfFormDesignerPane.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfLayersPanel
+ Broadside.Viewer.Maui.PdfLayersPanel.PdfLayersPanel() -> void
+ Broadside.Viewer.Maui.PdfLayersPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Maui.PdfLayersPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfLayersPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfPageOrganizer
+ Broadside.Viewer.Maui.PdfPageOrganizer.Columns.get -> int
+ Broadside.Viewer.Maui.PdfPageOrganizer.DeleteSelected() -> bool
+ Broadside.Viewer.Maui.PdfPageOrganizer.HandleKey(Broadside.Viewer.InputKey key, Broadside.Viewer.InputModifiers modifiers) -> bool
+ Broadside.Viewer.Maui.PdfPageOrganizer.InsertBlank(int atIndex) -> int
+ Broadside.Viewer.Maui.PdfPageOrganizer.InsertFromFileAsync(int atIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfPageOrganizer.OpenRequested -> System.EventHandler<Broadside.Viewer.PageOpenRequestedEventArgs!>?
+ Broadside.Viewer.Maui.PdfPageOrganizer.Organizer.get -> Broadside.Viewer.PageOrganizer?
+ Broadside.Viewer.Maui.PdfPageOrganizer.PageCount.get -> int
+ Broadside.Viewer.Maui.PdfPageOrganizer.PdfPageOrganizer() -> void
+ Broadside.Viewer.Maui.PdfPageOrganizer.RenderedCount.get -> int
+ Broadside.Viewer.Maui.PdfPageOrganizer.RotateSelected(int quarterTurns) -> bool
+ Broadside.Viewer.Maui.PdfPageOrganizer.Select(int pageIndex, Broadside.Viewer.InputModifiers modifiers = Broadside.Viewer.InputModifiers.None) -> void
+ Broadside.Viewer.Maui.PdfPageOrganizer.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfPageOrganizer.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfSidebar
+ Broadside.Viewer.Maui.PdfSidebar.Annotations.get -> Broadside.Viewer.Maui.PdfAnnotationsPanel!
+ Broadside.Viewer.Maui.PdfSidebar.AttachmentOpening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Maui.PdfSidebar.Attachments.get -> Broadside.Viewer.Maui.PdfAttachmentsPanel!
+ Broadside.Viewer.Maui.PdfSidebar.Layers.get -> Broadside.Viewer.Maui.PdfLayersPanel!
+ Broadside.Viewer.Maui.PdfSidebar.Outline.get -> Broadside.Viewer.Maui.PdfOutlinePanel!
+ Broadside.Viewer.Maui.PdfSidebar.PdfSidebar() -> void
+ Broadside.Viewer.Maui.PdfSidebar.Search.get -> Broadside.Viewer.Maui.PdfSearchPanel!
+ Broadside.Viewer.Maui.PdfSidebar.SelectedIndex.get -> int
+ Broadside.Viewer.Maui.PdfSidebar.SelectedIndex.set -> void
+ Broadside.Viewer.Maui.PdfSidebar.Thumbnails.get -> Broadside.Viewer.Maui.PdfThumbnailsPanel!
+ Broadside.Viewer.Maui.PdfSidebar.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfSidebar.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfToolbar
+ Broadside.Viewer.Maui.PdfToolbar.Dispose() -> void
+ Broadside.Viewer.Maui.PdfToolbar.ItemTemplate.get -> Microsoft.Maui.Controls.DataTemplate?
+ Broadside.Viewer.Maui.PdfToolbar.ItemTemplate.set -> void
+ Broadside.Viewer.Maui.PdfToolbar.Options.get -> Broadside.Viewer.ViewerToolbarOptions?
+ Broadside.Viewer.Maui.PdfToolbar.Options.set -> void
+ Broadside.Viewer.Maui.PdfToolbar.PdfToolbar() -> void
+ Broadside.Viewer.Maui.PdfToolbar.Toolbar.get -> Broadside.Viewer.ViewerToolbar?
+ Broadside.Viewer.Maui.PdfToolbar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Maui.PdfToolbar.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfView.ActiveTheme.get -> Broadside.Viewer.ViewerTheme!
+ Broadside.Viewer.Maui.PdfView.ApplyRedactionsAsync(System.IO.Stream! output, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.RedactionResult?>!
+ Broadside.Viewer.Maui.PdfView.CertificateRequested -> System.EventHandler<Broadside.Viewer.CertificateRequestedEventArgs!>?
+ Broadside.Viewer.Maui.PdfView.Closing -> System.EventHandler<Broadside.Viewer.DocumentClosingEventArgs!>?
+ Broadside.Viewer.Maui.PdfView.ContentEditing.get -> Broadside.Viewer.ContentEditing?
+ Broadside.Viewer.Maui.PdfView.DataExchange.get -> Broadside.Viewer.DocumentDataExchange?
+ Broadside.Viewer.Maui.PdfView.DataImportOptions.get -> Broadside.Viewer.DataImportOptions?
+ Broadside.Viewer.Maui.PdfView.DataImportOptions.set -> void
+ Broadside.Viewer.Maui.PdfView.FormDesigner.get -> Broadside.Viewer.FormDesigner?
+ Broadside.Viewer.Maui.PdfView.ImportDataAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DataImportResult?>!
+ Broadside.Viewer.Maui.PdfView.OpenFileAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Maui.PdfView.PasswordPrompt.get -> Broadside.Viewer.IPasswordPrompt?
+ Broadside.Viewer.Maui.PdfView.PasswordPrompt.set -> void
+ Broadside.Viewer.Maui.PdfView.Redaction.get -> Broadside.Viewer.RedactionSession?
+ Broadside.Viewer.Maui.PdfView.RedactionConfirmationRequested -> System.EventHandler<Broadside.Viewer.RedactionConfirmationEventArgs!>?
+ Broadside.Viewer.Maui.PdfView.ReflowTextScale.get -> double
+ Broadside.Viewer.Maui.PdfView.ReflowTextScale.set -> void
+ Broadside.Viewer.Maui.PdfView.SaveAsAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Maui.PdfView.SaveDataAsync(Broadside.Viewer.ViewerDataContent content, Broadside.Viewer.ViewerDataFormat format, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Maui.PdfView.ShowSignatureDialogAsync(Broadside.Viewer.SignaturePlacement? placement = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfView.SignAsync(Broadside.Signatures.IPdfSigner! signer, Broadside.Viewer.SigningRequest! request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Maui.PdfView.SignatureRequested -> System.EventHandler<Broadside.Viewer.SignaturePlacementEventArgs!>?
+ Broadside.Viewer.Maui.PdfView.Signing.get -> Broadside.Viewer.SigningFlow?
+ Broadside.Viewer.Maui.PdfView.Tools.get -> Broadside.Viewer.AnnotationTools?
+ Broadside.Viewer.Maui.PdfView.ViewMode.get -> Broadside.Viewer.ViewMode
+ Broadside.Viewer.Maui.PdfView.ViewMode.set -> void
+ Broadside.Viewer.Maui.SignatureDialog
+ Broadside.Viewer.Maui.SignatureDialog.Completed -> System.EventHandler?
+ Broadside.Viewer.Maui.SignatureDialog.Model.get -> Broadside.Viewer.SignatureDialogModel!
+ Broadside.Viewer.Maui.SignatureDialog.Result.get -> Broadside.Viewer.Maui.SignatureDialogResult
+ Broadside.Viewer.Maui.SignatureDialog.SignatureDialog(Broadside.Viewer.SignatureDialogModel! model) -> void
+ Broadside.Viewer.Maui.SignatureDialog.SignatureDialog(Broadside.Viewer.SignatureDialogModel! model, Broadside.Viewer.IDocumentViewer? viewer) -> void
+ Broadside.Viewer.Maui.SignatureDialogResult
+ Broadside.Viewer.Maui.SignatureDialogResult.Canceled = 0 -> Broadside.Viewer.Maui.SignatureDialogResult
+ Broadside.Viewer.Maui.SignatureDialogResult.Digital = 2 -> Broadside.Viewer.Maui.SignatureDialogResult
+ Broadside.Viewer.Maui.SignatureDialogResult.Electronic = 1 -> Broadside.Viewer.Maui.SignatureDialogResult
+ Broadside.Viewer.Maui.ViewerThemeKeys
+ const Broadside.Viewer.Maui.PdfCompareView.NarrowWidth = 640 -> double
+ const Broadside.Viewer.Maui.ViewerThemeKeys.AccentBrush = "BroadsideViewerAccentBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.BackgroundBrush = "BroadsideViewerBackgroundBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.ChromeBrush = "BroadsideViewerChromeBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.ChromeTextBrush = "BroadsideViewerChromeTextBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.CurrentMatchBrush = "BroadsideViewerCurrentMatchBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.FocusBrush = "BroadsideViewerFocusBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.PaperBrush = "BroadsideViewerPaperBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.SearchMatchBrush = "BroadsideViewerSearchMatchBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.SelectionBrush = "BroadsideViewerSelectionBrush" -> string!
+ const Broadside.Viewer.Maui.ViewerThemeKeys.ShadowBrush = "BroadsideViewerShadowBrush" -> string!
+ static readonly Broadside.Viewer.Maui.PdfAttachmentsPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfFormDesignerPane.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfLayersPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfPageOrganizer.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfSidebar.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfToolbar.ItemTemplateProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfToolbar.OptionsProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfToolbar.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfView.ReflowTextScaleProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfView.ViewModeProperty -> Microsoft.Maui.Controls.BindableProperty!
```

</details>

<details><summary><code>Broadside.Viewer.Uno</code>: 159 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Uno.PdfAnnotationsPanel
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.CommentAuthor.get -> string?
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.CommentAuthor.set -> void
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.Count.get -> int
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.OpenThread.get -> Broadside.Viewer.CommentThread?
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.PdfAnnotationsPanel() -> void
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.ThreadCount.get -> int
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfAnnotationsPanel.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfAttachmentsPanel
+ Broadside.Viewer.Uno.PdfAttachmentsPanel.Count.get -> int
+ Broadside.Viewer.Uno.PdfAttachmentsPanel.Opening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Uno.PdfAttachmentsPanel.PdfAttachmentsPanel() -> void
+ Broadside.Viewer.Uno.PdfAttachmentsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfAttachmentsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfAttachmentsPanel.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfCompareView
+ Broadside.Viewer.Uno.PdfCompareView.Close() -> void
+ Broadside.Viewer.Uno.PdfCompareView.CompareAsync(Broadside.Viewer.DocumentSession! original, Broadside.Viewer.DocumentSession! revised, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Uno.PdfCompareView.CompareFilesAsync(string! originalPath, string! revisedPath, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Uno.PdfCompareView.CompareOptions.get -> Broadside.Viewer.CompareOptions?
+ Broadside.Viewer.Uno.PdfCompareView.CompareOptions.set -> void
+ Broadside.Viewer.Uno.PdfCompareView.Comparison.get -> Broadside.Viewer.DocumentComparison?
+ Broadside.Viewer.Uno.PdfCompareView.ComparisonChanged -> System.EventHandler?
+ Broadside.Viewer.Uno.PdfCompareView.CurrentChange.get -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Uno.PdfCompareView.GoTo(Broadside.Viewer.CompareChange? change) -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Uno.PdfCompareView.Mode.get -> Broadside.Viewer.CompareMode
+ Broadside.Viewer.Uno.PdfCompareView.Mode.set -> void
+ Broadside.Viewer.Uno.PdfCompareView.NextChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Uno.PdfCompareView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Uno.PdfCompareView.Options.set -> void
+ Broadside.Viewer.Uno.PdfCompareView.OriginalView.get -> Broadside.Viewer.Uno.PdfView!
+ Broadside.Viewer.Uno.PdfCompareView.OverlayImage.get -> Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap?
+ Broadside.Viewer.Uno.PdfCompareView.OverlayOpacity.get -> double
+ Broadside.Viewer.Uno.PdfCompareView.OverlayOpacity.set -> void
+ Broadside.Viewer.Uno.PdfCompareView.PdfCompareView() -> void
+ Broadside.Viewer.Uno.PdfCompareView.PreviousChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Uno.PdfCompareView.RevisedView.get -> Broadside.Viewer.Uno.PdfView!
+ Broadside.Viewer.Uno.PdfCompareView.Sync.get -> Broadside.Viewer.CompareViewSync?
+ Broadside.Viewer.Uno.PdfFormDesignerPane
+ Broadside.Viewer.Uno.PdfFormDesignerPane.Apply() -> bool
+ Broadside.Viewer.Uno.PdfFormDesignerPane.PdfFormDesignerPane() -> void
+ Broadside.Viewer.Uno.PdfFormDesignerPane.Shown.get -> Broadside.Viewer.FormFieldProperties?
+ Broadside.Viewer.Uno.PdfFormDesignerPane.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfFormDesignerPane.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfLayersPanel
+ Broadside.Viewer.Uno.PdfLayersPanel.PdfLayersPanel() -> void
+ Broadside.Viewer.Uno.PdfLayersPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfLayersPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfLayersPanel.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfOutlinePanel
+ Broadside.Viewer.Uno.PdfOutlinePanel.PdfOutlinePanel() -> void
+ Broadside.Viewer.Uno.PdfOutlinePanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfOutlinePanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfOutlinePanel.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfOutlinePanel.VisibleCount.get -> int
+ Broadside.Viewer.Uno.PdfPageOrganizer
+ Broadside.Viewer.Uno.PdfPageOrganizer.DeleteSelected() -> bool
+ Broadside.Viewer.Uno.PdfPageOrganizer.InsertBlank(int atIndex) -> int
+ Broadside.Viewer.Uno.PdfPageOrganizer.InsertFromFileAsync(int atIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Uno.PdfPageOrganizer.OpenRequested -> System.EventHandler<Broadside.Viewer.PageOpenRequestedEventArgs!>?
+ Broadside.Viewer.Uno.PdfPageOrganizer.Organizer.get -> Broadside.Viewer.PageOrganizer?
+ Broadside.Viewer.Uno.PdfPageOrganizer.PdfPageOrganizer() -> void
+ Broadside.Viewer.Uno.PdfPageOrganizer.RotateSelected(int quarterTurns) -> bool
+ Broadside.Viewer.Uno.PdfPageOrganizer.Viewer.get -> Broadside.Viewer.Uno.PdfView?
+ Broadside.Viewer.Uno.PdfPageOrganizer.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfSearchPanel
+ Broadside.Viewer.Uno.PdfSearchPanel.PdfSearchPanel() -> void
+ Broadside.Viewer.Uno.PdfSearchPanel.ResultCount.get -> int
+ Broadside.Viewer.Uno.PdfSearchPanel.Search(string! query) -> void
+ Broadside.Viewer.Uno.PdfSearchPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfSearchPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfSearchPanel.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfSidebar
+ Broadside.Viewer.Uno.PdfSidebar.AttachmentOpening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Uno.PdfSidebar.CommentAuthor.get -> string?
+ Broadside.Viewer.Uno.PdfSidebar.CommentAuthor.set -> void
+ Broadside.Viewer.Uno.PdfSidebar.PdfSidebar() -> void
+ Broadside.Viewer.Uno.PdfSidebar.SelectedPanel.get -> Broadside.Viewer.SidebarPanels
+ Broadside.Viewer.Uno.PdfSidebar.SelectedPanel.set -> void
+ Broadside.Viewer.Uno.PdfSidebar.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfSidebar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfSidebar.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfThumbnailsPanel
+ Broadside.Viewer.Uno.PdfThumbnailsPanel.PageCount.get -> int
+ Broadside.Viewer.Uno.PdfThumbnailsPanel.PdfThumbnailsPanel() -> void
+ Broadside.Viewer.Uno.PdfThumbnailsPanel.RenderedCount.get -> int
+ Broadside.Viewer.Uno.PdfThumbnailsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Uno.PdfThumbnailsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfThumbnailsPanel.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfToolbar
+ Broadside.Viewer.Uno.PdfToolbar.ItemTemplateSelector.get -> Microsoft.UI.Xaml.Controls.DataTemplateSelector?
+ Broadside.Viewer.Uno.PdfToolbar.ItemTemplateSelector.set -> void
+ Broadside.Viewer.Uno.PdfToolbar.Options.get -> Broadside.Viewer.ViewerToolbarOptions?
+ Broadside.Viewer.Uno.PdfToolbar.Options.set -> void
+ Broadside.Viewer.Uno.PdfToolbar.PdfToolbar() -> void
+ Broadside.Viewer.Uno.PdfToolbar.Toolbar.get -> Broadside.Viewer.ViewerToolbar?
+ Broadside.Viewer.Uno.PdfToolbar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Uno.PdfToolbar.Viewer.set -> void
+ Broadside.Viewer.Uno.PdfView.ApplyRedactionsAsync(System.IO.Stream! output, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.RedactionResult?>!
+ Broadside.Viewer.Uno.PdfView.CertificateRequested -> System.EventHandler<Broadside.Viewer.CertificateRequestedEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.Closing -> System.EventHandler<Broadside.Viewer.DocumentClosingEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.ContentEditing.get -> Broadside.Viewer.ContentEditing?
+ Broadside.Viewer.Uno.PdfView.DataExchange.get -> Broadside.Viewer.DocumentDataExchange?
+ Broadside.Viewer.Uno.PdfView.DataImportOptions.get -> Broadside.Viewer.DataImportOptions?
+ Broadside.Viewer.Uno.PdfView.DataImportOptions.set -> void
+ Broadside.Viewer.Uno.PdfView.FormDesigner.get -> Broadside.Viewer.FormDesigner?
+ Broadside.Viewer.Uno.PdfView.ImportDataAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DataImportResult?>!
+ Broadside.Viewer.Uno.PdfView.OpenFileAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Uno.PdfView.PasswordPrompt.get -> Broadside.Viewer.IPasswordPrompt?
+ Broadside.Viewer.Uno.PdfView.PasswordPrompt.set -> void
+ Broadside.Viewer.Uno.PdfView.Redaction.get -> Broadside.Viewer.RedactionSession?
+ Broadside.Viewer.Uno.PdfView.RedactionConfirmationRequested -> System.EventHandler<Broadside.Viewer.RedactionConfirmationEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.ReflowTextScale.get -> double
+ Broadside.Viewer.Uno.PdfView.ReflowTextScale.set -> void
+ Broadside.Viewer.Uno.PdfView.SaveAsAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Uno.PdfView.SaveDataAsync(Broadside.Viewer.ViewerDataContent content, Broadside.Viewer.ViewerDataFormat format, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Uno.PdfView.ShowSignatureDialogAsync(Broadside.Viewer.SignaturePlacement? placement = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Uno.PdfView.SignAsync(Broadside.Signatures.IPdfSigner! signer, Broadside.Viewer.SigningRequest! request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Uno.PdfView.SignatureRequested -> System.EventHandler<Broadside.Viewer.SignaturePlacementEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.Signing.get -> Broadside.Viewer.SigningFlow?
+ Broadside.Viewer.Uno.PdfView.Tools.get -> Broadside.Viewer.AnnotationTools?
+ Broadside.Viewer.Uno.PdfView.ViewMode.get -> Broadside.Viewer.ViewMode
+ Broadside.Viewer.Uno.PdfView.ViewMode.set -> void
+ Broadside.Viewer.Uno.SignatureDialog
+ Broadside.Viewer.Uno.SignatureDialog.Model.get -> Broadside.Viewer.SignatureDialogModel!
+ Broadside.Viewer.Uno.SignatureDialog.Result.get -> Broadside.Viewer.Uno.SignatureDialogResult
+ Broadside.Viewer.Uno.SignatureDialog.SignatureDialog(Broadside.Viewer.SignatureDialogModel! model) -> void
+ Broadside.Viewer.Uno.SignatureDialogResult
+ Broadside.Viewer.Uno.SignatureDialogResult.Canceled = 0 -> Broadside.Viewer.Uno.SignatureDialogResult
+ Broadside.Viewer.Uno.SignatureDialogResult.Digital = 2 -> Broadside.Viewer.Uno.SignatureDialogResult
+ Broadside.Viewer.Uno.SignatureDialogResult.Electronic = 1 -> Broadside.Viewer.Uno.SignatureDialogResult
+ Broadside.Viewer.Uno.ViewerThemeKeys
+ const Broadside.Viewer.Uno.PdfCompareView.NarrowWidth = 640 -> double
+ const Broadside.Viewer.Uno.ViewerThemeKeys.AccentBrush = "BroadsideViewerAccentBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.BackgroundBrush = "BroadsideViewerBackgroundBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.ChromeBrush = "BroadsideViewerChromeBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.ChromeTextBrush = "BroadsideViewerChromeTextBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.CurrentMatchBrush = "BroadsideViewerCurrentMatchBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.FocusBrush = "BroadsideViewerFocusBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.PaperBrush = "BroadsideViewerPaperBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.SearchMatchBrush = "BroadsideViewerSearchMatchBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.SelectionBrush = "BroadsideViewerSelectionBrush" -> string!
+ const Broadside.Viewer.Uno.ViewerThemeKeys.ShadowBrush = "BroadsideViewerShadowBrush" -> string!
+ static readonly Broadside.Viewer.Uno.PdfAnnotationsPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfAttachmentsPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfFormDesignerPane.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfLayersPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfOutlinePanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfPageOrganizer.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfSearchPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfSidebar.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfThumbnailsPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfToolbar.ItemTemplateSelectorProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfToolbar.OptionsProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfToolbar.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.ReflowTextScaleProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.ViewModeProperty -> Microsoft.UI.Xaml.DependencyProperty!
```

</details>

<details><summary><code>Broadside.Viewer.WinUI</code>: 167 added, 0 removed</summary>

```diff
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.CommentAuthor.get -> string?
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.CommentAuthor.set -> void
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.Count.get -> int
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.OpenThread.get -> Broadside.Viewer.CommentThread?
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.PdfAnnotationsPanel() -> void
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.ThreadCount.get -> int
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfAnnotationsPanel.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.Count.get -> int
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.Opening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.PdfAttachmentsPanel() -> void
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfAttachmentsPanel.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfCompareView
+ Broadside.Viewer.WinUI.PdfCompareView.CompareAsync(Broadside.Viewer.DocumentSession! original, Broadside.Viewer.DocumentSession! revised, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.WinUI.PdfCompareView.CompareFilesAsync(string! originalPath, string! revisedPath, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.WinUI.PdfCompareView.CompareOptions.get -> Broadside.Viewer.CompareOptions?
+ Broadside.Viewer.WinUI.PdfCompareView.CompareOptions.set -> void
+ Broadside.Viewer.WinUI.PdfCompareView.Comparison.get -> Broadside.Viewer.DocumentComparison?
+ Broadside.Viewer.WinUI.PdfCompareView.ComparisonChanged -> System.EventHandler?
+ Broadside.Viewer.WinUI.PdfCompareView.CurrentChange.get -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.WinUI.PdfCompareView.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfCompareView.GoTo(Broadside.Viewer.CompareChange? change) -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.WinUI.PdfCompareView.Mode.get -> Broadside.Viewer.CompareMode
+ Broadside.Viewer.WinUI.PdfCompareView.Mode.set -> void
+ Broadside.Viewer.WinUI.PdfCompareView.NextChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.WinUI.PdfCompareView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.WinUI.PdfCompareView.Options.set -> void
+ Broadside.Viewer.WinUI.PdfCompareView.OriginalView.get -> Broadside.Viewer.WinUI.PdfView!
+ Broadside.Viewer.WinUI.PdfCompareView.OverlayImage.get -> Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap?
+ Broadside.Viewer.WinUI.PdfCompareView.OverlayOpacity.get -> double
+ Broadside.Viewer.WinUI.PdfCompareView.OverlayOpacity.set -> void
+ Broadside.Viewer.WinUI.PdfCompareView.PdfCompareView() -> void
+ Broadside.Viewer.WinUI.PdfCompareView.PreviousChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.WinUI.PdfCompareView.RevisedView.get -> Broadside.Viewer.WinUI.PdfView!
+ Broadside.Viewer.WinUI.PdfCompareView.Sync.get -> Broadside.Viewer.CompareViewSync?
+ Broadside.Viewer.WinUI.PdfFormDesignerPane
+ Broadside.Viewer.WinUI.PdfFormDesignerPane.Apply() -> bool
+ Broadside.Viewer.WinUI.PdfFormDesignerPane.PdfFormDesignerPane() -> void
+ Broadside.Viewer.WinUI.PdfFormDesignerPane.Shown.get -> Broadside.Viewer.FormFieldProperties?
+ Broadside.Viewer.WinUI.PdfFormDesignerPane.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfFormDesignerPane.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfLayersPanel
+ Broadside.Viewer.WinUI.PdfLayersPanel.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfLayersPanel.PdfLayersPanel() -> void
+ Broadside.Viewer.WinUI.PdfLayersPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfLayersPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfLayersPanel.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfOutlinePanel
+ Broadside.Viewer.WinUI.PdfOutlinePanel.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfOutlinePanel.PdfOutlinePanel() -> void
+ Broadside.Viewer.WinUI.PdfOutlinePanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfOutlinePanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfOutlinePanel.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfOutlinePanel.VisibleCount.get -> int
+ Broadside.Viewer.WinUI.PdfPageOrganizer
+ Broadside.Viewer.WinUI.PdfPageOrganizer.DeleteSelected() -> bool
+ Broadside.Viewer.WinUI.PdfPageOrganizer.InsertBlank(int atIndex) -> int
+ Broadside.Viewer.WinUI.PdfPageOrganizer.InsertFromFileAsync(int atIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.WinUI.PdfPageOrganizer.OpenRequested -> System.EventHandler<Broadside.Viewer.PageOpenRequestedEventArgs!>?
+ Broadside.Viewer.WinUI.PdfPageOrganizer.Organizer.get -> Broadside.Viewer.PageOrganizer?
+ Broadside.Viewer.WinUI.PdfPageOrganizer.PdfPageOrganizer() -> void
+ Broadside.Viewer.WinUI.PdfPageOrganizer.RotateSelected(int quarterTurns) -> bool
+ Broadside.Viewer.WinUI.PdfPageOrganizer.Viewer.get -> Broadside.Viewer.WinUI.PdfView?
+ Broadside.Viewer.WinUI.PdfPageOrganizer.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfSearchPanel
+ Broadside.Viewer.WinUI.PdfSearchPanel.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfSearchPanel.PdfSearchPanel() -> void
+ Broadside.Viewer.WinUI.PdfSearchPanel.ResultCount.get -> int
+ Broadside.Viewer.WinUI.PdfSearchPanel.Search(string! query) -> void
+ Broadside.Viewer.WinUI.PdfSearchPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfSearchPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfSearchPanel.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfSidebar
+ Broadside.Viewer.WinUI.PdfSidebar.AttachmentOpening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.WinUI.PdfSidebar.CommentAuthor.get -> string?
+ Broadside.Viewer.WinUI.PdfSidebar.CommentAuthor.set -> void
+ Broadside.Viewer.WinUI.PdfSidebar.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfSidebar.PdfSidebar() -> void
+ Broadside.Viewer.WinUI.PdfSidebar.SelectedPanel.get -> Broadside.Viewer.SidebarPanels
+ Broadside.Viewer.WinUI.PdfSidebar.SelectedPanel.set -> void
+ Broadside.Viewer.WinUI.PdfSidebar.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfSidebar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfSidebar.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.PageCount.get -> int
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.PdfThumbnailsPanel() -> void
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.RenderedCount.get -> int
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfThumbnailsPanel.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfToolbar
+ Broadside.Viewer.WinUI.PdfToolbar.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfToolbar.ItemTemplateSelector.get -> Microsoft.UI.Xaml.Controls.DataTemplateSelector?
+ Broadside.Viewer.WinUI.PdfToolbar.ItemTemplateSelector.set -> void
+ Broadside.Viewer.WinUI.PdfToolbar.Options.get -> Broadside.Viewer.ViewerToolbarOptions?
+ Broadside.Viewer.WinUI.PdfToolbar.Options.set -> void
+ Broadside.Viewer.WinUI.PdfToolbar.PdfToolbar() -> void
+ Broadside.Viewer.WinUI.PdfToolbar.Toolbar.get -> Broadside.Viewer.ViewerToolbar?
+ Broadside.Viewer.WinUI.PdfToolbar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.WinUI.PdfToolbar.Viewer.set -> void
+ Broadside.Viewer.WinUI.PdfView.ApplyRedactionsAsync(System.IO.Stream! output, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.RedactionResult?>!
+ Broadside.Viewer.WinUI.PdfView.CertificateRequested -> System.EventHandler<Broadside.Viewer.CertificateRequestedEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.Closing -> System.EventHandler<Broadside.Viewer.DocumentClosingEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.ContentEditing.get -> Broadside.Viewer.ContentEditing?
+ Broadside.Viewer.WinUI.PdfView.DataExchange.get -> Broadside.Viewer.DocumentDataExchange?
+ Broadside.Viewer.WinUI.PdfView.DataImportOptions.get -> Broadside.Viewer.DataImportOptions?
+ Broadside.Viewer.WinUI.PdfView.DataImportOptions.set -> void
+ Broadside.Viewer.WinUI.PdfView.FormDesigner.get -> Broadside.Viewer.FormDesigner?
+ Broadside.Viewer.WinUI.PdfView.ImportDataAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DataImportResult?>!
+ Broadside.Viewer.WinUI.PdfView.OpenFileAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.WinUI.PdfView.PasswordPrompt.get -> Broadside.Viewer.IPasswordPrompt?
+ Broadside.Viewer.WinUI.PdfView.PasswordPrompt.set -> void
+ Broadside.Viewer.WinUI.PdfView.Redaction.get -> Broadside.Viewer.RedactionSession?
+ Broadside.Viewer.WinUI.PdfView.RedactionConfirmationRequested -> System.EventHandler<Broadside.Viewer.RedactionConfirmationEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.ReflowTextScale.get -> double
+ Broadside.Viewer.WinUI.PdfView.ReflowTextScale.set -> void
+ Broadside.Viewer.WinUI.PdfView.SaveAsAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.WinUI.PdfView.SaveDataAsync(Broadside.Viewer.ViewerDataContent content, Broadside.Viewer.ViewerDataFormat format, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.WinUI.PdfView.ShowSignatureDialogAsync(Broadside.Viewer.SignaturePlacement? placement = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.WinUI.PdfView.SignAsync(Broadside.Signatures.IPdfSigner! signer, Broadside.Viewer.SigningRequest! request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.WinUI.PdfView.SignatureRequested -> System.EventHandler<Broadside.Viewer.SignaturePlacementEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.Signing.get -> Broadside.Viewer.SigningFlow?
+ Broadside.Viewer.WinUI.PdfView.Tools.get -> Broadside.Viewer.AnnotationTools?
+ Broadside.Viewer.WinUI.PdfView.ViewMode.get -> Broadside.Viewer.ViewMode
+ Broadside.Viewer.WinUI.PdfView.ViewMode.set -> void
+ Broadside.Viewer.WinUI.SignatureDialog
+ Broadside.Viewer.WinUI.SignatureDialog.Model.get -> Broadside.Viewer.SignatureDialogModel!
+ Broadside.Viewer.WinUI.SignatureDialog.Result.get -> Broadside.Viewer.WinUI.SignatureDialogResult
+ Broadside.Viewer.WinUI.SignatureDialog.SignatureDialog(Broadside.Viewer.SignatureDialogModel! model) -> void
+ Broadside.Viewer.WinUI.SignatureDialogResult
+ Broadside.Viewer.WinUI.SignatureDialogResult.Canceled = 0 -> Broadside.Viewer.WinUI.SignatureDialogResult
+ Broadside.Viewer.WinUI.SignatureDialogResult.Digital = 2 -> Broadside.Viewer.WinUI.SignatureDialogResult
+ Broadside.Viewer.WinUI.SignatureDialogResult.Electronic = 1 -> Broadside.Viewer.WinUI.SignatureDialogResult
+ Broadside.Viewer.WinUI.ViewerThemeKeys
+ const Broadside.Viewer.WinUI.PdfCompareView.NarrowWidth = 640 -> double
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.AccentBrush = "BroadsideViewerAccentBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.BackgroundBrush = "BroadsideViewerBackgroundBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.ChromeBrush = "BroadsideViewerChromeBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.ChromeTextBrush = "BroadsideViewerChromeTextBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.CurrentMatchBrush = "BroadsideViewerCurrentMatchBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.FocusBrush = "BroadsideViewerFocusBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.PaperBrush = "BroadsideViewerPaperBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.SearchMatchBrush = "BroadsideViewerSearchMatchBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.SelectionBrush = "BroadsideViewerSelectionBrush" -> string!
+ const Broadside.Viewer.WinUI.ViewerThemeKeys.ShadowBrush = "BroadsideViewerShadowBrush" -> string!
+ static readonly Broadside.Viewer.WinUI.PdfAnnotationsPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfAttachmentsPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfFormDesignerPane.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfLayersPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfOutlinePanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfPageOrganizer.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfSearchPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfSidebar.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfThumbnailsPanel.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfToolbar.ItemTemplateSelectorProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfToolbar.OptionsProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfToolbar.ViewerProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfView.ReflowTextScaleProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfView.ViewModeProperty -> Microsoft.UI.Xaml.DependencyProperty!
```

</details>

<details><summary><code>Broadside.Viewer.Wpf</code>: 169 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.CommentAuthor.get -> string?
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.CommentAuthor.set -> void
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.Count.get -> int
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.OpenThread.get -> Broadside.Viewer.CommentThread?
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.PdfAnnotationsPanel() -> void
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.ThreadCount.get -> int
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfAnnotationsPanel.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.Count.get -> int
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.Opening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.PdfAttachmentsPanel() -> void
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfAttachmentsPanel.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfCompareView
+ Broadside.Viewer.Wpf.PdfCompareView.CompareAsync(Broadside.Viewer.DocumentSession! original, Broadside.Viewer.DocumentSession! revised, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Wpf.PdfCompareView.CompareFilesAsync(string! originalPath, string! revisedPath, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Wpf.PdfCompareView.CompareOptions.get -> Broadside.Viewer.CompareOptions?
+ Broadside.Viewer.Wpf.PdfCompareView.CompareOptions.set -> void
+ Broadside.Viewer.Wpf.PdfCompareView.Comparison.get -> Broadside.Viewer.DocumentComparison?
+ Broadside.Viewer.Wpf.PdfCompareView.ComparisonChanged -> System.EventHandler?
+ Broadside.Viewer.Wpf.PdfCompareView.CurrentChange.get -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Wpf.PdfCompareView.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfCompareView.GoTo(Broadside.Viewer.CompareChange? change) -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Wpf.PdfCompareView.Mode.get -> Broadside.Viewer.CompareMode
+ Broadside.Viewer.Wpf.PdfCompareView.Mode.set -> void
+ Broadside.Viewer.Wpf.PdfCompareView.NextChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Wpf.PdfCompareView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Wpf.PdfCompareView.Options.set -> void
+ Broadside.Viewer.Wpf.PdfCompareView.OriginalView.get -> Broadside.Viewer.Wpf.PdfView!
+ Broadside.Viewer.Wpf.PdfCompareView.OverlayImage.get -> System.Windows.Media.Imaging.WriteableBitmap?
+ Broadside.Viewer.Wpf.PdfCompareView.OverlayOpacity.get -> double
+ Broadside.Viewer.Wpf.PdfCompareView.OverlayOpacity.set -> void
+ Broadside.Viewer.Wpf.PdfCompareView.PdfCompareView() -> void
+ Broadside.Viewer.Wpf.PdfCompareView.PreviousChange() -> Broadside.Viewer.CompareChange?
+ Broadside.Viewer.Wpf.PdfCompareView.RevisedView.get -> Broadside.Viewer.Wpf.PdfView!
+ Broadside.Viewer.Wpf.PdfCompareView.Sync.get -> Broadside.Viewer.CompareViewSync?
+ Broadside.Viewer.Wpf.PdfFormDesignerPane
+ Broadside.Viewer.Wpf.PdfFormDesignerPane.Apply() -> bool
+ Broadside.Viewer.Wpf.PdfFormDesignerPane.PdfFormDesignerPane() -> void
+ Broadside.Viewer.Wpf.PdfFormDesignerPane.Shown.get -> Broadside.Viewer.FormFieldProperties?
+ Broadside.Viewer.Wpf.PdfFormDesignerPane.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfFormDesignerPane.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfLayersPanel
+ Broadside.Viewer.Wpf.PdfLayersPanel.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfLayersPanel.PdfLayersPanel() -> void
+ Broadside.Viewer.Wpf.PdfLayersPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfLayersPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfLayersPanel.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfOutlinePanel
+ Broadside.Viewer.Wpf.PdfOutlinePanel.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfOutlinePanel.PdfOutlinePanel() -> void
+ Broadside.Viewer.Wpf.PdfOutlinePanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfOutlinePanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfOutlinePanel.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfOutlinePanel.VisibleCount.get -> int
+ Broadside.Viewer.Wpf.PdfPageOrganizer
+ Broadside.Viewer.Wpf.PdfPageOrganizer.DeleteSelected() -> bool
+ Broadside.Viewer.Wpf.PdfPageOrganizer.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfPageOrganizer.InsertBlank(int atIndex) -> int
+ Broadside.Viewer.Wpf.PdfPageOrganizer.InsertFromFileAsync(int atIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Wpf.PdfPageOrganizer.OpenRequested -> System.EventHandler<Broadside.Viewer.PageOpenRequestedEventArgs!>?
+ Broadside.Viewer.Wpf.PdfPageOrganizer.Organizer.get -> Broadside.Viewer.PageOrganizer?
+ Broadside.Viewer.Wpf.PdfPageOrganizer.PdfPageOrganizer() -> void
+ Broadside.Viewer.Wpf.PdfPageOrganizer.RotateSelected(int quarterTurns) -> bool
+ Broadside.Viewer.Wpf.PdfPageOrganizer.Viewer.get -> Broadside.Viewer.Wpf.PdfView?
+ Broadside.Viewer.Wpf.PdfPageOrganizer.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfSearchPanel
+ Broadside.Viewer.Wpf.PdfSearchPanel.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfSearchPanel.PdfSearchPanel() -> void
+ Broadside.Viewer.Wpf.PdfSearchPanel.ResultCount.get -> int
+ Broadside.Viewer.Wpf.PdfSearchPanel.Search(string! query) -> void
+ Broadside.Viewer.Wpf.PdfSearchPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfSearchPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfSearchPanel.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfSidebar
+ Broadside.Viewer.Wpf.PdfSidebar.AttachmentOpening -> System.EventHandler<Broadside.Viewer.AttachmentOpeningEventArgs!>?
+ Broadside.Viewer.Wpf.PdfSidebar.CommentAuthor.get -> string?
+ Broadside.Viewer.Wpf.PdfSidebar.CommentAuthor.set -> void
+ Broadside.Viewer.Wpf.PdfSidebar.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfSidebar.PdfSidebar() -> void
+ Broadside.Viewer.Wpf.PdfSidebar.SelectedPanel.get -> Broadside.Viewer.SidebarPanels
+ Broadside.Viewer.Wpf.PdfSidebar.SelectedPanel.set -> void
+ Broadside.Viewer.Wpf.PdfSidebar.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfSidebar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfSidebar.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.PageCount.get -> int
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.PdfThumbnailsPanel() -> void
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.RenderedCount.get -> int
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.Sidebar.get -> Broadside.Viewer.ViewerSidebar?
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfThumbnailsPanel.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfToolbar
+ Broadside.Viewer.Wpf.PdfToolbar.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfToolbar.ItemTemplateSelector.get -> System.Windows.Controls.DataTemplateSelector?
+ Broadside.Viewer.Wpf.PdfToolbar.ItemTemplateSelector.set -> void
+ Broadside.Viewer.Wpf.PdfToolbar.Options.get -> Broadside.Viewer.ViewerToolbarOptions?
+ Broadside.Viewer.Wpf.PdfToolbar.Options.set -> void
+ Broadside.Viewer.Wpf.PdfToolbar.PdfToolbar() -> void
+ Broadside.Viewer.Wpf.PdfToolbar.Toolbar.get -> Broadside.Viewer.ViewerToolbar?
+ Broadside.Viewer.Wpf.PdfToolbar.Viewer.get -> Broadside.Viewer.IDocumentViewer?
+ Broadside.Viewer.Wpf.PdfToolbar.Viewer.set -> void
+ Broadside.Viewer.Wpf.PdfView.ApplyRedactionsAsync(System.IO.Stream! output, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.RedactionResult?>!
+ Broadside.Viewer.Wpf.PdfView.CertificateRequested -> System.EventHandler<Broadside.Viewer.CertificateRequestedEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.Closing -> System.EventHandler<Broadside.Viewer.DocumentClosingEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.ContentEditing.get -> Broadside.Viewer.ContentEditing?
+ Broadside.Viewer.Wpf.PdfView.DataExchange.get -> Broadside.Viewer.DocumentDataExchange?
+ Broadside.Viewer.Wpf.PdfView.DataImportOptions.get -> Broadside.Viewer.DataImportOptions?
+ Broadside.Viewer.Wpf.PdfView.DataImportOptions.set -> void
+ Broadside.Viewer.Wpf.PdfView.FormDesigner.get -> Broadside.Viewer.FormDesigner?
+ Broadside.Viewer.Wpf.PdfView.ImportDataAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DataImportResult?>!
+ Broadside.Viewer.Wpf.PdfView.OpenFileAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Wpf.PdfView.PasswordPrompt.get -> Broadside.Viewer.IPasswordPrompt?
+ Broadside.Viewer.Wpf.PdfView.PasswordPrompt.set -> void
+ Broadside.Viewer.Wpf.PdfView.Redaction.get -> Broadside.Viewer.RedactionSession?
+ Broadside.Viewer.Wpf.PdfView.RedactionConfirmationRequested -> System.EventHandler<Broadside.Viewer.RedactionConfirmationEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.ReflowTextScale.get -> double
+ Broadside.Viewer.Wpf.PdfView.ReflowTextScale.set -> void
+ Broadside.Viewer.Wpf.PdfView.SaveAsAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Wpf.PdfView.SaveDataAsync(Broadside.Viewer.ViewerDataContent content, Broadside.Viewer.ViewerDataFormat format, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Wpf.PdfView.ShowSignatureDialog(Broadside.Viewer.SignaturePlacement? placement = null) -> void
+ Broadside.Viewer.Wpf.PdfView.SignAsync(Broadside.Signatures.IPdfSigner! signer, Broadside.Viewer.SigningRequest! request, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ Broadside.Viewer.Wpf.PdfView.SignatureRequested -> System.EventHandler<Broadside.Viewer.SignaturePlacementEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.Signing.get -> Broadside.Viewer.SigningFlow?
+ Broadside.Viewer.Wpf.PdfView.Tools.get -> Broadside.Viewer.AnnotationTools?
+ Broadside.Viewer.Wpf.PdfView.ViewMode.get -> Broadside.Viewer.ViewMode
+ Broadside.Viewer.Wpf.PdfView.ViewMode.set -> void
+ Broadside.Viewer.Wpf.SignatureDialog
+ Broadside.Viewer.Wpf.SignatureDialog.Completed -> System.EventHandler?
+ Broadside.Viewer.Wpf.SignatureDialog.Model.get -> Broadside.Viewer.SignatureDialogModel!
+ Broadside.Viewer.Wpf.SignatureDialog.Result.get -> Broadside.Viewer.Wpf.SignatureDialogResult
+ Broadside.Viewer.Wpf.SignatureDialog.SignatureDialog(Broadside.Viewer.SignatureDialogModel! model) -> void
+ Broadside.Viewer.Wpf.SignatureDialogResult
+ Broadside.Viewer.Wpf.SignatureDialogResult.Canceled = 0 -> Broadside.Viewer.Wpf.SignatureDialogResult
+ Broadside.Viewer.Wpf.SignatureDialogResult.Digital = 2 -> Broadside.Viewer.Wpf.SignatureDialogResult
+ Broadside.Viewer.Wpf.SignatureDialogResult.Electronic = 1 -> Broadside.Viewer.Wpf.SignatureDialogResult
+ Broadside.Viewer.Wpf.ViewerThemeKeys
+ const Broadside.Viewer.Wpf.PdfCompareView.NarrowWidth = 640 -> double
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.AccentBrush = "BroadsideViewerAccentBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.BackgroundBrush = "BroadsideViewerBackgroundBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.ChromeBrush = "BroadsideViewerChromeBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.ChromeTextBrush = "BroadsideViewerChromeTextBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.CurrentMatchBrush = "BroadsideViewerCurrentMatchBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.FocusBrush = "BroadsideViewerFocusBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.PaperBrush = "BroadsideViewerPaperBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.SearchMatchBrush = "BroadsideViewerSearchMatchBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.SelectionBrush = "BroadsideViewerSelectionBrush" -> string!
+ const Broadside.Viewer.Wpf.ViewerThemeKeys.ShadowBrush = "BroadsideViewerShadowBrush" -> string!
+ static readonly Broadside.Viewer.Wpf.PdfAnnotationsPanel.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfAttachmentsPanel.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfFormDesignerPane.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfLayersPanel.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfOutlinePanel.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfPageOrganizer.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfSearchPanel.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfSidebar.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfThumbnailsPanel.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfToolbar.ItemTemplateSelectorProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfToolbar.OptionsProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfToolbar.ViewerProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.ReflowTextScaleProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.ViewModeProperty -> System.Windows.DependencyProperty!
```

</details>

## 1.0.0-rc.1 (2026-11-25)

Changes since [`v0.1.0-preview.10`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.10). Full diff: [`v0.1.0-preview.10...v1.0.0-rc.1`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.10...v1.0.0-rc.1).

### Breaking changes

- **api:** renamed WebGLRenderer to WebGLBackend, CoreGraphicsRenderer
- Public API removed or changed in `Broadside`, `Broadside.Layout`, `Broadside.Rendering`, `Broadside.Rendering.CoreGraphics`, `Broadside.Rendering.Direct2D`, `Broadside.Rendering.WebGL`, `Broadside.Viewer`, `Broadside.Viewer.Avalonia`, `Broadside.Viewer.Blazor`, `Broadside.Viewer.Maui`, `Broadside.Viewer.Uno`, `Broadside.Viewer.WinUI`, `Broadside.Viewer.Wpf`: see Public API below.

### Features

- **api:** review and freeze the v1 public API ([#262](https://github.com/michaelstonis/Broadside/issues/262))
- **images:** extract painted images from pages and save PdfImage as PNG or JPEG ([#607](https://github.com/michaelstonis/Broadside/issues/607)) ([#608](https://github.com/michaelstonis/Broadside/issues/608))
- **release:** generated release notes, changelog, PR title and DCO checks ([#264](https://github.com/michaelstonis/Broadside/issues/264))

### Fixes

- **diagnostics:** make the core assembly build reproducibly ([#265](https://github.com/michaelstonis/Broadside/issues/265))
- **fuzz:** fix the release-candidate fuzz findings that are library or harness bugs ([#620](https://github.com/michaelstonis/Broadside/issues/620))
- **fuzz:** fix the follow-up release-candidate fuzz findings ([#620](https://github.com/michaelstonis/Broadside/issues/620))
- **release:** list a change landed on two branches once; exempt CHANGELOG.md from the ADR check ([#264](https://github.com/michaelstonis/Broadside/issues/264))
- **security:** close the unsafe and pooled buffer review findings ([#274](https://github.com/michaelstonis/Broadside/issues/274))
- **viewer:** pack a padded caller-memory tile before WPF reads it ([#274](https://github.com/michaelstonis/Broadside/issues/274))
- **viewer:** release the window's scaling event and yield search on the slice budget ([#599](https://github.com/michaelstonis/Broadside/issues/599), [#600](https://github.com/michaelstonis/Broadside/issues/600))
- **writing:** refuse an incremental update of a file with a damaged Encrypt entry ([#620](https://github.com/michaelstonis/Broadside/issues/620))
- **writing:** refuse an incremental update of a rebuilt cross-reference ([#620](https://github.com/michaelstonis/Broadside/issues/620))

### Performance

- **functions:** Type 4 programs as registers; no allocation for repeated diagnostics ([#612](https://github.com/michaelstonis/Broadside/issues/612))
- **rendering:** remember tint transform results per thread ([#602](https://github.com/michaelstonis/Broadside/issues/602))
- **rendering:** paint a lone tile from the cell and composite tiled runs a row at a time ([#603](https://github.com/michaelstonis/Broadside/issues/603)) ([#610](https://github.com/michaelstonis/Broadside/issues/610))
- **rendering:** faster patch meshes and CMYK group conversion ([#611](https://github.com/michaelstonis/Broadside/issues/611))
- **rendering:** blend a run of equal pixel pairs once ([#602](https://github.com/michaelstonis/Broadside/issues/602)) ([#613](https://github.com/michaelstonis/Broadside/issues/613))

### Refactoring

- **layout:** ship the document builder as stable API

### Documentation

- **conformance:** record the refused incremental update of a damaged Encrypt entry ([#620](https://github.com/michaelstonis/Broadside/issues/620))
- **diagnostics:** publish the diagnostic-code catalog with its stability policy ([#263](https://github.com/michaelstonis/Broadside/issues/263))
- **guides:** writing, editing, extraction, accessibility, signatures and viewers guides ([#269](https://github.com/michaelstonis/Broadside/issues/269), [#270](https://github.com/michaelstonis/Broadside/issues/270))
- **known-limitations:** slow hostile inputs ([#620](https://github.com/michaelstonis/Broadside/issues/620))
- **packaging:** note what the reproducible-build check caught ([#265](https://github.com/michaelstonis/Broadside/issues/265))
- **packaging:** the viewer packages ship in v1.0 ([#265](https://github.com/michaelstonis/Broadside/issues/265))
- **release:** 1.0 release-candidate notes, gate checklist and GA criteria ([#276](https://github.com/michaelstonis/Broadside/issues/276))
- **release:** gate checklist wording passes check-adr-refs
- **release:** link the RC gate runs in the v1.0.0-rc.1 checklist
- **release:** best-effort support, no soak period or support windows
- **rendering:** use the renamed native backends in the rendering guide ([#262](https://github.com/michaelstonis/Broadside/issues/262))
- **security:** threat model, resource limit inventory and 1.x security policy ([#273](https://github.com/michaelstonis/Broadside/issues/273))
- **security:** drop committed fix windows from the security policy ([#273](https://github.com/michaelstonis/Broadside/issues/273))
- **security:** fuzzing coverage report and full run, with seeds for low-coverage targets ([#274](https://github.com/michaelstonis/Broadside/issues/274))
- **site:** guide structure, compiled samples, getting started and reading ([#267](https://github.com/michaelstonis/Broadside/issues/267))
- **site:** require the performance and untrusted-files routes in check-docs ([#267](https://github.com/michaelstonis/Broadside/issues/267))
- **site:** rendering guide for every backend ([#268](https://github.com/michaelstonis/Broadside/issues/268))
- **site:** editing guide uses WriteAppearances after the [#262](https://github.com/michaelstonis/Broadside/issues/262) rename

### Tests

- **api:** API review checklist and automated API guards ([#261](https://github.com/michaelstonis/Broadside/issues/261))
- **api:** keep the guard's rule key clear of the diagnostic-name pattern ([#261](https://github.com/michaelstonis/Broadside/issues/261))
- **fuzz:** map every parser to a target, add coverage report tooling ([#274](https://github.com/michaelstonis/Broadside/issues/274))
- **fuzz:** seed the image readers from the test suites and judge each target on the parsers it owns ([#274](https://github.com/michaelstonis/Broadside/issues/274))
- **fuzz:** small limits for whole-file targets and two looser oracles ([#620](https://github.com/michaelstonis/Broadside/issues/620))
- **security:** name the page tree depth constant by the local naming rule ([#273](https://github.com/michaelstonis/Broadside/issues/273))
- **viewer-blazor:** wait for ink on the remote first page instead of reading it once

### Benchmarks

- compare Broadside with PDFium and pdf.js for v1 ([#275](https://github.com/michaelstonis/Broadside/issues/275))
- **gate:** record the size probes after the v1 merges
- **gate:** record the document builder allocations after the [#620](https://github.com/michaelstonis/Broadside/issues/620) layout-table fix

### Build and CI

- verify trimming, Native AOT and WebAssembly on every target ([#272](https://github.com/michaelstonis/Broadside/issues/272))
- **packaging:** check packages, reproducibility and SBOM in release ([#265](https://github.com/michaelstonis/Broadside/issues/265))
- **packaging:** mask asset checkout times and except the WinUI viewer in the reproducibility check ([#265](https://github.com/michaelstonis/Broadside/issues/265))
- **packaging:** record the v1 API breaks against the preview baseline ([#262](https://github.com/michaelstonis/Broadside/issues/262))
- **pr-checks:** drop the DCO check; viewers ship in v1
- **viewer-maui:** drop the cross-target package validation suppressions the pack does not need
- **viewer-maui:** allow unused package validation suppressions

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.10...v1.0.0-rc.1)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 65 | 13 |
| `Broadside.Layout` | 2 | 1 |
| `Broadside.Rendering` | 23 | 1 |
| `Broadside.Rendering.CoreGraphics` | 12 | 12 |
| `Broadside.Rendering.Direct2D` | 19 | 19 |
| `Broadside.Rendering.WebGL` | 20 | 20 |
| `Broadside.Viewer` | 12 | 12 |
| `Broadside.Viewer.Avalonia` | 1 | 1 |
| `Broadside.Viewer.Blazor` | 3 | 3 |
| `Broadside.Viewer.Maui` | 4 | 4 |
| `Broadside.Viewer.Uno` | 1 | 1 |
| `Broadside.Viewer.WinUI` | 1 | 1 |
| `Broadside.Viewer.Wpf` | 1 | 1 |

<details><summary><code>Broadside</code>: 65 added, 13 removed</summary>

```diff
- Broadside.Forms.PdfChoiceField.GenerateAppearances() -> void
- Broadside.Forms.PdfTextField.GenerateAppearances() -> void
- Broadside.Forms.PdfToggleButtonField.GenerateAppearances() -> void
- Broadside.PdfDocument.AddEmbeddedFile(string! fileName, System.ReadOnlySpan<byte> contents, Broadside.PdfEmbeddedFileOptions? options = null) -> Broadside.PdfEmbeddedFileEntry!
- Broadside.PdfDocument.EmbedFont(System.ReadOnlyMemory<byte> program, int faceIndex = 0) -> Broadside.Fonts.PdfCanvasFont!
- Broadside.PdfDocument.EmbedTrueTypeFont(System.ReadOnlyMemory<byte> program, int faceIndex = 0) -> Broadside.Fonts.PdfCanvasFont!
- Broadside.PdfDocument.GetColorConverter(Broadside.Graphics.PdfColorSpace! source, Broadside.Graphics.ColorConversion conversion, Broadside.Graphics.PdfDefaultColorSpaces? defaults = null) -> Broadside.Graphics.PdfColorConverter!
- Broadside.PdfEngine.PdfEngine(Microsoft.Extensions.Options.IOptions<Broadside.PdfOptions!>! options, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory = null) -> void
- Broadside.PdfOptions.WithLoggerFactory(Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory) -> Broadside.PdfOptions!
- Broadside.PdfPage.CreateHitTestIndex(Broadside.Rendering.DisplayList! displayList, Broadside.PdfOptionalContentState? optionalContentState = null) -> Broadside.Rendering.HitTestIndex!
- Broadside.Rendering.DisplayList.BeginReplay(Broadside.Rendering.IRenderingBackend! backend, Broadside.PdfRectangle region, System.Threading.CancellationToken cancellationToken, System.IProgress<double>? progress) -> Broadside.Rendering.DisplayListReplay!
- Broadside.Rendering.DisplayList.BeginReplay(Broadside.Rendering.IRenderingBackend! backend, System.Threading.CancellationToken cancellationToken, System.IProgress<double>? progress) -> Broadside.Rendering.DisplayListReplay!
- Broadside.Rendering.DisplayList.Replay(Broadside.Rendering.IRenderingBackend! backend, System.Threading.CancellationToken cancellationToken, System.IProgress<double>? progress) -> void
+ Broadside.Diagnostics.DiagnosticCode.Description.get -> string?
+ Broadside.Forms.PdfChoiceField.WriteAppearances() -> void
+ Broadside.Forms.PdfTextField.WriteAppearances() -> void
+ Broadside.Forms.PdfToggleButtonField.WriteAppearances() -> void
+ Broadside.Images.ExtractedImage
+ Broadside.Images.ExtractedImage.Bounds.get -> Broadside.PdfRectangle
+ Broadside.Images.ExtractedImage.Ctm.get -> Broadside.Graphics.Matrix
+ Broadside.Images.ExtractedImage.DefaultColorSpaces.get -> Broadside.Graphics.PdfDefaultColorSpaces!
+ Broadside.Images.ExtractedImage.ExtractedImage() -> void
+ Broadside.Images.ExtractedImage.FillColor.get -> Broadside.Graphics.PdfColor
+ Broadside.Images.ExtractedImage.Flags.get -> Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ExtractedImage.Image.get -> Broadside.Images.PdfImage!
+ Broadside.Images.ExtractedImage.Name.get -> Broadside.Objects.CosName?
+ Broadside.Images.ExtractedImage.Quad.get -> Broadside.Graphics.Quad
+ Broadside.Images.ExtractedImage.RenderingIntent.get -> Broadside.Graphics.RenderingIntent
+ Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ExtractedImageFlags.Artifact = 8 -> Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ExtractedImageFlags.Hidden = 4 -> Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ExtractedImageFlags.ImageMask = 2 -> Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ExtractedImageFlags.Inline = 1 -> Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ExtractedImageFlags.None = 0 -> Broadside.Images.ExtractedImageFlags
+ Broadside.Images.ImageExtractionOptions
+ Broadside.Images.ImageExtractionOptions.ContentOptions.get -> Broadside.Content.ContentOptions?
+ Broadside.Images.ImageExtractionOptions.ContentOptions.set -> void
+ Broadside.Images.ImageExtractionOptions.ImageExtractionOptions() -> void
+ Broadside.Images.ImageExtractionOptions.IncludeArtifacts.get -> bool
+ Broadside.Images.ImageExtractionOptions.IncludeArtifacts.set -> void
+ Broadside.Images.ImageExtractionOptions.IncludeHiddenContent.get -> bool
+ Broadside.Images.ImageExtractionOptions.IncludeHiddenContent.set -> void
+ Broadside.Images.ImageExtractionOptions.IncludeImageMasks.get -> bool
+ Broadside.Images.ImageExtractionOptions.IncludeImageMasks.set -> void
+ Broadside.Images.ImageExtractionOptions.WithArtifacts(bool include = true) -> Broadside.Images.ImageExtractionOptions!
+ Broadside.Images.ImageExtractionOptions.WithContentOptions(Broadside.Content.ContentOptions? options) -> Broadside.Images.ImageExtractionOptions!
+ Broadside.Images.ImageExtractionOptions.WithHiddenContent(bool include = true) -> Broadside.Images.ImageExtractionOptions!
+ Broadside.Images.ImageExtractionOptions.WithImageMasks(bool include = true) -> Broadside.Images.ImageExtractionOptions!
+ Broadside.Images.ImageExtractor
+ Broadside.Images.ImageExtractor.Clear() -> void
+ Broadside.Images.ImageExtractor.ImageExtractor() -> void
+ Broadside.Images.ImageExtractor.ImageExtractor(Broadside.Images.ImageExtractionOptions! options) -> void
+ Broadside.Images.ImageExtractor.Images.get -> System.ReadOnlySpan<Broadside.Images.ExtractedImage>
+ Broadside.Images.PdfImage.Document.get -> Broadside.PdfDocument!
+ Broadside.Images.PdfImage.TryGetJpegData(out System.ReadOnlyMemory<byte> jpeg) -> bool
+ Broadside.PdfDocument.AddEmbeddedFile(string! fileName, System.ReadOnlySpan<byte> contents) -> Broadside.PdfEmbeddedFileEntry!
+ Broadside.PdfDocument.AddEmbeddedFile(string! fileName, System.ReadOnlySpan<byte> contents, Broadside.PdfEmbeddedFileOptions? options) -> Broadside.PdfEmbeddedFileEntry!
+ Broadside.PdfDocument.EmbedFont(System.ReadOnlyMemory<byte> program) -> Broadside.Fonts.PdfCanvasFont!
+ Broadside.PdfDocument.EmbedFont(System.ReadOnlyMemory<byte> program, int faceIndex) -> Broadside.Fonts.PdfCanvasFont!
+ Broadside.PdfDocument.EmbedTrueTypeFont(System.ReadOnlyMemory<byte> program) -> Broadside.Fonts.PdfCanvasFont!
+ Broadside.PdfDocument.EmbedTrueTypeFont(System.ReadOnlyMemory<byte> program, int faceIndex) -> Broadside.Fonts.PdfCanvasFont!
+ Broadside.PdfDocument.GetColorConverter(Broadside.Graphics.PdfColorSpace! source, Broadside.Graphics.ColorConversion conversion) -> Broadside.Graphics.PdfColorConverter!
+ Broadside.PdfDocument.GetColorConverter(Broadside.Graphics.PdfColorSpace! source, Broadside.Graphics.ColorConversion conversion, Broadside.Graphics.PdfDefaultColorSpaces? defaults) -> Broadside.Graphics.PdfColorConverter!
+ Broadside.PdfEngine.PdfEngine(Microsoft.Extensions.Options.IOptions<Broadside.PdfOptions!>! options) -> void
+ Broadside.PdfEngine.PdfEngine(Microsoft.Extensions.Options.IOptions<Broadside.PdfOptions!>! options, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory) -> void
+ Broadside.PdfOptions.UseLoggerFactory(Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory) -> Broadside.PdfOptions!
+ Broadside.PdfPage.CreateHitTestIndex(Broadside.Rendering.DisplayList! displayList) -> Broadside.Rendering.HitTestIndex!
+ Broadside.PdfPage.CreateHitTestIndex(Broadside.Rendering.DisplayList! displayList, Broadside.PdfOptionalContentState? optionalContentState) -> Broadside.Rendering.HitTestIndex!
+ Broadside.PdfPage.ExtractImages() -> System.Collections.Generic.IReadOnlyList<Broadside.Images.ExtractedImage>!
+ Broadside.PdfPage.ExtractImages(Broadside.Images.ImageExtractionOptions! options) -> System.Collections.Generic.IReadOnlyList<Broadside.Images.ExtractedImage>!
+ Broadside.Rendering.DisplayList.BeginReplay(Broadside.Rendering.IRenderingBackend! backend, Broadside.PdfRectangle region, System.IProgress<double>? progress, System.Threading.CancellationToken cancellationToken) -> Broadside.Rendering.DisplayListReplay!
+ Broadside.Rendering.DisplayList.BeginReplay(Broadside.Rendering.IRenderingBackend! backend, System.IProgress<double>? progress, System.Threading.CancellationToken cancellationToken) -> Broadside.Rendering.DisplayListReplay!
+ Broadside.Rendering.DisplayList.Replay(Broadside.Rendering.IRenderingBackend! backend, System.IProgress<double>? progress, System.Threading.CancellationToken cancellationToken) -> void
+ override Broadside.Images.ImageExtractor.BeginMarkedContent(in Broadside.Content.MarkedContentEvent mc, Broadside.Content.ContentContext! context) -> void
+ override Broadside.Images.ImageExtractor.BeginRun(Broadside.Content.ContentContext! context) -> void
+ override Broadside.Images.ImageExtractor.EndMarkedContent(in Broadside.Content.MarkedContentEvent mc, Broadside.Content.ContentContext! context) -> void
+ override Broadside.Images.ImageExtractor.Events.get -> Broadside.Content.ContentEvents
+ override Broadside.Images.ImageExtractor.PaintImage(in Broadside.Content.ImageEvent image, Broadside.Content.ContentContext! context) -> void
```

</details>

<details><summary><code>Broadside.Layout</code>: 2 added, 1 removed</summary>

```diff
- Broadside.Layout.Flow.TableElement.Border(Broadside.Layout.Flow.Length width, Broadside.Graphics.PdfColor? color = null) -> Broadside.Layout.Flow.TableElement
+ Broadside.Layout.Flow.TableElement.Border(Broadside.Layout.Flow.Length width) -> Broadside.Layout.Flow.TableElement
+ Broadside.Layout.Flow.TableElement.Border(Broadside.Layout.Flow.Length width, Broadside.Graphics.PdfColor? color) -> Broadside.Layout.Flow.TableElement
```

</details>

<details><summary><code>Broadside.Rendering</code>: 23 added, 1 removed</summary>

```diff
- Broadside.Rendering.SoftwareRasterizer.BeginRender(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, System.Threading.CancellationToken cancellationToken, System.IProgress<double>? progress) -> Broadside.Rendering.ProgressiveRender!
+ Broadside.Rendering.Bitmap.SaveJpeg(System.IO.Stream! stream) -> void
+ Broadside.Rendering.Bitmap.SaveJpeg(System.IO.Stream! stream, int quality) -> void
+ Broadside.Rendering.Bitmap.SaveJpeg(string! path) -> void
+ Broadside.Rendering.Bitmap.SaveJpeg(string! path, int quality) -> void
+ Broadside.Rendering.Bitmap.SavePng(string! path) -> void
+ Broadside.Rendering.PdfImageRenderingExtensions
+ Broadside.Rendering.SoftwareRasterizer.BeginRender(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, System.IProgress<double>? progress, System.Threading.CancellationToken cancellationToken) -> Broadside.Rendering.ProgressiveRender!
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.ExtractedImage extracted, System.IO.Stream! stream) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.ExtractedImage extracted, System.IO.Stream! stream, int quality) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.ExtractedImage extracted, string! path) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.ExtractedImage extracted, string! path, int quality) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.PdfImage! image, System.IO.Stream! stream) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.PdfImage! image, System.IO.Stream! stream, int quality) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.PdfImage! image, string! path) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SaveJpeg(this Broadside.Images.PdfImage! image, string! path, int quality) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SavePng(this Broadside.Images.ExtractedImage extracted, System.IO.Stream! stream) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SavePng(this Broadside.Images.ExtractedImage extracted, string! path) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SavePng(this Broadside.Images.PdfImage! image, System.IO.Stream! stream) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.SavePng(this Broadside.Images.PdfImage! image, string! path) -> bool
+ static Broadside.Rendering.PdfImageRenderingExtensions.ToBitmap(this Broadside.Images.ExtractedImage extracted) -> Broadside.Rendering.Bitmap?
+ static Broadside.Rendering.PdfImageRenderingExtensions.ToBitmap(this Broadside.Images.PdfImage! image) -> Broadside.Rendering.Bitmap?
+ static Broadside.Rendering.PdfImageRenderingExtensions.ToBitmap(this Broadside.Images.PdfImage! image, Broadside.Graphics.PdfColor fillColor) -> Broadside.Rendering.Bitmap?
+ static Broadside.Rendering.PdfImageRenderingExtensions.ToBitmap(this Broadside.Images.PdfImage! image, Broadside.Graphics.PdfColor fillColor, Broadside.Graphics.PdfDefaultColorSpaces? defaultColorSpaces) -> Broadside.Rendering.Bitmap?
```

</details>

<details><summary><code>Broadside.Rendering.CoreGraphics</code>: 12 added, 12 removed</summary>

```diff
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.CoreGraphicsRenderer() -> void
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.Dispose() -> void
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ImageSamplesPerPixel.get -> double
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ImageSamplesPerPixel.set -> void
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.Render(Broadside.PdfPage! page, CoreGraphics.CGBitmapContext! target, Broadside.Rendering.RenderOptions! options) -> void
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.Render(Broadside.Rendering.DisplayList! list, CoreGraphics.CGContext! context, in Broadside.Graphics.Matrix deviceTransform) -> void
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.Render(Broadside.Rendering.DisplayList! list, CoreGraphics.CGContext! context, in Broadside.Graphics.Matrix deviceTransform, bool forceOutlines) -> void
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ScaledImageDecode.get -> bool
- Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ScaledImageDecode.set -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.CoreGraphicsBackend() -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.Dispose() -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.Render(Broadside.PdfPage! page, CoreGraphics.CGBitmapContext! target, Broadside.Rendering.RenderOptions! options) -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.Render(Broadside.Rendering.DisplayList! list, CoreGraphics.CGContext! context, in Broadside.Graphics.Matrix deviceTransform) -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.Render(Broadside.Rendering.DisplayList! list, CoreGraphics.CGContext! context, in Broadside.Graphics.Matrix deviceTransform, bool forceOutlines) -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.ScaledImageDecode.get -> bool
+ Broadside.Rendering.CoreGraphics.CoreGraphicsBackend.ScaledImageDecode.set -> void
```

</details>

<details><summary><code>Broadside.Rendering.Direct2D</code>: 19 added, 19 removed</summary>

```diff
- Broadside.Rendering.Direct2D.Direct2DDriver
- Broadside.Rendering.Direct2D.Direct2DDriver.Hardware = 0 -> Broadside.Rendering.Direct2D.Direct2DDriver
- Broadside.Rendering.Direct2D.Direct2DDriver.Warp = 1 -> Broadside.Rendering.Direct2D.Direct2DDriver
- Broadside.Rendering.Direct2D.Direct2DRenderer
- Broadside.Rendering.Direct2D.Direct2DRenderer.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
- Broadside.Rendering.Direct2D.Direct2DRenderer.Direct2DRenderer() -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.Direct2DRenderer(Broadside.Rendering.Direct2D.Direct2DDriver driver) -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.Dispose() -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.Driver.get -> Broadside.Rendering.Direct2D.Direct2DDriver
- Broadside.Rendering.Direct2D.Direct2DRenderer.ImageSamplesPerPixel.get -> double
- Broadside.Rendering.Direct2D.Direct2DRenderer.ImageSamplesPerPixel.set -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
- Broadside.Rendering.Direct2D.Direct2DRenderer.Render(Broadside.PdfPage! page) -> Broadside.Rendering.Bitmap!
- Broadside.Rendering.Direct2D.Direct2DRenderer.Render(Broadside.PdfPage! page, Broadside.Rendering.Bitmap! target, Broadside.Rendering.RenderOptions! options) -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.Render(Broadside.PdfPage! page, Broadside.Rendering.RenderOptions! options) -> Broadside.Rendering.Bitmap!
- Broadside.Rendering.Direct2D.Direct2DRenderer.Render(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform) -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.Render(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, bool forceOutlines) -> void
- Broadside.Rendering.Direct2D.Direct2DRenderer.ScaledImageDecode.get -> bool
- Broadside.Rendering.Direct2D.Direct2DRenderer.ScaledImageDecode.set -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend
+ Broadside.Rendering.Direct2D.Direct2DBackend.DeviceType.get -> Broadside.Rendering.Direct2D.Direct2DDeviceType
+ Broadside.Rendering.Direct2D.Direct2DBackend.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
+ Broadside.Rendering.Direct2D.Direct2DBackend.Direct2DBackend() -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.Direct2DBackend(Broadside.Rendering.Direct2D.Direct2DDeviceType deviceType) -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.Dispose() -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.Direct2D.Direct2DBackend.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Rendering.Direct2D.Direct2DBackend.Render(Broadside.PdfPage! page) -> Broadside.Rendering.Bitmap!
+ Broadside.Rendering.Direct2D.Direct2DBackend.Render(Broadside.PdfPage! page, Broadside.Rendering.Bitmap! target, Broadside.Rendering.RenderOptions! options) -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.Render(Broadside.PdfPage! page, Broadside.Rendering.RenderOptions! options) -> Broadside.Rendering.Bitmap!
+ Broadside.Rendering.Direct2D.Direct2DBackend.Render(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform) -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.Render(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, bool forceOutlines) -> void
+ Broadside.Rendering.Direct2D.Direct2DBackend.ScaledImageDecode.get -> bool
+ Broadside.Rendering.Direct2D.Direct2DBackend.ScaledImageDecode.set -> void
+ Broadside.Rendering.Direct2D.Direct2DDeviceType
+ Broadside.Rendering.Direct2D.Direct2DDeviceType.Hardware = 0 -> Broadside.Rendering.Direct2D.Direct2DDeviceType
+ Broadside.Rendering.Direct2D.Direct2DDeviceType.Warp = 1 -> Broadside.Rendering.Direct2D.Direct2DDeviceType
```

</details>

<details><summary><code>Broadside.Rendering.WebGL</code>: 20 added, 20 removed</summary>

```diff
- Broadside.Rendering.WebGL.WebGLRenderer
- Broadside.Rendering.WebGL.WebGLRenderer.BeginRender(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, bool readBack, System.Threading.CancellationToken cancellationToken) -> Broadside.Rendering.WebGL.WebGLRender!
- Broadside.Rendering.WebGL.WebGLRenderer.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
- Broadside.Rendering.WebGL.WebGLRenderer.Dispose() -> void
- Broadside.Rendering.WebGL.WebGLRenderer.ImageSamplesPerPixel.get -> double
- Broadside.Rendering.WebGL.WebGLRenderer.ImageSamplesPerPixel.set -> void
- Broadside.Rendering.WebGL.WebGLRenderer.Render(Broadside.PdfPage! page, Broadside.Rendering.RenderOptions! options) -> Broadside.Rendering.Bitmap!
- Broadside.Rendering.WebGL.WebGLRenderer.Render(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform) -> void
- Broadside.Rendering.WebGL.WebGLRenderer.ScaledImageDecode.get -> bool
- Broadside.Rendering.WebGL.WebGLRenderer.ScaledImageDecode.set -> void
- Broadside.Rendering.WebGL.WebGLRenderer.WebGLRenderer() -> void
- static Broadside.Rendering.WebGL.WebGLRenderer.Canvas.get -> System.Runtime.InteropServices.JavaScript.JSObject!
- static Broadside.Rendering.WebGL.WebGLRenderer.Description.get -> string?
- static Broadside.Rendering.WebGL.WebGLRenderer.InitializeAsync() -> System.Threading.Tasks.Task<bool>!
- static Broadside.Rendering.WebGL.WebGLRenderer.IsAvailable.get -> bool
- static Broadside.Rendering.WebGL.WebGLRenderer.PrefetchImageBitmapsAsync(Broadside.Rendering.DisplayList! list, Broadside.Graphics.Matrix deviceTransform, Broadside.PdfRectangle? region, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task!
- static Broadside.Rendering.WebGL.WebGLRenderer.ReadCanvas(Broadside.Rendering.Bitmap! target) -> void
- static Broadside.Rendering.WebGL.WebGLRenderer.TextureBudget.get -> long
- static Broadside.Rendering.WebGL.WebGLRenderer.TextureBudget.set -> void
- static Broadside.Rendering.WebGL.WebGLRenderer.TextureBytes.get -> long
+ Broadside.Rendering.WebGL.WebGLBackend
+ Broadside.Rendering.WebGL.WebGLBackend.BeginRender(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, bool readBack, System.Threading.CancellationToken cancellationToken) -> Broadside.Rendering.WebGL.WebGLRender!
+ Broadside.Rendering.WebGL.WebGLBackend.Diagnostics.get -> System.Collections.Generic.IReadOnlyList<Broadside.Diagnostics.Diagnostic!>!
+ Broadside.Rendering.WebGL.WebGLBackend.Dispose() -> void
+ Broadside.Rendering.WebGL.WebGLBackend.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.WebGL.WebGLBackend.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.WebGL.WebGLBackend.Render(Broadside.PdfPage! page, Broadside.Rendering.RenderOptions! options) -> Broadside.Rendering.Bitmap!
+ Broadside.Rendering.WebGL.WebGLBackend.Render(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform) -> void
+ Broadside.Rendering.WebGL.WebGLBackend.ScaledImageDecode.get -> bool
+ Broadside.Rendering.WebGL.WebGLBackend.ScaledImageDecode.set -> void
+ Broadside.Rendering.WebGL.WebGLBackend.WebGLBackend() -> void
+ static Broadside.Rendering.WebGL.WebGLBackend.Canvas.get -> System.Runtime.InteropServices.JavaScript.JSObject!
+ static Broadside.Rendering.WebGL.WebGLBackend.Description.get -> string?
+ static Broadside.Rendering.WebGL.WebGLBackend.InitializeAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ static Broadside.Rendering.WebGL.WebGLBackend.IsAvailable.get -> bool
+ static Broadside.Rendering.WebGL.WebGLBackend.PrefetchImageBitmapsAsync(Broadside.Rendering.DisplayList! list, Broadside.Graphics.Matrix deviceTransform, Broadside.PdfRectangle? region, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task!
+ static Broadside.Rendering.WebGL.WebGLBackend.ReadCanvas(Broadside.Rendering.Bitmap! target) -> void
+ static Broadside.Rendering.WebGL.WebGLBackend.TextureBudget.get -> long
+ static Broadside.Rendering.WebGL.WebGLBackend.TextureBudget.set -> void
+ static Broadside.Rendering.WebGL.WebGLBackend.TextureBytes.get -> long
```

</details>

<details><summary><code>Broadside.Viewer</code>: 12 added, 12 removed</summary>

```diff
- Broadside.Viewer.AccessibilityBridge.AccessibilityBridge(Broadside.Viewer.DocumentSession! session, Broadside.Viewer.IAccessibleElementProvider? elements) -> void
- Broadside.Viewer.AccessibilityBridge.Elements.get -> Broadside.Viewer.IAccessibleElementProvider?
- Broadside.Viewer.AccessibilityBridge.LoadPage(int pageIndex) -> Broadside.Viewer.AccessibleNode!
- Broadside.Viewer.AccessibilityBridge.LoadPageAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.AccessibleNode!>
- Broadside.Viewer.AnnotationLayer.LoadPageAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<int>
- Broadside.Viewer.IAccessibleElementProvider
- Broadside.Viewer.IAccessibleElementProvider.GetElements(Broadside.PdfPage! page, int pageIndex, System.Collections.Generic.ICollection<Broadside.Viewer.AccessibleElement>! destination) -> void
- Broadside.Viewer.TextSelection.LoadPageAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.SelectableText!>
- static Broadside.Viewer.DocumentOutline.LoadAsync(Broadside.Viewer.DocumentSession! session, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.DocumentOutline!>
- static Broadside.Viewer.DocumentSession.OpenAsync(System.IO.Stream! stream) -> System.Threading.Tasks.Task<Broadside.Viewer.DocumentSession!>!
- static Broadside.Viewer.DocumentSession.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri) -> System.Threading.Tasks.Task<Broadside.Viewer.DocumentSession!>!
- static Broadside.Viewer.PageLabelTable.LoadAsync(Broadside.Viewer.DocumentSession! session, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.PageLabelTable!>
+ Broadside.Viewer.AccessibilityBridge.AccessibilityBridge(Broadside.Viewer.DocumentSession! session, Broadside.Viewer.IAccessibleElementSource? elements) -> void
+ Broadside.Viewer.AccessibilityBridge.Elements.get -> Broadside.Viewer.IAccessibleElementSource?
+ Broadside.Viewer.AccessibilityBridge.ReadPage(int pageIndex) -> Broadside.Viewer.AccessibleNode!
+ Broadside.Viewer.AccessibilityBridge.ReadPageAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.AccessibleNode!>
+ Broadside.Viewer.AnnotationLayer.ReadPageAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<int>
+ Broadside.Viewer.IAccessibleElementSource
+ Broadside.Viewer.IAccessibleElementSource.GetElements(Broadside.PdfPage! page, int pageIndex, System.Collections.Generic.ICollection<Broadside.Viewer.AccessibleElement>! destination) -> void
+ Broadside.Viewer.TextSelection.ReadPageAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.SelectableText!>
+ static Broadside.Viewer.DocumentOutline.ReadAsync(Broadside.Viewer.DocumentSession! session, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.DocumentOutline!>
+ static Broadside.Viewer.DocumentSession.OpenAsync(System.IO.Stream! stream, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DocumentSession!>!
+ static Broadside.Viewer.DocumentSession.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.Viewer.DocumentSession!>!
+ static Broadside.Viewer.PageLabelTable.ReadAsync(Broadside.Viewer.DocumentSession! session, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.PageLabelTable!>
```

</details>

<details><summary><code>Broadside.Viewer.Avalonia</code>: 1 added, 1 removed</summary>

```diff
- Broadside.Viewer.Avalonia.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Avalonia.PdfView.CopySelectionAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<string?>!
```

</details>

<details><summary><code>Broadside.Viewer.Blazor</code>: 3 added, 3 removed</summary>

```diff
- static Broadside.Viewer.Blazor.BrowserImageDecoder.InitializeAsync() -> System.Threading.Tasks.Task!
- static Broadside.Viewer.Blazor.RenderWorker.StartAsync(System.TimeSpan? timeout = null) -> System.Threading.Tasks.Task<bool>!
- static Broadside.Viewer.Blazor.WebGLTileBackend.InitializeAsync() -> System.Threading.Tasks.Task<bool>!
+ static Broadside.Viewer.Blazor.BrowserImageDecoder.InitializeAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ static Broadside.Viewer.Blazor.RenderWorker.StartAsync(System.TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
+ static Broadside.Viewer.Blazor.WebGLTileBackend.InitializeAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<bool>!
```

</details>

<details><summary><code>Broadside.Viewer.Maui</code>: 4 added, 4 removed</summary>

```diff
- Broadside.Viewer.Maui.PdfAnnotationsPanel.RefreshAsync() -> System.Threading.Tasks.Task!
- Broadside.Viewer.Maui.PdfFormPanel.RefreshAsync() -> System.Threading.Tasks.Task!
- Broadside.Viewer.Maui.PdfSignaturesPanel.RefreshAsync() -> System.Threading.Tasks.Task!
- Broadside.Viewer.Maui.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.RefreshAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfFormPanel.RefreshAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfSignaturesPanel.RefreshAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfView.CopySelectionAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<string?>!
```

</details>

<details><summary><code>Broadside.Viewer.Uno</code>: 1 added, 1 removed</summary>

```diff
- Broadside.Viewer.Uno.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Uno.PdfView.CopySelectionAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<string?>!
```

</details>

<details><summary><code>Broadside.Viewer.WinUI</code>: 1 added, 1 removed</summary>

```diff
- Broadside.Viewer.WinUI.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.WinUI.PdfView.CopySelectionAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<string?>!
```

</details>

<details><summary><code>Broadside.Viewer.Wpf</code>: 1 added, 1 removed</summary>

```diff
- Broadside.Viewer.Wpf.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Wpf.PdfView.CopySelectionAsync(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<string?>!
```

</details>

## 0.1.0-preview.10 (2026-11-19)

Changes since [`v0.1.0-preview.9`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.9). Full diff: [`v0.1.0-preview.9...v0.1.0-preview.10`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.9...v0.1.0-preview.10).

### Documentation

- **readme:** bring the README up to date with preview.9 ([#592](https://github.com/michaelstonis/Broadside/issues/592))
- **readme:** rewrite the README in plain language ([#593](https://github.com/michaelstonis/Broadside/issues/593))

### Build and CI

- build and test only what a pull request affects ([#587](https://github.com/michaelstonis/Broadside/issues/587)) ([#588](https://github.com/michaelstonis/Broadside/issues/588))

### Public API

No change to any package's public API.

## 0.1.0-preview.9 (2026-11-19)

Changes since [`v0.1.0-preview.8`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.8). Full diff: [`v0.1.0-preview.8...v0.1.0-preview.9`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.8...v0.1.0-preview.9).

### Features

- **document:** read and write XMP without System.Xml ([#545](https://github.com/michaelstonis/Broadside/issues/545)) ([#562](https://github.com/michaelstonis/Broadside/issues/562))
- **filters:** choose the image codecs through the options ([#544](https://github.com/michaelstonis/Broadside/issues/544)) ([#561](https://github.com/michaelstonis/Broadside/issues/561))
- **rendering:** make quantized glyph positioning the software rasterizer's default ([#550](https://github.com/michaelstonis/Broadside/issues/550))
- **viewer:** WPF, WinUI 3 and Avalonia edit form fields through FormFilling ([#543](https://github.com/michaelstonis/Broadside/issues/543)) ([#556](https://github.com/michaelstonis/Broadside/issues/556))

### Fixes

- **bench:** randomize benchmark placement and rerun in several processes ([#554](https://github.com/michaelstonis/Broadside/issues/554)) ([#575](https://github.com/michaelstonis/Broadside/issues/575))
- **content:** keep a sliced run's interpreter out of every thread's cache while it runs ([#585](https://github.com/michaelstonis/Broadside/issues/585))
- **cos:** bound linearization hint object counts by their byte ranges ([#568](https://github.com/michaelstonis/Broadside/issues/568)) ([#573](https://github.com/michaelstonis/Broadside/issues/573))
- **fonts:** draw each CID glyph through its own Font DICT matrix when the first is singular ([#582](https://github.com/michaelstonis/Broadside/issues/582)) ([#583](https://github.com/michaelstonis/Broadside/issues/583))
- **rendering:** cull glyph fills and strokes separately so a cache hit keeps the stroke ([#576](https://github.com/michaelstonis/Broadside/issues/576))
- **viewer:** extend the text selection to the release point in the Avalonia, WPF and MAUI viewers ([#542](https://github.com/michaelstonis/Broadside/issues/542)) ([#555](https://github.com/michaelstonis/Broadside/issues/555))
- **viewer:** toggle multi-select list box options with the mouse ([#560](https://github.com/michaelstonis/Broadside/issues/560)) ([#567](https://github.com/michaelstonis/Broadside/issues/567))
- **viewer-blazor:** extend the text selection to the release point ([#558](https://github.com/michaelstonis/Broadside/issues/558)) ([#559](https://github.com/michaelstonis/Broadside/issues/559))

### Performance

- **caching:** count changes per document so other documents' caches stay current ([#578](https://github.com/michaelstonis/Broadside/issues/578)) ([#580](https://github.com/michaelstonis/Broadside/issues/580))
- **layout:** lay out builder tables in time linear in their rows ([#541](https://github.com/michaelstonis/Broadside/issues/541)) ([#557](https://github.com/michaelstonis/Broadside/issues/557))
- **rendering:** decode build-time Flate images in slices ([#566](https://github.com/michaelstonis/Broadside/issues/566)) ([#579](https://github.com/michaelstonis/Broadside/issues/579))
- **viewer:** slice text selection and accessibility page loads ([#546](https://github.com/michaelstonis/Broadside/issues/546)) ([#564](https://github.com/michaelstonis/Broadside/issues/564))
- **viewer-blazor:** fit the --hot-aot demo build under 16 MB with a recorded AOT profile ([#547](https://github.com/michaelstonis/Broadside/issues/547)) ([#569](https://github.com/michaelstonis/Broadside/issues/569))

### Tests

- **viewer:** drive tile scheduler frames with a work-counting clock ([#553](https://github.com/michaelstonis/Broadside/issues/553))
- **viewer:** run the dark mode cache tests outside the parallel tests ([#570](https://github.com/michaelstonis/Broadside/issues/570)) ([#577](https://github.com/michaelstonis/Broadside/issues/577))
- **viewer-winui:** wait for the Home scroll to end before reading the line to drag across ([#563](https://github.com/michaelstonis/Broadside/issues/563)) ([#565](https://github.com/michaelstonis/Broadside/issues/565))

### Build and CI

- **bench:** record the runner's CPU and time without AVX-512 ([#539](https://github.com/michaelstonis/Broadside/issues/539)) ([#552](https://github.com/michaelstonis/Broadside/issues/552))

### Chores

- fix format errors in the Blazor sample and browser tests ([#571](https://github.com/michaelstonis/Broadside/issues/571))

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.8...v0.1.0-preview.9)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 15 | 0 |
| `Broadside.Viewer.Avalonia` | 1 | 0 |
| `Broadside.Viewer.WinUI` | 1 | 0 |
| `Broadside.Viewer.Wpf` | 1 | 0 |

<details><summary><code>Broadside</code>: 15 added, 0 removed</summary>

```diff
+ Broadside.Layout.LayoutExtraction
+ Broadside.Layout.LayoutExtraction.Continue(System.TimeSpan budget) -> bool
+ Broadside.Layout.LayoutExtraction.Dispose() -> void
+ Broadside.Layout.LayoutExtraction.IsCompleted.get -> bool
+ Broadside.Layout.LayoutExtraction.Result.get -> Broadside.Layout.LayoutTree!
+ Broadside.PdfOptions.UseImageCodecs() -> Broadside.PdfOptions!
+ Broadside.PdfPage.BeginLayoutExtraction(Broadside.Layout.LayoutOptions! options) -> Broadside.Layout.LayoutExtraction!
+ Broadside.PdfPage.BeginTextExtraction(Broadside.Text.TextExtractionOptions! options) -> Broadside.Text.TextExtraction!
+ Broadside.Text.TextExtraction
+ Broadside.Text.TextExtraction.Continue(System.TimeSpan budget) -> bool
+ Broadside.Text.TextExtraction.Dispose() -> void
+ Broadside.Text.TextExtraction.IsCompleted.get -> bool
+ Broadside.Text.TextExtraction.Result.get -> Broadside.Text.TextPage!
+ static Broadside.Diagnostics.FilterDiagnostics.FilterCodecNotRegistered.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.PdfOptions.CreateWithoutImageCodecs() -> Broadside.PdfOptions!
```

</details>

<details><summary><code>Broadside.Viewer.Avalonia</code>: 1 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Avalonia.PdfView.Forms.get -> Broadside.Viewer.FormFilling?
```

</details>

<details><summary><code>Broadside.Viewer.WinUI</code>: 1 added, 0 removed</summary>

```diff
+ Broadside.Viewer.WinUI.PdfView.Forms.get -> Broadside.Viewer.FormFilling?
```

</details>

<details><summary><code>Broadside.Viewer.Wpf</code>: 1 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Wpf.PdfView.Forms.get -> Broadside.Viewer.FormFilling?
```

</details>

## 0.1.0-preview.8 (2026-11-17)

Changes since [`v0.1.0-preview.7`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.7). Full diff: [`v0.1.0-preview.7...v0.1.0-preview.8`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.7...v0.1.0-preview.8).

### Features

- **core:** PdfColor.FromHex and layout diagnostics on PdfDocument.Diagnostics ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **jpx:** reassemble in-file fragment tables and refuse external fragments ([#259](https://github.com/michaelstonis/Broadside/issues/259))
- **layout:** page breaks, spacers, rules, groups, drawings, columns and page decorations ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** document builder values, entry points, content and tables ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** wire the document builder to the engine prerequisites ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** document builder drawings, columns and page decorations ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** document builder profiles, attached files and table width ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** anchors, field blocks and forward references in flow layout ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** document builder links, outline, table of contents, page references and form fields ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **rendering:** smart dark mode color filter ([#219](https://github.com/michaelstonis/Broadside/issues/219))
- **rendering:** offer JPXDecode images to platform decoders, measure ImageIO on them and keep it off ([#482](https://github.com/michaelstonis/Broadside/issues/482))
- **samples:** document builder samples and the Blazor demo on the builder ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **viewer:** search with background indexing ([#215](https://github.com/michaelstonis/Broadside/issues/215))
- **viewer:** dark mode in the Blazor viewer and the demo ([#219](https://github.com/michaelstonis/Broadside/issues/219))
- **viewer:** outline model with resolved destinations, page labels and thumbnails ([#216](https://github.com/michaelstonis/Broadside/issues/216))
- **viewer:** WPF viewer control and sample ([#222](https://github.com/michaelstonis/Broadside/issues/222))
- **viewer:** WinUI 3 viewer control, automation peers and sample ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer:** form filling in the viewer ([#218](https://github.com/michaelstonis/Broadside/issues/218))
- **viewer:** Avalonia viewer shell with headless UI tests ([#224](https://github.com/michaelstonis/Broadside/issues/224))
- **viewer:** Uno Platform viewer with desktop and WebAssembly heads ([#225](https://github.com/michaelstonis/Broadside/issues/225))
- **viewer:** slice long decode, conversion, paint and build steps; hot-path AOT demo build ([#365](https://github.com/michaelstonis/Broadside/issues/365), [#352](https://github.com/michaelstonis/Broadside/issues/352))
- **viewer-maui:** search highlights, reveal, dark mode and panel logic in the MAUI view ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer-maui:** reusable viewer panels, adaptive sample shell and UI tests ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer-maui:** form filling panel over the annotation layer ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer-maui:** form filling on [#218](https://github.com/michaelstonis/Broadside/issues/218) in the view and the form panel ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer-maui:** in-place field editing through the core form filling ([#358](https://github.com/michaelstonis/Broadside/issues/358))

### Fixes

- **bench:** let cases with legitimately varying allocations opt out of the exact allocation gate ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **bench:** name the allocation-gate opt-out category in kebab case, so it does not read as a diagnostic code ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **cos:** colour-space views and decode caches see removals behind indirect references ([#305](https://github.com/michaelstonis/Broadside/issues/305))
- **document:** recover the pages of a catalog without a usable page tree ([#258](https://github.com/michaelstonis/Broadside/issues/258))
- **document:** keep the catalog and every page when a save writes the tree for recovered pages ([#258](https://github.com/michaelstonis/Broadside/issues/258))
- **fonts:** drop a glyph whose coordinates overflow to infinity ([#536](https://github.com/michaelstonis/Broadside/issues/536))
- **forms:** creating a check box or radio buttons reports no missing appearance ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** embed field appearance fonts, give Form elements a PrintField role and write structure destinations ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **rendering:** check the type ImageIO parsed, for systems that ignore the allowable types ([#482](https://github.com/michaelstonis/Broadside/issues/482))
- **viewer:** state the off-thread rule without ADR references and serialize the dark-mode viewer tests ([#219](https://github.com/michaelstonis/Broadside/issues/219), [#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer:** build the info panel's list tabs once so a document change never gives a list view a second parent ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer:** give the code-only WinUI sample a XAML metadata provider and make its startup failures diagnosable ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer:** keep a late page load of the previous document away from the next one's layers ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer:** a copy the document's closing overtakes returns null instead of throwing into the host's click handler
- **viewer-maui:** keep the viewer in place when a panel opens; sample builds on every head ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer-winui:** read the held modifier keys for a wheel turn too, so Ctrl+wheel zooms under injected input ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** count Win32's key state and the modifier keys the window saw for a wheel turn, and trace wheel input for the UI tests ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** end a mouse selection at the release point, and drag with real pointer moves in the UI test ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **writing:** write the integrity MAC in linearized saves ([#311](https://github.com/michaelstonis/Broadside/issues/311))
- **writing:** save recovered pages under a page tree so a file whose catalog lost Pages keeps its pages ([#258](https://github.com/michaelstonis/Broadside/issues/258))

### Performance

- **bench:** size the builder's table benchmark to what the engine can lay out ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **caching:** create a cache's table on first use and intern stroke records ([#337](https://github.com/michaelstonis/Broadside/issues/337))
- **content:** measure graphics-state copies and copy the state three times per nested run ([#257](https://github.com/michaelstonis/Broadside/issues/257))
- **core:** shrink the core in trimmed and Native AOT apps ([#361](https://github.com/michaelstonis/Broadside/issues/361))
- **direct2d:** shrink the backend assembly from 1.6 MB to 0.2 MB with hand-written COM vtable structs ([#360](https://github.com/michaelstonis/Broadside/issues/360))
- **fonts:** parse predefined CMaps and UCS2 tables once per engine ([#256](https://github.com/michaelstonis/Broadside/issues/256))
- **fonts:** keep a font's last program, so a shown code does not recompute the decode stamp ([#305](https://github.com/michaelstonis/Broadside/issues/305))
- **rendering:** vectorize the mix, knockout, backdrop removal and mask scaling rows ([#473](https://github.com/michaelstonis/Broadside/issues/473))
- **rendering:** resolve stroke unions faster with bit-identical coverage ([#335](https://github.com/michaelstonis/Broadside/issues/335))
- **rendering:** cache glyph coverage in the software rasterizer ([#370](https://github.com/michaelstonis/Broadside/issues/370))
- **rendering:** keep the resolve's sample-line state on the stack, so it does not spill without AVX-512 ([#335](https://github.com/michaelstonis/Broadside/issues/335))

### Documentation

- **layout:** document builder guide, README quick start and benchmarks ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **layout:** cite the clauses the document builder and sliced display-list build implement ([#397](https://github.com/michaelstonis/Broadside/issues/397), [#365](https://github.com/michaelstonis/Broadside/issues/365))
- **site:** map external UI framework xrefs, cover the Avalonia and Uno viewers, refresh conformance counts
- **site:** refresh the conformance counts after the PDF/UA fixes ([#397](https://github.com/michaelstonis/Broadside/issues/397))

### Tests

- **fonts:** name the thread count in camel case ([#256](https://github.com/michaelstonis/Broadside/issues/256))
- **forms:** run the transient-appearance tests with the other cache-epoch tests, not in parallel ([#218](https://github.com/michaelstonis/Broadside/issues/218))
- **golden:** review the golden image of the fragmented JPEG 2000 corpus file ([#259](https://github.com/michaelstonis/Broadside/issues/259))
- **layout:** compare builder snapshots by structure and text, not by compressed bytes that differ per runtime ([#397](https://github.com/michaelstonis/Broadside/issues/397))
- **rendering:** accept the pages the page-tree rebuild recovers in the render corpus gates ([#258](https://github.com/michaelstonis/Broadside/issues/258))
- **rendering:** time the deferred decode alone so the cancel points fall inside it ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **viewer:** compare form-filling saves under a fixed clock so they cannot straddle a second ([#218](https://github.com/michaelstonis/Broadside/issues/218), [#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer:** retry the WinUI drag at a few heights of the line box, and tell a moment of adb offline from an app that exited on Android ([#223](https://github.com/michaelstonis/Broadside/issues/223), [#358](https://github.com/michaelstonis/Broadside/issues/358))
- **viewer-uno:** clear the drag's selection before the double click, which may select the same word ([#225](https://github.com/michaelstonis/Broadside/issues/225))
- **viewer-winui:** keep the UI test fixture's cleanup from hiding the test's own failure ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** build the timeout diagnostics only when a wait times out ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** hold Ctrl until the wheel zoom shows, and drop the input workarounds the trace proved unneeded ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** drag the selection in paced steps, as injected input sent at once can reach WinUI out of order ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** toggle the dark-mode toggle button, which has no Invoke pattern
- **viewer-winui:** search for a whole word of the page, not one with its inner hyphen dropped ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** return to the top of page 1 after zooming, before looking for its first line ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** list page 1's nodes and bounds when no text node shows ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** drag across the longest line on screen, which in a short window can be a heading ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-winui:** drag the first long line on screen, and a shorter one only when none shows ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer-wpf:** compute the expected page text over an annotation layer like the control does ([#222](https://github.com/michaelstonis/Broadside/issues/222))

### Benchmarks

- **gate:** re-record the allocation baseline for a font's kept program ([#305](https://github.com/michaelstonis/Broadside/issues/305))

### Build and CI

- **bench:** run the timing rounds in process, a class per process, over eight shards ([#337](https://github.com/michaelstonis/Broadside/issues/337))
- **bench:** gate the core's Native AOT size per scenario ([#361](https://github.com/michaelstonis/Broadside/issues/361))
- **maui:** skip the Apple UI tests with a warning while the runner image has no Xcode 27 ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **maui:** keep the Android smoke and UI scripts polling when adb fails for a moment; name the test's counts in camel case ([#358](https://github.com/michaelstonis/Broadside/issues/358))
- **samples:** link the builder's experimental API into the MAUI sample and silence CA5392 from the Windows App SDK auto-initializer ([#358](https://github.com/michaelstonis/Broadside/issues/358), [#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer:** stop the WinUI library advertising a project .pri ([#223](https://github.com/michaelstonis/Broadside/issues/223))
- **viewer:** do not build the Uno viewer's project references when packing without a build ([#225](https://github.com/michaelstonis/Broadside/issues/225))

### Chores

- **bench:** re-record the size probes after the glyph cache, slicing and builder ([#361](https://github.com/michaelstonis/Broadside/issues/361))
- **bench:** re-record the allocation baseline from CI after sweep 7B ([#337](https://github.com/michaelstonis/Broadside/issues/337), [#370](https://github.com/michaelstonis/Broadside/issues/370), [#365](https://github.com/michaelstonis/Broadside/issues/365), [#397](https://github.com/michaelstonis/Broadside/issues/397))

### Other changes

- wip: debug

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.7...v0.1.0-preview.8)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 39 | 0 |
| `Broadside.Layout` | 615 | 0 |
| `Broadside.Rendering` | 20 | 0 |
| `Broadside.Viewer` | 165 | 0 |
| `Broadside.Viewer.Avalonia` | 70 | 0 |
| `Broadside.Viewer.Blazor` | 7 | 0 |
| `Broadside.Viewer.Maui` | 68 | 0 |
| `Broadside.Viewer.Uno` | 74 | 0 |
| `Broadside.Viewer.WinUI` | 56 | 0 |
| `Broadside.Viewer.Wpf` | 59 | 0 |

<details><summary><code>Broadside</code>: 39 added, 0 removed</summary>

```diff
+ Broadside.Content.ContentOptions.TransientFieldAppearances.get -> bool
+ Broadside.Content.ContentOptions.TransientFieldAppearances.set -> void
+ Broadside.Content.ContentOptions.WithTransientFieldAppearances(bool transient) -> Broadside.Content.ContentOptions!
+ Broadside.Diagnostics.DiagnosticArea.Layout = 31 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.LayoutDiagnostics
+ Broadside.Forms.PdfAcroForm.SelectFields(System.Collections.Generic.IReadOnlyList<Broadside.PdfActionTarget!>? targets, bool exclude) -> System.Collections.Generic.IReadOnlyList<Broadside.Forms.PdfTerminalField!>!
+ Broadside.Forms.PdfFieldOptions.Font.get -> Broadside.Fonts.PdfCanvasFont?
+ Broadside.Forms.PdfFieldOptions.Font.set -> void
+ Broadside.Forms.PdfFieldOptions.WithFont(Broadside.Fonts.PdfCanvasFont? font) -> Broadside.Forms.PdfFieldOptions!
+ Broadside.PdfDocument.DefaultSaveOptions.get -> Broadside.PdfSaveOptions?
+ Broadside.PdfDocument.DefaultSaveOptions.set -> void
+ Broadside.PdfDocument.ReportDiagnostic(Broadside.Diagnostics.Diagnostic! diagnostic) -> void
+ Broadside.PdfPage.BeginDisplayList(Broadside.Rendering.DisplayLayers layers, Broadside.Rendering.DisplayIntent intent, Broadside.Content.ContentOptions! options) -> Broadside.Rendering.DisplayListBuild!
+ Broadside.PdfResetFormAction.SelectFields() -> System.Collections.Generic.IReadOnlyList<Broadside.Forms.PdfTerminalField!>!
+ Broadside.PdfSubmitFormAction.SelectFields() -> System.Collections.Generic.IReadOnlyList<Broadside.Forms.PdfTerminalField!>!
+ Broadside.Rendering.DisplayImage.ContinueDecode(int reduction, System.TimeSpan budget, System.Threading.CancellationToken cancellationToken) -> bool
+ Broadside.Rendering.DisplayListBuild
+ Broadside.Rendering.DisplayListBuild.Continue(System.TimeSpan budget) -> bool
+ Broadside.Rendering.DisplayListBuild.Dispose() -> void
+ Broadside.Rendering.DisplayListBuild.IsCompleted.get -> bool
+ Broadside.Rendering.DisplayListBuild.Result.get -> Broadside.Rendering.DisplayList!
+ static Broadside.Diagnostics.CharStringDiagnostics.FontCharstringCoordinateOverflow.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.JpxDiagnostics.JpxFragmentExternal.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.AlternateTextLooksLikeFileName.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.AnchorDuplicate.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.AnchorNotFound.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.AppendedToUntaggedDocument.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.CharacterNotEncodable.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.DocumentLanguageMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.DocumentMetadataKept.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.DocumentTitleMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.DrawingStateUnbalanced.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.FontFaceMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.FontNotFound.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.ForwardReferencesNotConverged.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.HeadingLevelSkipped.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.LayoutDiagnostics.KeepTogetherTooTall.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.SavingDiagnostics.ConformanceOverridden.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Graphics.PdfColor.FromHex(string! hex) -> Broadside.Graphics.PdfColor
```

</details>

<details><summary><code>Broadside.Layout</code>: 615 added, 0 removed</summary>

```diff
+ Broadside.Layout.Flow.BlockGroup
+ Broadside.Layout.Flow.BlockGroup.BlockGroup(params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowBlock!>! blocks) -> void
+ Broadside.Layout.Flow.BlockGroup.Blocks.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FlowBlock!>!
+ Broadside.Layout.Flow.BlockGroup.IsTagged.get -> bool
+ Broadside.Layout.Flow.BlockGroup.IsTagged.init -> void
+ Broadside.Layout.Flow.BlockGroup.KeepTogether.get -> bool
+ Broadside.Layout.Flow.BlockGroup.KeepTogether.init -> void
+ Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.AlignCenter() -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.AlignLeft() -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.AlignRight() -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Background(Broadside.Graphics.PdfColor color) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Bold() -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.CellElement() -> void
+ Broadside.Layout.Flow.CellElement.Color(Broadside.Graphics.PdfColor color) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.ColumnSpan(int columns) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Font(Broadside.Layout.Flow.FontFamily! family) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.FontSize(double size) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Italic() -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Language(string! language) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Padding(Broadside.Layout.Flow.Length padding) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.RowSpan(int rows) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.CellElement.Style(Broadside.Layout.Flow.Style! style) -> Broadside.Layout.Flow.CellElement
+ Broadside.Layout.Flow.ColumnsBlock
+ Broadside.Layout.Flow.ColumnsBlock.Columns.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FlowColumn!>!
+ Broadside.Layout.Flow.ColumnsBlock.ColumnsBlock(params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowColumn!>! columns) -> void
+ Broadside.Layout.Flow.ColumnsBlock.Gap.get -> double
+ Broadside.Layout.Flow.ColumnsBlock.Gap.init -> void
+ Broadside.Layout.Flow.ColumnsBlock.SpaceAfter.get -> double
+ Broadside.Layout.Flow.ColumnsBlock.SpaceAfter.init -> void
+ Broadside.Layout.Flow.ColumnsBlock.SpaceBefore.get -> double
+ Broadside.Layout.Flow.ColumnsBlock.SpaceBefore.init -> void
+ Broadside.Layout.Flow.ColumnsBuilder
+ Broadside.Layout.Flow.ColumnsBuilder.Column(Broadside.Layout.Flow.ColumnWidth width, System.Action<Broadside.Layout.Flow.ContainerBuilder>! build) -> void
+ Broadside.Layout.Flow.ColumnsBuilder.Column(System.Action<Broadside.Layout.Flow.ContainerBuilder>! build) -> void
+ Broadside.Layout.Flow.ColumnsBuilder.ColumnsBuilder() -> void
+ Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ColumnsElement.ColumnsElement() -> void
+ Broadside.Layout.Flow.ColumnsElement.Gap(Broadside.Layout.Flow.Length gap) -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ColumnsElement.KeepTogether() -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ColumnsElement.KeepWithNext() -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ColumnsElement.SpaceAfter(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ColumnsElement.SpaceBefore(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ColumnsElement.Style(Broadside.Layout.Flow.Style! style) -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ContainerBuilder
+ Broadside.Layout.Flow.ContainerBuilder.Add(Broadside.Layout.Flow.FlowBlock! block) -> void
+ Broadside.Layout.Flow.ContainerBuilder.CheckBox(string! name, string! label) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.ContainerBuilder.Columns(System.Action<Broadside.Layout.Flow.ColumnsBuilder>! build) -> Broadside.Layout.Flow.ColumnsElement
+ Broadside.Layout.Flow.ContainerBuilder.ComboBox(string! name, string! label, System.Collections.Generic.IReadOnlyList<string!>! choices) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.ContainerBuilder.ContainerBuilder() -> void
+ Broadside.Layout.Flow.ContainerBuilder.DecorativeDrawing(Broadside.Layout.Flow.Length width, Broadside.Layout.Flow.Length height, System.Action<Broadside.Graphics.PdfCanvas!, Broadside.PdfRectangle>! draw) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.ContainerBuilder.DecorativeImage(Broadside.Layout.Flow.ImageSource! source) -> Broadside.Layout.Flow.ImageElement
+ Broadside.Layout.Flow.ContainerBuilder.Document.get -> Broadside.PdfDocument!
+ Broadside.Layout.Flow.ContainerBuilder.Drawing(Broadside.Layout.Flow.Length width, Broadside.Layout.Flow.Length height, string! alternateText, System.Action<Broadside.Graphics.PdfCanvas!, Broadside.PdfRectangle>! draw) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.ContainerBuilder.Group(System.Action<Broadside.Layout.Flow.ContainerBuilder>! build) -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.ContainerBuilder.Heading(int level, string! text) -> Broadside.Layout.Flow.ParagraphElement
+ Broadside.Layout.Flow.ContainerBuilder.Image(Broadside.Layout.Flow.ImageSource! source, string! alternateText) -> Broadside.Layout.Flow.ImageElement
+ Broadside.Layout.Flow.ContainerBuilder.List(System.Action<Broadside.Layout.Flow.ListBuilder>! build) -> Broadside.Layout.Flow.ListElement
+ Broadside.Layout.Flow.ContainerBuilder.ListBox(string! name, string! label, System.Collections.Generic.IReadOnlyList<string!>! choices) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.ContainerBuilder.PageBreak() -> void
+ Broadside.Layout.Flow.ContainerBuilder.Paragraph(System.Action<Broadside.Layout.Flow.TextBuilder>! build) -> Broadside.Layout.Flow.ParagraphElement
+ Broadside.Layout.Flow.ContainerBuilder.Paragraph(string! text) -> Broadside.Layout.Flow.ParagraphElement
+ Broadside.Layout.Flow.ContainerBuilder.RadioGroup(string! name, string! label, System.Collections.Generic.IReadOnlyList<string!>! choices) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.ContainerBuilder.Rule() -> Broadside.Layout.Flow.RuleElement
+ Broadside.Layout.Flow.ContainerBuilder.SignatureField(string! name, string! label) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.ContainerBuilder.Spacer(Broadside.Layout.Flow.Length height) -> void
+ Broadside.Layout.Flow.ContainerBuilder.Table(System.Action<Broadside.Layout.Flow.TableBuilder>! build) -> Broadside.Layout.Flow.TableElement
+ Broadside.Layout.Flow.ContainerBuilder.TableOfContents() -> Broadside.Layout.Flow.TableOfContentsElement
+ Broadside.Layout.Flow.ContainerBuilder.TextField(string! name, string! label) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.ContainerBuilder.Theme.get -> Broadside.Layout.Flow.Theme!
+ Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.AttachFile(string! fileName, System.ReadOnlySpan<byte> contents, Broadside.PdfFileRelationship relationship) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.AttachFile(string! fileName, System.ReadOnlySpan<byte> contents, Broadside.PdfFileRelationship relationship, string! mediaType) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.AttachFile(string! fileName, string! text, Broadside.PdfFileRelationship relationship) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.Content(System.Action<Broadside.Layout.Flow.ContainerBuilder>! build) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.Document.get -> Broadside.PdfDocument!
+ Broadside.Layout.Flow.DocumentBuilder.DocumentBuilder() -> void
+ Broadside.Layout.Flow.DocumentBuilder.Section(System.Action<Broadside.Layout.Flow.SectionBuilder>! build) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.Theme.get -> Broadside.Layout.Flow.Theme!
+ Broadside.Layout.Flow.DocumentBuilder.WithAuthor(string! author) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithKeywords(string! keywords) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithLanguage(string! language) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithOutlineDepth(int depth) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithPdfAConformance(Broadside.PdfAConformance conformance) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithPdfUAConformance(Broadside.PdfUAConformance conformance) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithSubject(string! subject) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithTagging(bool tagged) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithTheme(Broadside.Layout.Flow.Theme! theme) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DocumentBuilder.WithTitle(string! title) -> Broadside.Layout.Flow.DocumentBuilder
+ Broadside.Layout.Flow.DrawingBlock
+ Broadside.Layout.Flow.DrawingBlock.Alignment.get -> Broadside.Layout.Flow.TextAlignment
+ Broadside.Layout.Flow.DrawingBlock.Alignment.init -> void
+ Broadside.Layout.Flow.DrawingBlock.AlternateText.get -> string?
+ Broadside.Layout.Flow.DrawingBlock.AlternateText.init -> void
+ Broadside.Layout.Flow.DrawingBlock.Draw.get -> System.Action<Broadside.Graphics.PdfCanvas!, Broadside.PdfRectangle>!
+ Broadside.Layout.Flow.DrawingBlock.DrawingBlock(double width, double height, System.Action<Broadside.Graphics.PdfCanvas!, Broadside.PdfRectangle>! draw) -> void
+ Broadside.Layout.Flow.DrawingBlock.Height.get -> double
+ Broadside.Layout.Flow.DrawingBlock.IsDecorative.get -> bool
+ Broadside.Layout.Flow.DrawingBlock.IsDecorative.init -> void
+ Broadside.Layout.Flow.DrawingBlock.SpaceAfter.get -> double
+ Broadside.Layout.Flow.DrawingBlock.SpaceAfter.init -> void
+ Broadside.Layout.Flow.DrawingBlock.SpaceBefore.get -> double
+ Broadside.Layout.Flow.DrawingBlock.SpaceBefore.init -> void
+ Broadside.Layout.Flow.DrawingBlock.Width.get -> double
+ Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.AlignCenter() -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.AlignLeft() -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.AlignRight() -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.Caption(string! caption) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.DrawingElement() -> void
+ Broadside.Layout.Flow.DrawingElement.FillWidth() -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.Id(string! id) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.KeepWithNext() -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.SpaceAfter(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.DrawingElement.SpaceBefore(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.DrawingElement
+ Broadside.Layout.Flow.FieldBlock
+ Broadside.Layout.Flow.FieldBlock.Choices.get -> System.Collections.Generic.IReadOnlyList<string!>!
+ Broadside.Layout.Flow.FieldBlock.Choices.init -> void
+ Broadside.Layout.Flow.FieldBlock.FieldBlock(Broadside.Layout.Flow.FormFieldType type, string! name, string! label, Broadside.Layout.Flow.ParagraphStyle! labelStyle) -> void
+ Broadside.Layout.Flow.FieldBlock.Height.get -> double
+ Broadside.Layout.Flow.FieldBlock.Height.init -> void
+ Broadside.Layout.Flow.FieldBlock.IsChecked.get -> bool
+ Broadside.Layout.Flow.FieldBlock.IsChecked.init -> void
+ Broadside.Layout.Flow.FieldBlock.Label.get -> string!
+ Broadside.Layout.Flow.FieldBlock.LabelGap.get -> double
+ Broadside.Layout.Flow.FieldBlock.LabelGap.init -> void
+ Broadside.Layout.Flow.FieldBlock.LabelPosition.get -> Broadside.Layout.Flow.FieldLabelPosition
+ Broadside.Layout.Flow.FieldBlock.LabelPosition.init -> void
+ Broadside.Layout.Flow.FieldBlock.LabelStyle.get -> Broadside.Layout.Flow.ParagraphStyle!
+ Broadside.Layout.Flow.FieldBlock.Name.get -> string!
+ Broadside.Layout.Flow.FieldBlock.Options.get -> Broadside.Forms.PdfFieldOptions?
+ Broadside.Layout.Flow.FieldBlock.Options.init -> void
+ Broadside.Layout.Flow.FieldBlock.SpaceAfter.get -> double
+ Broadside.Layout.Flow.FieldBlock.SpaceAfter.init -> void
+ Broadside.Layout.Flow.FieldBlock.SpaceBefore.get -> double
+ Broadside.Layout.Flow.FieldBlock.SpaceBefore.init -> void
+ Broadside.Layout.Flow.FieldBlock.Type.get -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FieldBlock.Value.get -> string?
+ Broadside.Layout.Flow.FieldBlock.Value.init -> void
+ Broadside.Layout.Flow.FieldBlock.Width.get -> double
+ Broadside.Layout.Flow.FieldBlock.Width.init -> void
+ Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Checked() -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.FieldElement() -> void
+ Broadside.Layout.Flow.FieldElement.FillWidth() -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Height(Broadside.Layout.Flow.Length height) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.KeepWithNext() -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.LabelBeside() -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Multiline(int lines = 3) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.ReadOnly() -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Required() -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Size(Broadside.Layout.Flow.Length width, Broadside.Layout.Flow.Length height) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.SpaceAfter(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.SpaceBefore(Broadside.Layout.Flow.Length space) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Style(Broadside.Layout.Flow.Style! style) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Value(string! value) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldElement.Width(Broadside.Layout.Flow.Length width) -> Broadside.Layout.Flow.FieldElement
+ Broadside.Layout.Flow.FieldLabelPosition
+ Broadside.Layout.Flow.FieldLabelPosition.Above = 0 -> Broadside.Layout.Flow.FieldLabelPosition
+ Broadside.Layout.Flow.FieldLabelPosition.Before = 1 -> Broadside.Layout.Flow.FieldLabelPosition
+ Broadside.Layout.Flow.FlowAnchor
+ Broadside.Layout.Flow.FlowAnchor.Id.get -> string!
+ Broadside.Layout.Flow.FlowAnchor.Left.get -> double
+ Broadside.Layout.Flow.FlowAnchor.Page.get -> Broadside.PdfPage!
+ Broadside.Layout.Flow.FlowAnchor.PageNumber.get -> int
+ Broadside.Layout.Flow.FlowAnchor.Top.get -> double
+ Broadside.Layout.Flow.FlowBlock.Id.get -> string?
+ Broadside.Layout.Flow.FlowBlock.Id.init -> void
+ Broadside.Layout.Flow.FlowBlock.KeepWithNext.get -> bool
+ Broadside.Layout.Flow.FlowBlock.KeepWithNext.init -> void
+ Broadside.Layout.Flow.FlowColumn
+ Broadside.Layout.Flow.FlowColumn.Blocks.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FlowBlock!>!
+ Broadside.Layout.Flow.FlowColumn.FlowColumn(Broadside.Layout.Flow.ColumnWidth width, params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowBlock!>! blocks) -> void
+ Broadside.Layout.Flow.FlowColumn.FlowColumn(params System.Collections.Generic.IEnumerable<Broadside.Layout.Flow.FlowBlock!>! blocks) -> void
+ Broadside.Layout.Flow.FlowColumn.Width.get -> Broadside.Layout.Flow.ColumnWidth
+ Broadside.Layout.Flow.FlowDocument.MaxLayoutPasses.get -> int
+ Broadside.Layout.Flow.FlowDocument.MaxLayoutPasses.set -> void
+ Broadside.Layout.Flow.FlowDocument.OutlineDepth.get -> int
+ Broadside.Layout.Flow.FlowDocument.OutlineDepth.set -> void
+ Broadside.Layout.Flow.FlowLayoutResult.Anchors.get -> System.Collections.Generic.IReadOnlyDictionary<string!, Broadside.Layout.Flow.FlowAnchor!>!
+ Broadside.Layout.Flow.FontFamily
+ Broadside.Layout.Flow.FontFamily.Fallbacks.get -> System.Collections.Generic.IReadOnlyList<Broadside.Layout.Flow.FontFamily!>!
+ Broadside.Layout.Flow.FontFamily.Name.get -> string!
+ Broadside.Layout.Flow.FontFamily.WithFallback(Broadside.Layout.Flow.FontFamily! fallback) -> Broadside.Layout.Flow.FontFamily!
+ Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FormFieldType.CheckBox = 1 -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FormFieldType.ComboBox = 3 -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FormFieldType.ListBox = 4 -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FormFieldType.RadioButtons = 2 -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FormFieldType.Signature = 5 -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.FormFieldType.Text = 0 -> Broadside.Layout.Flow.FormFieldType
+ Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.AlignCenter() -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.AlignRight() -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.Bold() -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.Color(Broadside.Graphics.PdfColor color) -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.Font(Broadside.Layout.Flow.FontFamily! family) -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.FontSize(double size) -> Broadside.Layout.Flow.GroupElement
+ Broadside.Layout.Flow.GroupElement.GroupElement() -> void
+ Broadside.Layout.Flow.GroupElement.Italic() -> Broadside.Layout.Flow.GroupElement
# 415 more in the full diff
```

</details>

<details><summary><code>Broadside.Rendering</code>: 20 added, 0 removed</summary>

```diff
+ Broadside.Rendering.ColorFilter
+ Broadside.Rendering.ColorFilter.DarkMode = 1 -> Broadside.Rendering.ColorFilter
+ Broadside.Rendering.ColorFilter.None = 0 -> Broadside.Rendering.ColorFilter
+ Broadside.Rendering.GlyphPositioning
+ Broadside.Rendering.GlyphPositioning.Exact = 0 -> Broadside.Rendering.GlyphPositioning
+ Broadside.Rendering.GlyphPositioning.Quantized = 1 -> Broadside.Rendering.GlyphPositioning
+ Broadside.Rendering.RenderOptions.ColorFilter.get -> Broadside.Rendering.ColorFilter
+ Broadside.Rendering.RenderOptions.ColorFilter.set -> void
+ Broadside.Rendering.RenderOptions.GlyphPositioning.get -> Broadside.Rendering.GlyphPositioning
+ Broadside.Rendering.RenderOptions.GlyphPositioning.set -> void
+ Broadside.Rendering.RenderOptions.WithColorFilter(Broadside.Rendering.ColorFilter colorFilter) -> Broadside.Rendering.RenderOptions!
+ Broadside.Rendering.RenderOptions.WithGlyphPositioning(Broadside.Rendering.GlyphPositioning glyphPositioning) -> Broadside.Rendering.RenderOptions!
+ Broadside.Rendering.SoftwareRasterizer.ColorFilter.get -> Broadside.Rendering.ColorFilter
+ Broadside.Rendering.SoftwareRasterizer.ColorFilter.set -> void
+ Broadside.Rendering.SoftwareRasterizer.GlyphCacheBudget.get -> long
+ Broadside.Rendering.SoftwareRasterizer.GlyphCacheBudget.set -> void
+ Broadside.Rendering.SoftwareRasterizer.GlyphCacheStatistics.get -> Broadside.PdfCacheStatistics
+ Broadside.Rendering.SoftwareRasterizer.GlyphPositioning.get -> Broadside.Rendering.GlyphPositioning
+ Broadside.Rendering.SoftwareRasterizer.GlyphPositioning.set -> void
+ const Broadside.Rendering.SoftwareRasterizer.DefaultGlyphCacheBudget = 4194304 -> long
```

</details>

<details><summary><code>Broadside.Viewer</code>: 165 added, 0 removed</summary>

```diff
+ Broadside.Viewer.AnnotationLayer.FindTarget(int pageIndex, Broadside.Objects.CosDictionary! dictionary) -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.AnnotationLayer.ResetFields(System.Collections.Generic.IEnumerable<Broadside.Forms.PdfTerminalField!>! fields) -> int
+ Broadside.Viewer.AnnotationLayer.SetFieldChoice(Broadside.Viewer.AnnotationTarget target, string? value) -> bool
+ Broadside.Viewer.AnnotationLayer.SetFieldSelection(Broadside.Viewer.AnnotationTarget target, System.Collections.Generic.IEnumerable<int>! indices) -> bool
+ Broadside.Viewer.AnnotationLayer.SetFieldText(Broadside.Viewer.AnnotationTarget target, string? value) -> bool
+ Broadside.Viewer.AnnotationLayer.XfaForm.get -> Broadside.Viewer.XfaFormEventArgs?
+ Broadside.Viewer.AnnotationLayer.XfaFormDetected -> System.EventHandler<Broadside.Viewer.XfaFormEventArgs!>?
+ Broadside.Viewer.DocumentOutline
+ Broadside.Viewer.DocumentOutline.Entries.get -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.OutlineEntry!>!
+ Broadside.Viewer.DocumentOutline.FindEntryFor(int pageIndex) -> Broadside.Viewer.OutlineEntry?
+ Broadside.Viewer.DocumentOutline.GetVisible() -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.OutlineEntry!>!
+ Broadside.Viewer.DocumentOutline.GetVisible(System.Func<Broadside.Viewer.OutlineEntry!, bool>! isOpen) -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.OutlineEntry!>!
+ Broadside.Viewer.DocumentOutline.IsEmpty.get -> bool
+ Broadside.Viewer.DocumentOutline.Roots.get -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.OutlineEntry!>!
+ Broadside.Viewer.DocumentSearch
+ Broadside.Viewer.DocumentSearch.Changed -> System.EventHandler?
+ Broadside.Viewer.DocumentSearch.Clear() -> void
+ Broadside.Viewer.DocumentSearch.Current.get -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.DocumentSearch.CurrentIndex.get -> int
+ Broadside.Viewer.DocumentSearch.Dispose() -> void
+ Broadside.Viewer.DocumentSearch.DocumentSearch(Broadside.Viewer.DocumentSession! session) -> void
+ Broadside.Viewer.DocumentSearch.FailedPageCount.get -> int
+ Broadside.Viewer.DocumentSearch.GetQuads(int pageIndex, System.Span<Broadside.Graphics.Quad> destination) -> int
+ Broadside.Viewer.DocumentSearch.IndexedPageCount.get -> int
+ Broadside.Viewer.DocumentSearch.IsIndexComplete.get -> bool
+ Broadside.Viewer.DocumentSearch.IsIndexing.get -> bool
+ Broadside.Viewer.DocumentSearch.IsSearchComplete.get -> bool
+ Broadside.Viewer.DocumentSearch.MatchCount.get -> int
+ Broadside.Viewer.DocumentSearch.Matches.get -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.SearchMatch!>!
+ Broadside.Viewer.DocumentSearch.MoveTo(int index) -> Broadside.Viewer.SearchMatch!
+ Broadside.Viewer.DocumentSearch.Next() -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.DocumentSearch.Options.get -> Broadside.Viewer.TextSearchOptions!
+ Broadside.Viewer.DocumentSearch.Previous() -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.DocumentSearch.Query.get -> string!
+ Broadside.Viewer.DocumentSearch.Search(string! query, Broadside.Viewer.TextSearchOptions? options = null, int startPage = 0) -> void
+ Broadside.Viewer.DocumentSearch.SearchedPageCount.get -> int
+ Broadside.Viewer.DocumentSearch.Session.get -> Broadside.Viewer.DocumentSession!
+ Broadside.Viewer.DocumentSearch.StartIndexing() -> void
+ Broadside.Viewer.DocumentSession.ColorFilter.get -> Broadside.Rendering.ColorFilter
+ Broadside.Viewer.DocumentSession.ColorFilter.set -> void
+ Broadside.Viewer.FieldEditKind
+ Broadside.Viewer.FieldEditKind.Button = 3 -> Broadside.Viewer.FieldEditKind
+ Broadside.Viewer.FieldEditKind.Choice = 2 -> Broadside.Viewer.FieldEditKind
+ Broadside.Viewer.FieldEditKind.None = 0 -> Broadside.Viewer.FieldEditKind
+ Broadside.Viewer.FieldEditKind.Text = 1 -> Broadside.Viewer.FieldEditKind
+ Broadside.Viewer.FormFilling
+ Broadside.Viewer.FormFilling.Cancel() -> bool
+ Broadside.Viewer.FormFilling.Caret.get -> int
+ Broadside.Viewer.FormFilling.Changed -> System.EventHandler?
+ Broadside.Viewer.FormFilling.Commit() -> bool
+ Broadside.Viewer.FormFilling.Field.get -> Broadside.Forms.PdfTerminalField?
+ Broadside.Viewer.FormFilling.FormFilling(Broadside.Viewer.AnnotationLayer! layer) -> void
+ Broadside.Viewer.FormFilling.GetMissingRequiredFields(System.Collections.Generic.IEnumerable<Broadside.Forms.PdfTerminalField!>? fields = null) -> System.Collections.Generic.IReadOnlyList<Broadside.Forms.PdfTerminalField!>!
+ Broadside.Viewer.FormFilling.HighlightedOption.get -> int
+ Broadside.Viewer.FormFilling.IsDirty.get -> bool
+ Broadside.Viewer.FormFilling.IsReadOnly.get -> bool
+ Broadside.Viewer.FormFilling.IsRequired.get -> bool
+ Broadside.Viewer.FormFilling.KeyDown(Broadside.Viewer.InputKey key, Broadside.Viewer.InputModifiers modifiers) -> bool
+ Broadside.Viewer.FormFilling.Kind.get -> Broadside.Viewer.FieldEditKind
+ Broadside.Viewer.FormFilling.Layer.get -> Broadside.Viewer.AnnotationLayer!
+ Broadside.Viewer.FormFilling.MaxLength.get -> int?
+ Broadside.Viewer.FormFilling.SelectAll() -> bool
+ Broadside.Viewer.FormFilling.SelectedOptions.get -> System.Collections.Generic.IReadOnlyList<int>!
+ Broadside.Viewer.FormFilling.SelectionLength.get -> int
+ Broadside.Viewer.FormFilling.SelectionStart.get -> int
+ Broadside.Viewer.FormFilling.SetSelectedOptions(System.Collections.Generic.IEnumerable<int>! indices) -> bool
+ Broadside.Viewer.FormFilling.SetText(string! text, int? caret = null) -> bool
+ Broadside.Viewer.FormFilling.Target.get -> Broadside.Viewer.AnnotationTarget?
+ Broadside.Viewer.FormFilling.Text.get -> string!
+ Broadside.Viewer.FormFilling.TextInput(string! text) -> bool
+ Broadside.Viewer.IRemoteTileRenderer.CanRender(in Broadside.Viewer.Tile tile, Broadside.Rendering.ColorFilter colorFilter) -> bool
+ Broadside.Viewer.IRemoteTileRenderer.RenderAsync(Broadside.Viewer.Tile tile, Broadside.Rendering.ColorFilter colorFilter, Broadside.Viewer.IRenderSurface! surface, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task!
+ Broadside.Viewer.ITileBackend.Begin(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, Broadside.Rendering.ColorFilter colorFilter, System.Threading.CancellationToken cancellationToken) -> Broadside.Viewer.ITileRender!
+ Broadside.Viewer.InputKey.Backspace = 16 -> Broadside.Viewer.InputKey
+ Broadside.Viewer.InputKey.Delete = 17 -> Broadside.Viewer.InputKey
+ Broadside.Viewer.InputKey.Enter = 14 -> Broadside.Viewer.InputKey
+ Broadside.Viewer.InputKey.Escape = 15 -> Broadside.Viewer.InputKey
+ Broadside.Viewer.InputKey.Tab = 13 -> Broadside.Viewer.InputKey
+ Broadside.Viewer.OutlineEntry
+ Broadside.Viewer.OutlineEntry.ActionKind.get -> Broadside.PdfActionKind?
+ Broadside.Viewer.OutlineEntry.Children.get -> System.Collections.Generic.IReadOnlyList<Broadside.Viewer.OutlineEntry!>!
+ Broadside.Viewer.OutlineEntry.Color.get -> Broadside.PdfRgbColor
+ Broadside.Viewer.OutlineEntry.Id.get -> int
+ Broadside.Viewer.OutlineEntry.IsBold.get -> bool
+ Broadside.Viewer.OutlineEntry.IsItalic.get -> bool
+ Broadside.Viewer.OutlineEntry.IsNavigable.get -> bool
+ Broadside.Viewer.OutlineEntry.IsOpen.get -> bool
+ Broadside.Viewer.OutlineEntry.Level.get -> int
+ Broadside.Viewer.OutlineEntry.PageLabel.get -> string?
+ Broadside.Viewer.OutlineEntry.Parent.get -> Broadside.Viewer.OutlineEntry?
+ Broadside.Viewer.OutlineEntry.Target.get -> Broadside.Viewer.ViewTarget?
+ Broadside.Viewer.OutlineEntry.Title.get -> string!
+ Broadside.Viewer.OutlineEntry.Uri.get -> System.Uri?
+ Broadside.Viewer.PageLabelTable
+ Broadside.Viewer.PageLabelTable.Count.get -> int
+ Broadside.Viewer.PageLabelTable.GetLabel(int pageIndex) -> string!
+ Broadside.Viewer.PageLabelTable.HasLabels.get -> bool
+ Broadside.Viewer.PageLabelTable.TryFindPage(string! label, out int pageIndex) -> bool
+ Broadside.Viewer.PageThumbnails
+ Broadside.Viewer.PageThumbnails.Failed -> System.EventHandler<Broadside.Viewer.ThumbnailFailedEventArgs!>?
+ Broadside.Viewer.PageThumbnails.GetScaleAsync(int pageIndex, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<double>
+ Broadside.Viewer.PageThumbnails.PageThumbnails(Broadside.Viewer.DocumentSession! session, Broadside.Viewer.IRenderSurface! surface, Broadside.Viewer.ThumbnailOptions? options = null) -> void
+ Broadside.Viewer.PageThumbnails.RenderAsync(System.Collections.Generic.IEnumerable<int>! pages, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<int>!
+ Broadside.Viewer.SearchMatch
+ Broadside.Viewer.SearchMatch.Bounds.get -> Broadside.PdfRectangle
+ Broadside.Viewer.SearchMatch.Context.get -> string!
+ Broadside.Viewer.SearchMatch.PageIndex.get -> int
+ Broadside.Viewer.SearchMatch.Quads.get -> System.Collections.Generic.IReadOnlyList<Broadside.Graphics.Quad>!
+ Broadside.Viewer.SearchMatch.Text.get -> string!
+ Broadside.Viewer.SoftwareTileBackend.Begin(Broadside.Rendering.DisplayList! list, Broadside.Rendering.Bitmap! target, in Broadside.Graphics.Matrix deviceTransform, Broadside.Rendering.ColorFilter colorFilter, System.Threading.CancellationToken cancellationToken) -> Broadside.Viewer.ITileRender!
+ Broadside.Viewer.TextSearchOptions
+ Broadside.Viewer.TextSearchOptions.MatchCase.get -> bool
+ Broadside.Viewer.TextSearchOptions.MatchCase.set -> void
+ Broadside.Viewer.TextSearchOptions.MatchDiacritics.get -> bool
+ Broadside.Viewer.TextSearchOptions.MatchDiacritics.set -> void
+ Broadside.Viewer.TextSearchOptions.TextSearchOptions() -> void
+ Broadside.Viewer.TextSearchOptions.WholeWord.get -> bool
+ Broadside.Viewer.TextSearchOptions.WholeWord.set -> void
+ Broadside.Viewer.TextSearchOptions.WithMatchCase(bool matchCase = true) -> Broadside.Viewer.TextSearchOptions!
+ Broadside.Viewer.TextSearchOptions.WithMatchDiacritics(bool matchDiacritics = true) -> Broadside.Viewer.TextSearchOptions!
+ Broadside.Viewer.TextSearchOptions.WithWholeWord(bool wholeWord = true) -> Broadside.Viewer.TextSearchOptions!
+ Broadside.Viewer.ThumbnailFailedEventArgs
+ Broadside.Viewer.ThumbnailFailedEventArgs.Exception.get -> System.Exception!
+ Broadside.Viewer.ThumbnailFailedEventArgs.PageIndex.get -> int
+ Broadside.Viewer.ThumbnailOptions
+ Broadside.Viewer.ThumbnailOptions.MaxDeferral.get -> System.TimeSpan
+ Broadside.Viewer.ThumbnailOptions.Size.get -> int
+ Broadside.Viewer.ThumbnailOptions.ThumbnailOptions() -> void
+ Broadside.Viewer.ThumbnailOptions.WithMaxDeferral(System.TimeSpan deferral) -> Broadside.Viewer.ThumbnailOptions!
+ Broadside.Viewer.ThumbnailOptions.WithSize(int pixels) -> Broadside.Viewer.ThumbnailOptions!
+ Broadside.Viewer.ViewTarget
+ Broadside.Viewer.ViewTarget.Bottom.get -> double?
+ Broadside.Viewer.ViewTarget.Bottom.init -> void
+ Broadside.Viewer.ViewTarget.GetViewport(Broadside.Viewer.PageLayout! layout, in Broadside.Viewer.Viewport viewport, double actualSize = 1, double minZoom = 0.1, double maxZoom = 64) -> Broadside.Viewer.Viewport
+ Broadside.Viewer.ViewTarget.Left.get -> double?
+ Broadside.Viewer.ViewTarget.Left.init -> void
+ Broadside.Viewer.ViewTarget.PageIndex.get -> int
+ Broadside.Viewer.ViewTarget.PageIndex.init -> void
+ Broadside.Viewer.ViewTarget.Right.get -> double?
+ Broadside.Viewer.ViewTarget.Right.init -> void
+ Broadside.Viewer.ViewTarget.Top.get -> double?
+ Broadside.Viewer.ViewTarget.Top.init -> void
+ Broadside.Viewer.ViewTarget.View.get -> Broadside.PdfDestinationView
+ Broadside.Viewer.ViewTarget.View.init -> void
+ Broadside.Viewer.ViewTarget.ViewTarget() -> void
+ Broadside.Viewer.ViewTarget.ViewTarget(int PageIndex, Broadside.PdfDestinationView View, double? Left, double? Top, double? Right, double? Bottom, double? Zoom) -> void
+ Broadside.Viewer.ViewTarget.Zoom.get -> double?
+ Broadside.Viewer.ViewTarget.Zoom.init -> void
+ Broadside.Viewer.ViewerOptions.ColorFilter.get -> Broadside.Rendering.ColorFilter
+ Broadside.Viewer.ViewerOptions.ColorFilter.set -> void
+ Broadside.Viewer.ViewerOptions.TransientFieldAppearances.get -> bool
+ Broadside.Viewer.ViewerOptions.TransientFieldAppearances.set -> void
+ Broadside.Viewer.ViewerOptions.WithColorFilter(Broadside.Rendering.ColorFilter colorFilter) -> Broadside.Viewer.ViewerOptions!
+ Broadside.Viewer.ViewerOptions.WithTransientFieldAppearances(bool transient) -> Broadside.Viewer.ViewerOptions!
+ Broadside.Viewer.XfaFormEventArgs
+ Broadside.Viewer.XfaFormEventArgs.Explanation.get -> string!
+ Broadside.Viewer.XfaFormEventArgs.IsDynamic.get -> bool
+ Broadside.Viewer.XfaFormEventArgs.PacketCount.get -> int
+ const Broadside.Viewer.ThumbnailOptions.DefaultSize = 160 -> int
+ override Broadside.Viewer.OutlineEntry.ToString() -> string!
+ static Broadside.Viewer.DocumentOutline.LoadAsync(Broadside.Viewer.DocumentSession! session, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.DocumentOutline!>
+ static Broadside.Viewer.PageLabelTable.LoadAsync(Broadside.Viewer.DocumentSession! session, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.PageLabelTable!>
+ static Broadside.Viewer.ViewTarget.FindNamedAsync(Broadside.Viewer.DocumentSession! session, string! name, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.ValueTask<Broadside.Viewer.ViewTarget?>
+ static Broadside.Viewer.ViewTarget.Resolve(Broadside.PdfDestination? destination) -> Broadside.Viewer.ViewTarget?
+ static readonly Broadside.Viewer.ThumbnailOptions.DefaultMaxDeferral -> System.TimeSpan
```

</details>

<details><summary><code>Broadside.Viewer.Avalonia</code>: 70 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Avalonia.PdfView
+ Broadside.Viewer.Avalonia.PdfView.Accessibility.get -> Broadside.Viewer.AccessibilityBridge?
+ Broadside.Viewer.Avalonia.PdfView.ActionRequested -> System.EventHandler<Broadside.Viewer.ViewerActionEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.AllowAnnotationEditing.get -> bool
+ Broadside.Viewer.Avalonia.PdfView.AllowAnnotationEditing.set -> void
+ Broadside.Viewer.Avalonia.PdfView.Annotations.get -> Broadside.Viewer.AnnotationLayer?
+ Broadside.Viewer.Avalonia.PdfView.ClearSearch() -> void
+ Broadside.Viewer.Avalonia.PdfView.ColorFilter.get -> Broadside.Rendering.ColorFilter?
+ Broadside.Viewer.Avalonia.PdfView.ColorFilter.set -> void
+ Broadside.Viewer.Avalonia.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Avalonia.PdfView.CurrentSession.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Avalonia.PdfView.Dispose() -> void
+ Broadside.Viewer.Avalonia.PdfView.Error -> System.EventHandler<Broadside.Viewer.Avalonia.PdfViewErrorEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.Find(string! query, Broadside.Viewer.TextSearchOptions? options = null) -> void
+ Broadside.Viewer.Avalonia.PdfView.FindNext() -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.Avalonia.PdfView.FindPrevious() -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.Avalonia.PdfView.GoTo(Broadside.Viewer.ViewTarget target) -> void
+ Broadside.Viewer.Avalonia.PdfView.GoToPage(int pageIndex) -> void
+ Broadside.Viewer.Avalonia.PdfView.LayoutOptions.get -> Broadside.Viewer.PageLayoutOptions?
+ Broadside.Viewer.Avalonia.PdfView.LayoutOptions.set -> void
+ Broadside.Viewer.Avalonia.PdfView.NextPage() -> void
+ Broadside.Viewer.Avalonia.PdfView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Avalonia.PdfView.Options.set -> void
+ Broadside.Viewer.Avalonia.PdfView.PageLabels.get -> Broadside.Viewer.PageLabelTable?
+ Broadside.Viewer.Avalonia.PdfView.PdfView() -> void
+ Broadside.Viewer.Avalonia.PdfView.PreviousPage() -> void
+ Broadside.Viewer.Avalonia.PdfView.Redraw() -> void
+ Broadside.Viewer.Avalonia.PdfView.Reveal(int pageIndex, Broadside.PdfRectangle area) -> void
+ Broadside.Viewer.Avalonia.PdfView.ScrollBy(double deltaX, double deltaY) -> void
+ Broadside.Viewer.Avalonia.PdfView.Search.get -> Broadside.Viewer.DocumentSearch?
+ Broadside.Viewer.Avalonia.PdfView.Selection.get -> Broadside.Viewer.TextSelection?
+ Broadside.Viewer.Avalonia.PdfView.Session.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Avalonia.PdfView.Session.set -> void
+ Broadside.Viewer.Avalonia.PdfView.ShowAnnotations.get -> bool
+ Broadside.Viewer.Avalonia.PdfView.ShowAnnotations.set -> void
+ Broadside.Viewer.Avalonia.PdfView.Source.get -> string?
+ Broadside.Viewer.Avalonia.PdfView.Source.set -> void
+ Broadside.Viewer.Avalonia.PdfView.State.get -> Broadside.Viewer.Avalonia.PdfViewState
+ Broadside.Viewer.Avalonia.PdfView.StateChanged -> System.EventHandler<Broadside.Viewer.Avalonia.PdfViewStateChangedEventArgs!>?
+ Broadside.Viewer.Avalonia.PdfView.ZoomBy(double factor) -> void
+ Broadside.Viewer.Avalonia.PdfView.ZoomTo(Broadside.Viewer.ZoomMode mode) -> void
+ Broadside.Viewer.Avalonia.PdfViewAutomationPeer
+ Broadside.Viewer.Avalonia.PdfViewAutomationPeer.PdfViewAutomationPeer(Broadside.Viewer.Avalonia.PdfView! owner) -> void
+ Broadside.Viewer.Avalonia.PdfViewAutomationPeer.Viewer.get -> Broadside.Viewer.Avalonia.PdfView!
+ Broadside.Viewer.Avalonia.PdfViewErrorEventArgs
+ Broadside.Viewer.Avalonia.PdfViewErrorEventArgs.Exception.get -> System.Exception!
+ Broadside.Viewer.Avalonia.PdfViewErrorEventArgs.PdfViewErrorEventArgs(System.Exception! exception) -> void
+ Broadside.Viewer.Avalonia.PdfViewState
+ Broadside.Viewer.Avalonia.PdfViewState.IsLoading.get -> bool
+ Broadside.Viewer.Avalonia.PdfViewState.IsLoading.init -> void
+ Broadside.Viewer.Avalonia.PdfViewState.IsRendering.get -> bool
+ Broadside.Viewer.Avalonia.PdfViewState.IsRendering.init -> void
+ Broadside.Viewer.Avalonia.PdfViewState.PageCount.get -> int
+ Broadside.Viewer.Avalonia.PdfViewState.PageCount.init -> void
+ Broadside.Viewer.Avalonia.PdfViewState.PageIndex.get -> int
+ Broadside.Viewer.Avalonia.PdfViewState.PageIndex.init -> void
+ Broadside.Viewer.Avalonia.PdfViewState.PdfViewState() -> void
+ Broadside.Viewer.Avalonia.PdfViewState.PdfViewState(int PageIndex, int PageCount, double Zoom, bool IsLoading, bool IsRendering) -> void
+ Broadside.Viewer.Avalonia.PdfViewState.Zoom.get -> double
+ Broadside.Viewer.Avalonia.PdfViewState.Zoom.init -> void
+ Broadside.Viewer.Avalonia.PdfViewStateChangedEventArgs
+ Broadside.Viewer.Avalonia.PdfViewStateChangedEventArgs.PdfViewStateChangedEventArgs(Broadside.Viewer.Avalonia.PdfViewState state) -> void
+ Broadside.Viewer.Avalonia.PdfViewStateChangedEventArgs.State.get -> Broadside.Viewer.Avalonia.PdfViewState
+ override Broadside.Viewer.Avalonia.PdfView.Render(Avalonia.Media.DrawingContext! context) -> void
+ static readonly Broadside.Viewer.Avalonia.PdfView.AllowAnnotationEditingProperty -> Avalonia.StyledProperty<bool>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.ColorFilterProperty -> Avalonia.StyledProperty<Broadside.Rendering.ColorFilter?>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.LayoutOptionsProperty -> Avalonia.StyledProperty<Broadside.Viewer.PageLayoutOptions?>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.SessionProperty -> Avalonia.StyledProperty<Broadside.Viewer.DocumentSession?>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.ShowAnnotationsProperty -> Avalonia.StyledProperty<bool>!
+ static readonly Broadside.Viewer.Avalonia.PdfView.SourceProperty -> Avalonia.StyledProperty<string?>!
```

</details>

<details><summary><code>Broadside.Viewer.Blazor</code>: 7 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Blazor.PdfViewer.ColorFilter.get -> Broadside.Rendering.ColorFilter?
+ Broadside.Viewer.Blazor.PdfViewer.ColorFilter.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.Forms.get -> Broadside.Viewer.FormFilling?
+ Broadside.Viewer.Blazor.PdfViewer.GoTo(Broadside.Viewer.ViewTarget target) -> void
+ Broadside.Viewer.Blazor.PdfViewer.OnXfaForm.get -> Microsoft.AspNetCore.Components.EventCallback<Broadside.Viewer.XfaFormEventArgs!>
+ Broadside.Viewer.Blazor.PdfViewer.OnXfaForm.set -> void
+ Broadside.Viewer.Blazor.PdfViewer.Search.get -> Broadside.Viewer.DocumentSearch?
```

</details>

<details><summary><code>Broadside.Viewer.Maui</code>: 68 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Maui.PdfAnnotationsPanel
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.Edited -> System.EventHandler?
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.PdfAnnotationsPanel() -> void
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.RefreshAsync() -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfAnnotationsPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel.FileName.get -> string?
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel.FileName.set -> void
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel.PdfDocumentInfoPanel() -> void
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel.Refresh() -> void
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfDocumentInfoPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfFormPanel
+ Broadside.Viewer.Maui.PdfFormPanel.Edited -> System.EventHandler?
+ Broadside.Viewer.Maui.PdfFormPanel.FieldCount.get -> int
+ Broadside.Viewer.Maui.PdfFormPanel.PdfFormPanel() -> void
+ Broadside.Viewer.Maui.PdfFormPanel.RefreshAsync() -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfFormPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfFormPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfFormPanel.XfaExplanation.get -> string?
+ Broadside.Viewer.Maui.PdfOutlinePanel
+ Broadside.Viewer.Maui.PdfOutlinePanel.Activate(int index) -> bool
+ Broadside.Viewer.Maui.PdfOutlinePanel.PdfOutlinePanel() -> void
+ Broadside.Viewer.Maui.PdfOutlinePanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfOutlinePanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfOutlinePanel.VisibleCount.get -> int
+ Broadside.Viewer.Maui.PdfSearchPanel
+ Broadside.Viewer.Maui.PdfSearchPanel.Clear() -> void
+ Broadside.Viewer.Maui.PdfSearchPanel.PdfSearchPanel() -> void
+ Broadside.Viewer.Maui.PdfSearchPanel.Query.get -> string!
+ Broadside.Viewer.Maui.PdfSearchPanel.Query.set -> void
+ Broadside.Viewer.Maui.PdfSearchPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfSearchPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfSignaturesPanel
+ Broadside.Viewer.Maui.PdfSignaturesPanel.PdfSignaturesPanel() -> void
+ Broadside.Viewer.Maui.PdfSignaturesPanel.RefreshAsync() -> System.Threading.Tasks.Task!
+ Broadside.Viewer.Maui.PdfSignaturesPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfSignaturesPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfThumbnailsPanel
+ Broadside.Viewer.Maui.PdfThumbnailsPanel.Activate(int pageIndex) -> void
+ Broadside.Viewer.Maui.PdfThumbnailsPanel.PageCount.get -> int
+ Broadside.Viewer.Maui.PdfThumbnailsPanel.PdfThumbnailsPanel() -> void
+ Broadside.Viewer.Maui.PdfThumbnailsPanel.RenderedCount.get -> int
+ Broadside.Viewer.Maui.PdfThumbnailsPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfThumbnailsPanel.Viewer.set -> void
+ Broadside.Viewer.Maui.PdfView.ColorFilter.get -> Broadside.Rendering.ColorFilter?
+ Broadside.Viewer.Maui.PdfView.ColorFilter.set -> void
+ Broadside.Viewer.Maui.PdfView.DocumentChanged -> System.EventHandler?
+ Broadside.Viewer.Maui.PdfView.Forms.get -> Broadside.Viewer.FormFilling?
+ Broadside.Viewer.Maui.PdfView.GoTo(Broadside.Viewer.ViewTarget target) -> void
+ Broadside.Viewer.Maui.PdfView.Redraw() -> void
+ Broadside.Viewer.Maui.PdfView.Reveal(int pageIndex, Broadside.PdfRectangle area) -> void
+ Broadside.Viewer.Maui.PdfView.Search.get -> Broadside.Viewer.DocumentSearch?
+ Broadside.Viewer.Maui.PdfViewSettingsPanel
+ Broadside.Viewer.Maui.PdfViewSettingsPanel.PdfViewSettingsPanel() -> void
+ Broadside.Viewer.Maui.PdfViewSettingsPanel.Viewer.get -> Broadside.Viewer.Maui.PdfView?
+ Broadside.Viewer.Maui.PdfViewSettingsPanel.Viewer.set -> void
+ static readonly Broadside.Viewer.Maui.PdfAnnotationsPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfDocumentInfoPanel.FileNameProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfDocumentInfoPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfFormPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfOutlinePanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfSearchPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfSignaturesPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfThumbnailsPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfView.ColorFilterProperty -> Microsoft.Maui.Controls.BindableProperty!
+ static readonly Broadside.Viewer.Maui.PdfViewSettingsPanel.ViewerProperty -> Microsoft.Maui.Controls.BindableProperty!
```

</details>

<details><summary><code>Broadside.Viewer.Uno</code>: 74 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Uno.AccessibleNodeAutomationPeer
+ Broadside.Viewer.Uno.AccessibleNodeAutomationPeer.Node.get -> Broadside.Viewer.AccessibleNode!
+ Broadside.Viewer.Uno.GlobalStaticResources
+ Broadside.Viewer.Uno.GlobalStaticResources.GlobalStaticResources() -> void
+ Broadside.Viewer.Uno.PdfView
+ Broadside.Viewer.Uno.PdfView.Accessibility.get -> Broadside.Viewer.AccessibilityBridge?
+ Broadside.Viewer.Uno.PdfView.ActionRequested -> System.EventHandler<Broadside.Viewer.ViewerActionEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.AllowAnnotationEditing.get -> bool
+ Broadside.Viewer.Uno.PdfView.AllowAnnotationEditing.set -> void
+ Broadside.Viewer.Uno.PdfView.Annotations.get -> Broadside.Viewer.AnnotationLayer?
+ Broadside.Viewer.Uno.PdfView.ClearFind() -> void
+ Broadside.Viewer.Uno.PdfView.Close() -> void
+ Broadside.Viewer.Uno.PdfView.ColorFilter.get -> Broadside.Rendering.ColorFilter?
+ Broadside.Viewer.Uno.PdfView.ColorFilter.set -> void
+ Broadside.Viewer.Uno.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Uno.PdfView.CurrentSession.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Uno.PdfView.Error -> System.EventHandler<Broadside.Viewer.Uno.PdfViewErrorEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.Find(string! query, Broadside.Viewer.TextSearchOptions? options = null) -> void
+ Broadside.Viewer.Uno.PdfView.FindNext() -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.Uno.PdfView.FindPrevious() -> Broadside.Viewer.SearchMatch?
+ Broadside.Viewer.Uno.PdfView.Forms.get -> Broadside.Viewer.FormFilling?
+ Broadside.Viewer.Uno.PdfView.GoToPage(int pageIndex) -> void
+ Broadside.Viewer.Uno.PdfView.LayoutOptions.get -> Broadside.Viewer.PageLayoutOptions?
+ Broadside.Viewer.Uno.PdfView.LayoutOptions.set -> void
+ Broadside.Viewer.Uno.PdfView.NextPage() -> void
+ Broadside.Viewer.Uno.PdfView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Uno.PdfView.Options.set -> void
+ Broadside.Viewer.Uno.PdfView.PageLabels.get -> Broadside.Viewer.PageLabelTable?
+ Broadside.Viewer.Uno.PdfView.PdfView() -> void
+ Broadside.Viewer.Uno.PdfView.PreviousPage() -> void
+ Broadside.Viewer.Uno.PdfView.Reveal(int pageIndex, Broadside.PdfRectangle area) -> void
+ Broadside.Viewer.Uno.PdfView.ScrollBy(double deltaX, double deltaY) -> void
+ Broadside.Viewer.Uno.PdfView.Search.get -> Broadside.Viewer.DocumentSearch?
+ Broadside.Viewer.Uno.PdfView.Selection.get -> Broadside.Viewer.TextSelection?
+ Broadside.Viewer.Uno.PdfView.Session.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Uno.PdfView.Session.set -> void
+ Broadside.Viewer.Uno.PdfView.ShowAnnotations.get -> bool
+ Broadside.Viewer.Uno.PdfView.ShowAnnotations.set -> void
+ Broadside.Viewer.Uno.PdfView.Source.get -> string?
+ Broadside.Viewer.Uno.PdfView.Source.set -> void
+ Broadside.Viewer.Uno.PdfView.State.get -> Broadside.Viewer.Uno.PdfViewState
+ Broadside.Viewer.Uno.PdfView.StateChanged -> System.EventHandler<Broadside.Viewer.Uno.PdfViewStateChangedEventArgs!>?
+ Broadside.Viewer.Uno.PdfView.ZoomBy(double factor) -> void
+ Broadside.Viewer.Uno.PdfView.ZoomTo(Broadside.Viewer.ZoomMode mode) -> void
+ Broadside.Viewer.Uno.PdfViewAutomationPeer
+ Broadside.Viewer.Uno.PdfViewAutomationPeer.GetPageText(int pageIndex) -> System.Collections.Generic.IReadOnlyList<string!>!
+ Broadside.Viewer.Uno.PdfViewErrorEventArgs
+ Broadside.Viewer.Uno.PdfViewErrorEventArgs.Exception.get -> System.Exception!
+ Broadside.Viewer.Uno.PdfViewErrorEventArgs.PdfViewErrorEventArgs(System.Exception! exception) -> void
+ Broadside.Viewer.Uno.PdfViewState
+ Broadside.Viewer.Uno.PdfViewState.IsLoading.get -> bool
+ Broadside.Viewer.Uno.PdfViewState.IsLoading.init -> void
+ Broadside.Viewer.Uno.PdfViewState.IsRendering.get -> bool
+ Broadside.Viewer.Uno.PdfViewState.IsRendering.init -> void
+ Broadside.Viewer.Uno.PdfViewState.PageCount.get -> int
+ Broadside.Viewer.Uno.PdfViewState.PageCount.init -> void
+ Broadside.Viewer.Uno.PdfViewState.PageIndex.get -> int
+ Broadside.Viewer.Uno.PdfViewState.PageIndex.init -> void
+ Broadside.Viewer.Uno.PdfViewState.PdfViewState() -> void
+ Broadside.Viewer.Uno.PdfViewState.PdfViewState(int PageIndex, int PageCount, double Zoom, bool IsLoading, bool IsRendering) -> void
+ Broadside.Viewer.Uno.PdfViewState.Zoom.get -> double
+ Broadside.Viewer.Uno.PdfViewState.Zoom.init -> void
+ Broadside.Viewer.Uno.PdfViewStateChangedEventArgs
+ Broadside.Viewer.Uno.PdfViewStateChangedEventArgs.PdfViewStateChangedEventArgs(Broadside.Viewer.Uno.PdfViewState state) -> void
+ Broadside.Viewer.Uno.PdfViewStateChangedEventArgs.State.get -> Broadside.Viewer.Uno.PdfViewState
+ static Broadside.Viewer.Uno.GlobalStaticResources.Initialize() -> void
+ static Broadside.Viewer.Uno.GlobalStaticResources.RegisterDefaultStyles() -> void
+ static Broadside.Viewer.Uno.GlobalStaticResources.RegisterResourceDictionariesBySource() -> void
+ static readonly Broadside.Viewer.Uno.PdfView.AllowAnnotationEditingProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.ColorFilterProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.LayoutOptionsProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.SessionProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.ShowAnnotationsProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.Uno.PdfView.SourceProperty -> Microsoft.UI.Xaml.DependencyProperty!
```

</details>

<details><summary><code>Broadside.Viewer.WinUI</code>: 56 added, 0 removed</summary>

```diff
+ Broadside.Viewer.WinUI.PdfView
+ Broadside.Viewer.WinUI.PdfView.Accessibility.get -> Broadside.Viewer.AccessibilityBridge?
+ Broadside.Viewer.WinUI.PdfView.ActionRequested -> System.EventHandler<Broadside.Viewer.ViewerActionEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.AllowAnnotationEditing.get -> bool
+ Broadside.Viewer.WinUI.PdfView.AllowAnnotationEditing.set -> void
+ Broadside.Viewer.WinUI.PdfView.Annotations.get -> Broadside.Viewer.AnnotationLayer?
+ Broadside.Viewer.WinUI.PdfView.ColorFilter.get -> Broadside.Rendering.ColorFilter?
+ Broadside.Viewer.WinUI.PdfView.ColorFilter.set -> void
+ Broadside.Viewer.WinUI.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.WinUI.PdfView.CurrentSession.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.WinUI.PdfView.Dispose() -> void
+ Broadside.Viewer.WinUI.PdfView.Error -> System.EventHandler<Broadside.Viewer.WinUI.PdfViewErrorEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.GoToPage(int pageIndex) -> void
+ Broadside.Viewer.WinUI.PdfView.LayoutOptions.get -> Broadside.Viewer.PageLayoutOptions?
+ Broadside.Viewer.WinUI.PdfView.LayoutOptions.set -> void
+ Broadside.Viewer.WinUI.PdfView.NextPage() -> void
+ Broadside.Viewer.WinUI.PdfView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.WinUI.PdfView.Options.set -> void
+ Broadside.Viewer.WinUI.PdfView.PdfView() -> void
+ Broadside.Viewer.WinUI.PdfView.PreviousPage() -> void
+ Broadside.Viewer.WinUI.PdfView.Reveal(int pageIndex, Broadside.PdfRectangle area) -> void
+ Broadside.Viewer.WinUI.PdfView.ScrollBy(double deltaX, double deltaY) -> void
+ Broadside.Viewer.WinUI.PdfView.Search.get -> Broadside.Viewer.DocumentSearch?
+ Broadside.Viewer.WinUI.PdfView.Selection.get -> Broadside.Viewer.TextSelection?
+ Broadside.Viewer.WinUI.PdfView.Session.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.WinUI.PdfView.Session.set -> void
+ Broadside.Viewer.WinUI.PdfView.ShowAnnotations.get -> bool
+ Broadside.Viewer.WinUI.PdfView.ShowAnnotations.set -> void
+ Broadside.Viewer.WinUI.PdfView.Source.get -> string?
+ Broadside.Viewer.WinUI.PdfView.Source.set -> void
+ Broadside.Viewer.WinUI.PdfView.State.get -> Broadside.Viewer.WinUI.PdfViewState
+ Broadside.Viewer.WinUI.PdfView.StateChanged -> System.EventHandler<Broadside.Viewer.WinUI.PdfViewStateChangedEventArgs!>?
+ Broadside.Viewer.WinUI.PdfView.ZoomBy(double factor) -> void
+ Broadside.Viewer.WinUI.PdfView.ZoomTo(Broadside.Viewer.ZoomMode mode) -> void
+ Broadside.Viewer.WinUI.PdfViewErrorEventArgs
+ Broadside.Viewer.WinUI.PdfViewErrorEventArgs.Exception.get -> System.Exception!
+ Broadside.Viewer.WinUI.PdfViewErrorEventArgs.PdfViewErrorEventArgs(System.Exception! exception) -> void
+ Broadside.Viewer.WinUI.PdfViewState
+ Broadside.Viewer.WinUI.PdfViewState.IsLoading.get -> bool
+ Broadside.Viewer.WinUI.PdfViewState.IsLoading.init -> void
+ Broadside.Viewer.WinUI.PdfViewState.IsRendering.get -> bool
+ Broadside.Viewer.WinUI.PdfViewState.IsRendering.init -> void
+ Broadside.Viewer.WinUI.PdfViewState.PageCount.get -> int
+ Broadside.Viewer.WinUI.PdfViewState.PageCount.init -> void
+ Broadside.Viewer.WinUI.PdfViewState.PageIndex.get -> int
+ Broadside.Viewer.WinUI.PdfViewState.PageIndex.init -> void
+ Broadside.Viewer.WinUI.PdfViewState.PdfViewState() -> void
+ Broadside.Viewer.WinUI.PdfViewState.PdfViewState(int PageIndex, int PageCount, double Zoom, bool IsLoading, bool IsRendering) -> void
+ Broadside.Viewer.WinUI.PdfViewState.Zoom.get -> double
+ Broadside.Viewer.WinUI.PdfViewState.Zoom.init -> void
+ Broadside.Viewer.WinUI.PdfViewStateChangedEventArgs
+ Broadside.Viewer.WinUI.PdfViewStateChangedEventArgs.PdfViewStateChangedEventArgs(Broadside.Viewer.WinUI.PdfViewState state) -> void
+ Broadside.Viewer.WinUI.PdfViewStateChangedEventArgs.State.get -> Broadside.Viewer.WinUI.PdfViewState
+ static readonly Broadside.Viewer.WinUI.PdfView.AllowAnnotationEditingProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfView.ShowAnnotationsProperty -> Microsoft.UI.Xaml.DependencyProperty!
+ static readonly Broadside.Viewer.WinUI.PdfView.SourceProperty -> Microsoft.UI.Xaml.DependencyProperty!
```

</details>

<details><summary><code>Broadside.Viewer.Wpf</code>: 59 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Wpf.PdfView
+ Broadside.Viewer.Wpf.PdfView.Accessibility.get -> Broadside.Viewer.AccessibilityBridge?
+ Broadside.Viewer.Wpf.PdfView.ActionRequested -> System.EventHandler<Broadside.Viewer.ViewerActionEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.AllowAnnotationEditing.get -> bool
+ Broadside.Viewer.Wpf.PdfView.AllowAnnotationEditing.set -> void
+ Broadside.Viewer.Wpf.PdfView.Annotations.get -> Broadside.Viewer.AnnotationLayer?
+ Broadside.Viewer.Wpf.PdfView.ColorFilter.get -> Broadside.Rendering.ColorFilter?
+ Broadside.Viewer.Wpf.PdfView.ColorFilter.set -> void
+ Broadside.Viewer.Wpf.PdfView.CopySelectionAsync() -> System.Threading.Tasks.Task<string?>!
+ Broadside.Viewer.Wpf.PdfView.CurrentSession.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Wpf.PdfView.Dispose() -> void
+ Broadside.Viewer.Wpf.PdfView.Error -> System.EventHandler<Broadside.Viewer.Wpf.PdfViewErrorEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.GoToPage(int pageIndex) -> void
+ Broadside.Viewer.Wpf.PdfView.LayoutOptions.get -> Broadside.Viewer.PageLayoutOptions?
+ Broadside.Viewer.Wpf.PdfView.LayoutOptions.set -> void
+ Broadside.Viewer.Wpf.PdfView.NextPage() -> void
+ Broadside.Viewer.Wpf.PdfView.Options.get -> Broadside.Viewer.ViewerOptions?
+ Broadside.Viewer.Wpf.PdfView.Options.set -> void
+ Broadside.Viewer.Wpf.PdfView.PdfView() -> void
+ Broadside.Viewer.Wpf.PdfView.PreviousPage() -> void
+ Broadside.Viewer.Wpf.PdfView.Reveal(int pageIndex, Broadside.PdfRectangle area) -> void
+ Broadside.Viewer.Wpf.PdfView.ScrollBy(double deltaX, double deltaY) -> void
+ Broadside.Viewer.Wpf.PdfView.Search.get -> Broadside.Viewer.DocumentSearch?
+ Broadside.Viewer.Wpf.PdfView.Selection.get -> Broadside.Viewer.TextSelection?
+ Broadside.Viewer.Wpf.PdfView.Session.get -> Broadside.Viewer.DocumentSession?
+ Broadside.Viewer.Wpf.PdfView.Session.set -> void
+ Broadside.Viewer.Wpf.PdfView.ShowAnnotations.get -> bool
+ Broadside.Viewer.Wpf.PdfView.ShowAnnotations.set -> void
+ Broadside.Viewer.Wpf.PdfView.Source.get -> string?
+ Broadside.Viewer.Wpf.PdfView.Source.set -> void
+ Broadside.Viewer.Wpf.PdfView.State.get -> Broadside.Viewer.Wpf.PdfViewState
+ Broadside.Viewer.Wpf.PdfView.StateChanged -> System.EventHandler<Broadside.Viewer.Wpf.PdfViewStateChangedEventArgs!>?
+ Broadside.Viewer.Wpf.PdfView.ZoomBy(double factor) -> void
+ Broadside.Viewer.Wpf.PdfView.ZoomTo(Broadside.Viewer.ZoomMode mode) -> void
+ Broadside.Viewer.Wpf.PdfViewErrorEventArgs
+ Broadside.Viewer.Wpf.PdfViewErrorEventArgs.Exception.get -> System.Exception!
+ Broadside.Viewer.Wpf.PdfViewErrorEventArgs.PdfViewErrorEventArgs(System.Exception! exception) -> void
+ Broadside.Viewer.Wpf.PdfViewState
+ Broadside.Viewer.Wpf.PdfViewState.IsLoading.get -> bool
+ Broadside.Viewer.Wpf.PdfViewState.IsLoading.init -> void
+ Broadside.Viewer.Wpf.PdfViewState.IsRendering.get -> bool
+ Broadside.Viewer.Wpf.PdfViewState.IsRendering.init -> void
+ Broadside.Viewer.Wpf.PdfViewState.PageCount.get -> int
+ Broadside.Viewer.Wpf.PdfViewState.PageCount.init -> void
+ Broadside.Viewer.Wpf.PdfViewState.PageIndex.get -> int
+ Broadside.Viewer.Wpf.PdfViewState.PageIndex.init -> void
+ Broadside.Viewer.Wpf.PdfViewState.PdfViewState() -> void
+ Broadside.Viewer.Wpf.PdfViewState.PdfViewState(int PageIndex, int PageCount, double Zoom, bool IsLoading, bool IsRendering) -> void
+ Broadside.Viewer.Wpf.PdfViewState.Zoom.get -> double
+ Broadside.Viewer.Wpf.PdfViewState.Zoom.init -> void
+ Broadside.Viewer.Wpf.PdfViewStateChangedEventArgs
+ Broadside.Viewer.Wpf.PdfViewStateChangedEventArgs.PdfViewStateChangedEventArgs(Broadside.Viewer.Wpf.PdfViewState state) -> void
+ Broadside.Viewer.Wpf.PdfViewStateChangedEventArgs.State.get -> Broadside.Viewer.Wpf.PdfViewState
+ static readonly Broadside.Viewer.Wpf.PdfView.AllowAnnotationEditingProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.ColorFilterProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.LayoutOptionsProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.SessionProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.ShowAnnotationsProperty -> System.Windows.DependencyProperty!
+ static readonly Broadside.Viewer.Wpf.PdfView.SourceProperty -> System.Windows.DependencyProperty!
```

</details>

## 0.1.0-preview.7 (2026-11-14)

Changes since [`v0.1.0-preview.6`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.6). Full diff: [`v0.1.0-preview.6...v0.1.0-preview.7`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.6...v0.1.0-preview.7).

### Breaking changes

- Public API removed or changed in `Broadside`: see Public API below.

### Features

- **conformance:** check clause citations against the XML documentation ([#240](https://github.com/michaelstonis/Broadside/issues/240))
- **functions:** interpolate Order 3 sampled functions with a cubic spline ([#236](https://github.com/michaelstonis/Broadside/issues/236))
- **rendering:** render the same bytes on every platform ([#233](https://github.com/michaelstonis/Broadside/issues/233))
- **security:** read unencrypted wrapper documents and open their encrypted payload ([#234](https://github.com/michaelstonis/Broadside/issues/234))
- **security:** write unencrypted wrapper documents around an encrypted payload ([#235](https://github.com/michaelstonis/Broadside/issues/235))

### Fixes

- **ci:** allow 2 ulps for cbrt against the platform library and keep the Android smoke reporting when the app is gone ([#233](https://github.com/michaelstonis/Broadside/issues/233))
- **parsing:** record a diagnostic for the remaining silent file-structure repairs ([#238](https://github.com/michaelstonis/Broadside/issues/238))
- **parsing:** keep table entries beyond Size in lenient mode ([#238](https://github.com/michaelstonis/Broadside/issues/238))

### Performance

- **cos:** keep cross-reference entries compact and copy large streams in windows on save ([#237](https://github.com/michaelstonis/Broadside/issues/237))
- **cos:** record the allocation baseline of compact cross-reference entries ([#237](https://github.com/michaelstonis/Broadside/issues/237))
- **numerics:** table-driven deterministic pow and single-kernel degree sine and cosine ([#233](https://github.com/michaelstonis/Broadside/issues/233))
- **rendering:** compute the arc step once per stroke and skip the angle math for joins too small to need arc points ([#233](https://github.com/michaelstonis/Broadside/issues/233))

### Refactoring

- **annotations:** subtypes read their own entries through shared readers ([#253](https://github.com/michaelstonis/Broadside/issues/253))
- **annotations:** delete the retired subtype readers from PdfAnnotation ([#254](https://github.com/michaelstonis/Broadside/issues/254))
- **api:** async entry points mirror their synchronous overloads ([#250](https://github.com/michaelstonis/Broadside/issues/250))
- **diagnostics:** give diagnostic codes a public, typed catalog ([#242](https://github.com/michaelstonis/Broadside/issues/242))
- **diagnostics:** font, CharString, CFF, Type 1, Type 3, CMap and text codes use the public catalog ([#245](https://github.com/michaelstonis/Broadside/issues/245))
- **diagnostics:** move file structure, object, security and catalog report sites to the public catalog ([#243](https://github.com/michaelstonis/Broadside/issues/243))
- **diagnostics:** keep one set of typed DiagnosticSink overloads after the parallel migrations ([#243](https://github.com/michaelstonis/Broadside/issues/243), [#245](https://github.com/michaelstonis/Broadside/issues/245))
- **diagnostics:** migrate content, color and document-model report sites to the public catalog ([#246](https://github.com/michaelstonis/Broadside/issues/246))
- **diagnostics:** report filter, codec and image codes from the public catalog ([#244](https://github.com/michaelstonis/Broadside/issues/244))
- **diagnostics:** extension-point contexts report typed codes ([#248](https://github.com/michaelstonis/Broadside/issues/248))
- **diagnostics:** retire the internal diagnostic catalog and guard the public one ([#247](https://github.com/michaelstonis/Broadside/issues/247))
- **files:** read associated files through their owners ([#249](https://github.com/michaelstonis/Broadside/issues/249))
- **filters:** split the DCT decoder by responsibility ([#252](https://github.com/michaelstonis/Broadside/issues/252))
- **images:** one geometry value, enums for SMaskInData and the Adobe transform, one name each for image masks and the decoded-size limit ([#251](https://github.com/michaelstonis/Broadside/issues/251))

### Documentation

- **bench:** note the cross-reference and save timings of compact entries ([#237](https://github.com/michaelstonis/Broadside/issues/237))
- **conformance:** close every conformance row for v1 ([#241](https://github.com/michaelstonis/Broadside/issues/241))

### Tests

- **corpus:** re-triage the real-world snapshots and gate allowlists after the beyond-Size change ([#238](https://github.com/michaelstonis/Broadside/issues/238))
- **diagnostics:** the internal catalog may be empty once every area has moved ([#244](https://github.com/michaelstonis/Broadside/issues/244))
- **diagnostics:** let the catalog guard allow owner-prefixed third-party codes ([#247](https://github.com/michaelstonis/Broadside/issues/247))
- **files:** read the wrapper's associated files through the document ([#235](https://github.com/michaelstonis/Broadside/issues/235), [#249](https://github.com/michaelstonis/Broadside/issues/249))
- **files:** leave the unencrypted wrapper out of the encrypted-file theories ([#234](https://github.com/michaelstonis/Broadside/issues/234))
- **hosting:** guard that every option and diagnostic reaches the hosted engine ([#239](https://github.com/michaelstonis/Broadside/issues/239))
- **hosting:** sample a valid cryptographic filter version in the options guard ([#239](https://github.com/michaelstonis/Broadside/issues/239))
- **numerics:** check cbrt exactly instead of against the platform library, which is up to 3 ulps off on glibc ([#233](https://github.com/michaelstonis/Broadside/issues/233))
- **structure:** accept one more real-world structure tree recovered by the xref repairs ([#238](https://github.com/michaelstonis/Broadside/issues/238))

### Chores

- **bench:** re-record the allocation baseline from the CI runner after the 7A sweep
- **bench:** re-record FirstPaint allocation after stroker arc-step fields

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.6...v0.1.0-preview.7)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 774 | 63 |

<details><summary><code>Broadside</code>: 774 added, 63 removed</summary>

```diff
- Broadside.Content.ImageEvent.IsStencil.get -> bool
- Broadside.Filters.FilterContext.Report(string! code, Broadside.Diagnostics.DiagnosticSeverity severity, string! message) -> void
- Broadside.Filters.ImageFilterContext.BitsPerComponent.get -> int
- Broadside.Filters.ImageFilterContext.BitsPerComponent.init -> void
- Broadside.Filters.ImageFilterContext.ColorComponents.get -> int
- Broadside.Filters.ImageFilterContext.ColorComponents.init -> void
- Broadside.Filters.ImageFilterContext.Height.get -> int
- Broadside.Filters.ImageFilterContext.Height.init -> void
- Broadside.Filters.ImageFilterContext.IsStencil.get -> bool
- Broadside.Filters.ImageFilterContext.IsStencil.init -> void
- Broadside.Filters.ImageFilterContext.TryCreateImage(int width, int height, int components, int bitsPerComponent, out Broadside.Images.DecodedImageBuilder? image) -> bool
- Broadside.Filters.ImageFilterContext.WantsAlpha.get -> bool
- Broadside.Filters.ImageFilterContext.WantsAlpha.init -> void
- Broadside.Filters.ImageFilterContext.Width.get -> int
- Broadside.Filters.ImageFilterContext.Width.init -> void
- Broadside.Filters.ImageHeader.BitsPerComponent.get -> int
- Broadside.Filters.ImageHeader.BitsPerComponent.init -> void
- Broadside.Filters.ImageHeader.Components.get -> int
- Broadside.Filters.ImageHeader.Components.init -> void
- Broadside.Filters.ImageHeader.Height.get -> int
- Broadside.Filters.ImageHeader.Height.init -> void
- Broadside.Filters.ImageHeader.ImageHeader(int Width, int Height, int Components, int BitsPerComponent) -> void
- Broadside.Filters.ImageHeader.Width.get -> int
- Broadside.Filters.ImageHeader.Width.init -> void
- Broadside.Fonts.FontProgramContext.Report(string! code, Broadside.Diagnostics.DiagnosticSeverity severity, string! message) -> void
- Broadside.Images.DecodedImage.AdobeTransform.get -> int?
- Broadside.Images.DecodedImage.BitsPerComponent.get -> int
- Broadside.Images.DecodedImage.Components.get -> int
- Broadside.Images.DecodedImage.Height.get -> int
- Broadside.Images.DecodedImage.Width.get -> int
- Broadside.Images.DecodedImageBuilder.AdobeTransform.get -> int?
- Broadside.Images.DecodedImageBuilder.BitsPerComponent.get -> int
- Broadside.Images.DecodedImageBuilder.Components.get -> int
- Broadside.Images.DecodedImageBuilder.Height.get -> int
- Broadside.Images.DecodedImageBuilder.Width.get -> int
- Broadside.Images.PdfImage.IsStencil.get -> bool
- Broadside.Images.PdfImage.SoftMaskInData.get -> int
- Broadside.Images.PdfImageMaskKind.Stencil = 1 -> Broadside.Images.PdfImageMaskKind
- Broadside.PdfDocument.ReadAssociatedFiles(Broadside.Objects.CosDictionary! owner, Broadside.Objects.CosReference? ownerReference = null) -> System.Collections.Generic.IReadOnlyList<Broadside.PdfFileSpecification!>!
- Broadside.PdfDocument.ReadMarkedContentAssociatedFiles(Broadside.Objects.CosObject? properties) -> System.Collections.Generic.IReadOnlyList<Broadside.PdfFileSpecification!>!
- Broadside.PdfDocument.SaveAsync(System.IO.Stream! stream, Broadside.PdfSaveOptions? options = null, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
- Broadside.PdfEngine.OpenAsync(System.IO.Stream! stream) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- Broadside.PdfEngine.OpenAsync(System.IO.Stream! stream, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- Broadside.PdfEngine.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- Broadside.PdfEngine.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- Broadside.PdfOptions.MaxDecodedStreamLength.get -> long
- Broadside.PdfOptions.MaxDecodedStreamLength.set -> void
- Broadside.PdfOptions.WithMaxDecodedStreamLength(long maxLength) -> Broadside.PdfOptions!
- Broadside.Rendering.DisplayImage.BitsPerComponent.get -> int
- Broadside.Rendering.DisplayImage.Components.get -> int
- Broadside.Rendering.DisplayImage.Height.get -> int
- Broadside.Rendering.DisplayImage.Width.get -> int
- Broadside.Security.SecurityHandlerContext.Report(string! code, Broadside.Diagnostics.DiagnosticSeverity severity, string! message) -> void
- const Broadside.PdfOptions.DefaultMaxDecodedStreamLength = 1073741824 -> long
- static Broadside.Images.ImageRows.Stencil(System.ReadOnlySpan<byte> row, int width, bool inverted, System.Span<byte> coverage) -> void
- static Broadside.PdfDocument.OpenAsync(System.IO.Stream! stream) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.IO.Stream! stream, Broadside.PdfOptions! options) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.IO.Stream! stream, Broadside.PdfOptions! options, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.IO.Stream! stream, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri, Broadside.PdfOptions! options) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri, Broadside.PdfOptions! options, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
- static Broadside.PdfDocument.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.Content.ImageEvent.IsImageMask.get -> bool
+ Broadside.Content.MarkedContentEvent.AssociatedFiles.get -> System.Collections.Generic.IReadOnlyList<Broadside.PdfFileSpecification!>!
+ Broadside.Diagnostics.ActionDiagnostics
+ Broadside.Diagnostics.AnnotationDiagnostics
+ Broadside.Diagnostics.CMapDiagnostics
+ Broadside.Diagnostics.CcittDiagnostics
+ Broadside.Diagnostics.CffDiagnostics
+ Broadside.Diagnostics.CharStringDiagnostics
+ Broadside.Diagnostics.ColorDiagnostics
+ Broadside.Diagnostics.ContentDiagnostics
+ Broadside.Diagnostics.DctDiagnostics
+ Broadside.Diagnostics.Diagnostic.Kind.get -> Broadside.Diagnostics.DiagnosticCode!
+ Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Action = 27 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Annotation = 28 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.CMap = 21 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Ccitt = 12 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Cff = 18 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.CharString = 17 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Color = 25 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Content = 23 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Dct = 11 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Document = 4 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.FileSpecification = 9 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.FileStructure = 1 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Filter = 10 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Font = 16 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Form = 29 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Function = 24 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Image = 15 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Jbig2 = 13 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Jpx = 14 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Navigation = 7 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.None = 0 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.ObjectSyntax = 2 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.OptionalContent = 8 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Page = 5 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Saving = 6 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Security = 3 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Shading = 26 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Structure = 30 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Text = 22 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Type1 = 19 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticArea.Type3 = 20 -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticCatalog
+ Broadside.Diagnostics.DiagnosticCode
+ Broadside.Diagnostics.DiagnosticCode.Area.get -> Broadside.Diagnostics.DiagnosticArea
+ Broadside.Diagnostics.DiagnosticCode.Clause.get -> string?
+ Broadside.Diagnostics.DiagnosticCode.DefaultSeverity.get -> Broadside.Diagnostics.DiagnosticSeverity
+ Broadside.Diagnostics.DiagnosticCode.Equals(Broadside.Diagnostics.DiagnosticCode? other) -> bool
+ Broadside.Diagnostics.DiagnosticCode.Name.get -> string!
+ Broadside.Diagnostics.DiagnosticCode.Owner.get -> string?
+ Broadside.Diagnostics.DocumentDiagnostics
+ Broadside.Diagnostics.FileSpecificationDiagnostics
+ Broadside.Diagnostics.FileStructureDiagnostics
+ Broadside.Diagnostics.FilterDiagnostics
+ Broadside.Diagnostics.FontDiagnostics
+ Broadside.Diagnostics.FormDiagnostics
+ Broadside.Diagnostics.FunctionDiagnostics
+ Broadside.Diagnostics.ImageDiagnostics
+ Broadside.Diagnostics.Jbig2Diagnostics
+ Broadside.Diagnostics.JpxDiagnostics
+ Broadside.Diagnostics.NavigationDiagnostics
+ Broadside.Diagnostics.ObjectSyntaxDiagnostics
+ Broadside.Diagnostics.OptionalContentDiagnostics
+ Broadside.Diagnostics.PageDiagnostics
+ Broadside.Diagnostics.SavingDiagnostics
+ Broadside.Diagnostics.SecurityDiagnostics
+ Broadside.Diagnostics.ShadingDiagnostics
+ Broadside.Diagnostics.StructureDiagnostics
+ Broadside.Diagnostics.TextDiagnostics
+ Broadside.Diagnostics.Type1Diagnostics
+ Broadside.Diagnostics.Type3Diagnostics
+ Broadside.Filters.FilterContext.Report(Broadside.Diagnostics.DiagnosticCode! code, Broadside.Diagnostics.DiagnosticSeverity severity, string! message) -> void
+ Broadside.Filters.ImageFilterContext.Geometry.get -> Broadside.Images.ImageGeometry
+ Broadside.Filters.ImageFilterContext.Geometry.init -> void
+ Broadside.Filters.ImageFilterContext.IsImageMask.get -> bool
+ Broadside.Filters.ImageFilterContext.IsImageMask.init -> void
+ Broadside.Filters.ImageFilterContext.SoftMaskInData.get -> Broadside.Images.PdfSoftMaskInData
+ Broadside.Filters.ImageFilterContext.SoftMaskInData.init -> void
+ Broadside.Filters.ImageFilterContext.TryCreateImage(Broadside.Images.ImageGeometry geometry, out Broadside.Images.DecodedImageBuilder? image) -> bool
+ Broadside.Filters.ImageHeader.Geometry.get -> Broadside.Images.ImageGeometry
+ Broadside.Filters.ImageHeader.Geometry.init -> void
+ Broadside.Filters.ImageHeader.ImageHeader(Broadside.Images.ImageGeometry Geometry) -> void
+ Broadside.Fonts.FontProgramContext.Report(Broadside.Diagnostics.DiagnosticCode! code, Broadside.Diagnostics.DiagnosticSeverity severity, string! message) -> void
+ Broadside.Graphics.PdfFormXObject.AssociatedFiles.get -> System.Collections.Generic.IReadOnlyList<Broadside.PdfFileSpecification!>!
+ Broadside.Images.AdobeColorTransform
+ Broadside.Images.AdobeColorTransform.Unknown = 0 -> Broadside.Images.AdobeColorTransform
+ Broadside.Images.AdobeColorTransform.YCCK = 2 -> Broadside.Images.AdobeColorTransform
+ Broadside.Images.AdobeColorTransform.YCbCr = 1 -> Broadside.Images.AdobeColorTransform
+ Broadside.Images.DecodedImage.AdobeTransform.get -> Broadside.Images.AdobeColorTransform?
+ Broadside.Images.DecodedImage.Geometry.get -> Broadside.Images.ImageGeometry
+ Broadside.Images.DecodedImageBuilder.AdobeTransform.get -> Broadside.Images.AdobeColorTransform?
+ Broadside.Images.DecodedImageBuilder.Geometry.get -> Broadside.Images.ImageGeometry
+ Broadside.Images.ImageGeometry
+ Broadside.Images.ImageGeometry.AtReduction(int reduction) -> Broadside.Images.ImageGeometry
+ Broadside.Images.ImageGeometry.BitsPerComponent.get -> int
+ Broadside.Images.ImageGeometry.BitsPerComponent.init -> void
+ Broadside.Images.ImageGeometry.Components.get -> int
+ Broadside.Images.ImageGeometry.Components.init -> void
+ Broadside.Images.ImageGeometry.Height.get -> int
+ Broadside.Images.ImageGeometry.Height.init -> void
+ Broadside.Images.ImageGeometry.ImageGeometry() -> void
+ Broadside.Images.ImageGeometry.ImageGeometry(int Width, int Height, int Components, int BitsPerComponent) -> void
+ Broadside.Images.ImageGeometry.Width.get -> int
+ Broadside.Images.ImageGeometry.Width.init -> void
+ Broadside.Images.PdfImage.AssociatedFiles.get -> System.Collections.Generic.IReadOnlyList<Broadside.PdfFileSpecification!>!
+ Broadside.Images.PdfImage.IsImageMask.get -> bool
+ Broadside.Images.PdfImage.SoftMaskInData.get -> Broadside.Images.PdfSoftMaskInData
+ Broadside.Images.PdfImageMaskKind.ImageMask = 1 -> Broadside.Images.PdfImageMaskKind
+ Broadside.Images.PdfSoftMaskInData
+ Broadside.Images.PdfSoftMaskInData.Alpha = 1 -> Broadside.Images.PdfSoftMaskInData
+ Broadside.Images.PdfSoftMaskInData.None = 0 -> Broadside.Images.PdfSoftMaskInData
+ Broadside.Images.PdfSoftMaskInData.PremultipliedAlpha = 2 -> Broadside.Images.PdfSoftMaskInData
+ Broadside.PdfDocument.EncryptedPayload.get -> Broadside.PdfEncryptedPayload?
+ Broadside.PdfDocument.IsUnencryptedWrapper.get -> bool
+ Broadside.PdfDocument.SaveAsync(System.IO.Stream! stream, Broadside.PdfSaveOptions! options, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.PdfDocument.SaveAsync(System.IO.Stream! stream, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.PdfDocument.SaveAsync(string! path, Broadside.PdfSaveOptions! options, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.PdfDocument.SaveAsync(string! path, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task!
+ Broadside.PdfEncryptedPayload
+ Broadside.PdfEncryptedPayload.CryptographicFilter.get -> Broadside.Objects.CosName?
+ Broadside.PdfEncryptedPayload.CryptographicFilterVersion.get -> string?
+ Broadside.PdfEncryptedPayload.Dictionary.get -> Broadside.Objects.CosDictionary?
+ Broadside.PdfEncryptedPayload.File.get -> Broadside.PdfFileSpecification!
+ Broadside.PdfEncryptedPayload.IsCryptographicFilterAvailable.get -> bool
+ Broadside.PdfEncryptedPayload.Name.get -> string!
+ Broadside.PdfEncryptedPayload.Open() -> Broadside.PdfDocument!
+ Broadside.PdfEncryptedPayload.Open(Broadside.Security.PdfCredentials! credentials) -> Broadside.PdfDocument!
+ Broadside.PdfEngine.CreateUnencryptedWrapper(System.ReadOnlySpan<byte> payload) -> Broadside.PdfDocument!
+ Broadside.PdfEngine.CreateUnencryptedWrapper(System.ReadOnlySpan<byte> payload, Broadside.PdfUnencryptedWrapperOptions! options) -> Broadside.PdfDocument!
+ Broadside.PdfEngine.OpenAsync(System.IO.Stream! stream, Broadside.Security.PdfCredentials! credentials, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfEngine.OpenAsync(System.IO.Stream! stream, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfEngine.OpenAsync(System.Net.Http.HttpClient! httpClient, System.Uri! uri, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfEngine.OpenAsync(System.ReadOnlyMemory<byte> bytes, Broadside.Security.PdfCredentials! credentials, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfEngine.OpenAsync(System.ReadOnlyMemory<byte> bytes, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfEngine.OpenAsync(string! path, Broadside.Security.PdfCredentials! credentials, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfEngine.OpenAsync(string! path, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<Broadside.PdfDocument!>!
+ Broadside.PdfFileSpecification.AssociatedFiles.get -> System.Collections.Generic.IReadOnlyList<Broadside.PdfFileSpecification!>!
+ Broadside.PdfOptions.MaxDecodedLength.get -> long
+ Broadside.PdfOptions.MaxDecodedLength.set -> void
+ Broadside.PdfOptions.WithMaxDecodedLength(long maxLength) -> Broadside.PdfOptions!
+ Broadside.PdfUnencryptedWrapperOptions
+ Broadside.PdfUnencryptedWrapperOptions.Cover.get -> Broadside.PdfDocument?
+ Broadside.PdfUnencryptedWrapperOptions.Cover.set -> void
+ Broadside.PdfUnencryptedWrapperOptions.CryptographicFilter.get -> string?
+ Broadside.PdfUnencryptedWrapperOptions.CryptographicFilter.set -> void
+ Broadside.PdfUnencryptedWrapperOptions.CryptographicFilterVersion.get -> string?
+ Broadside.PdfUnencryptedWrapperOptions.CryptographicFilterVersion.set -> void
+ Broadside.PdfUnencryptedWrapperOptions.Description.get -> string?
+ Broadside.PdfUnencryptedWrapperOptions.Description.set -> void
+ Broadside.PdfUnencryptedWrapperOptions.ModificationDate.get -> System.DateTimeOffset?
+ Broadside.PdfUnencryptedWrapperOptions.ModificationDate.set -> void
+ Broadside.PdfUnencryptedWrapperOptions.Name.get -> string?
+ Broadside.PdfUnencryptedWrapperOptions.Name.set -> void
+ Broadside.PdfUnencryptedWrapperOptions.PdfUnencryptedWrapperOptions() -> void
+ Broadside.PdfUnencryptedWrapperOptions.WithCover(Broadside.PdfDocument? cover) -> Broadside.PdfUnencryptedWrapperOptions!
+ Broadside.PdfUnencryptedWrapperOptions.WithCryptographicFilter(string? filter) -> Broadside.PdfUnencryptedWrapperOptions!
+ Broadside.PdfUnencryptedWrapperOptions.WithCryptographicFilterVersion(string? version) -> Broadside.PdfUnencryptedWrapperOptions!
+ Broadside.PdfUnencryptedWrapperOptions.WithDescription(string? description) -> Broadside.PdfUnencryptedWrapperOptions!
+ Broadside.PdfUnencryptedWrapperOptions.WithModificationDate(System.DateTimeOffset? date) -> Broadside.PdfUnencryptedWrapperOptions!
+ Broadside.PdfUnencryptedWrapperOptions.WithName(string? name) -> Broadside.PdfUnencryptedWrapperOptions!
+ Broadside.Rendering.DisplayImage.Geometry.get -> Broadside.Images.ImageGeometry
+ Broadside.Security.SecurityHandlerContext.Report(Broadside.Diagnostics.DiagnosticCode! code, Broadside.Diagnostics.DiagnosticSeverity severity, string! message) -> void
+ const Broadside.PdfOptions.DefaultMaxDecodedLength = 1073741824 -> long
+ override Broadside.Diagnostics.DiagnosticCode.Equals(object? obj) -> bool
+ override Broadside.Diagnostics.DiagnosticCode.GetHashCode() -> int
+ override Broadside.Diagnostics.DiagnosticCode.ToString() -> string!
+ override Broadside.PdfEncryptedPayload.ToString() -> string!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionCycle.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionEntryInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionNextInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionOutOfScope.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionTargetCycle.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.ActionTreeTooDeep.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.AdditionalActionsInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.OpenActionInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.ActionDiagnostics.UriInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationDuplicate.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationEntryInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationFlagsInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationNotIndirect.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationPageMismatch.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationRectInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationRequiredEntryMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationSharedAcrossPages.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationSubtypeMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationSubtypeNotName.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationTypeInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotationValueInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotsInherited.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AnnotsInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceBBoxMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceEntryInvalid.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceNotForm.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceNotRendered.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceResourcesMissing.get -> Broadside.Diagnostics.DiagnosticCode!
+ static Broadside.Diagnostics.AnnotationDiagnostics.AppearanceStateMissing.get -> Broadside.Diagnostics.DiagnosticCode!
# 574 more in the full diff
```

</details>

## 0.1.0-preview.6 (2026-11-13)

Changes since [`v0.1.0-preview.5`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.5). Full diff: [`v0.1.0-preview.5...v0.1.0-preview.6`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.5...v0.1.0-preview.6).

### Features

- **android:** decode JPEG images with BitmapFactory behind the platform image decoder seam ([#376](https://github.com/michaelstonis/Broadside/issues/376)) ([#481](https://github.com/michaelstonis/Broadside/issues/481))
- **coregraphics:** decode JPEG images with ImageIO behind the platform decoder seam ([#375](https://github.com/michaelstonis/Broadside/issues/375)) ([#483](https://github.com/michaelstonis/Broadside/issues/483))
- **direct2d:** decode JPEG images with WIC ([#377](https://github.com/michaelstonis/Broadside/issues/377)) ([#480](https://github.com/michaelstonis/Broadside/issues/480))
- **samples:** representative sample documents, part 1 ([#363](https://github.com/michaelstonis/Broadside/issues/363))
- **samples:** representative sample documents, part 2 ([#363](https://github.com/michaelstonis/Broadside/issues/363))
- **samples:** wire sample documents into demos, benchmarks and browser tests ([#363](https://github.com/michaelstonis/Broadside/issues/363))
- **samples:** coverage matrix, encrypted and signed sample documents ([#451](https://github.com/michaelstonis/Broadside/issues/451)) ([#455](https://github.com/michaelstonis/Broadside/issues/455))
- **samples:** forms, XFA and annotation sample documents ([#451](https://github.com/michaelstonis/Broadside/issues/451)) ([#468](https://github.com/michaelstonis/Broadside/issues/468))
- **samples:** international text sample documents ([#451](https://github.com/michaelstonis/Broadside/issues/451)) ([#463](https://github.com/michaelstonis/Broadside/issues/463))
- **samples:** legacy, scanned and color sample documents ([#451](https://github.com/michaelstonis/Broadside/issues/451)) ([#464](https://github.com/michaelstonis/Broadside/issues/464))
- **samples:** structure, archival, scale and damaged sample documents ([#451](https://github.com/michaelstonis/Broadside/issues/451)) ([#465](https://github.com/michaelstonis/Broadside/issues/465))
- **skia:** decode JPEG images with SkiaSharp's SKCodec, scaled and bit-identical ([#374](https://github.com/michaelstonis/Broadside/issues/374)) ([#485](https://github.com/michaelstonis/Broadside/issues/485))

### Fixes

- **blazor:** give PdfViewer an intrinsic height without host CSS ([#393](https://github.com/michaelstonis/Broadside/issues/393)) ([#453](https://github.com/michaelstonis/Broadside/issues/453))
- **cos:** number new objects of a file that holds object 2147483647 ([#387](https://github.com/michaelstonis/Broadside/issues/387)) ([#457](https://github.com/michaelstonis/Broadside/issues/457))
- **filters:** keep a reduced JPX decode within the header's MaxReduction ([#424](https://github.com/michaelstonis/Broadside/issues/424)) ([#452](https://github.com/michaelstonis/Broadside/issues/452))
- **filters:** share the default filter registry across engines ([#499](https://github.com/michaelstonis/Broadside/issues/499))
- **images:** share one platform decode across concurrent prefetches whatever the decoder does ([#484](https://github.com/michaelstonis/Broadside/issues/484)) ([#489](https://github.com/michaelstonis/Broadside/issues/489))
- **rendering:** paint an image unmasked on every backend when its soft mask fails to decode ([#515](https://github.com/michaelstonis/Broadside/issues/515)) ([#516](https://github.com/michaelstonis/Broadside/issues/516))
- **security:** load objects the encryption dictionary reaches again once decryption is installed ([#398](https://github.com/michaelstonis/Broadside/issues/398)) ([#458](https://github.com/michaelstonis/Broadside/issues/458))
- **security:** read an indirect KDFSalt as stored ([#478](https://github.com/michaelstonis/Broadside/issues/478)) ([#486](https://github.com/michaelstonis/Broadside/issues/486))
- **viewer:** resolve a remote file's named destinations off the UI thread ([#420](https://github.com/michaelstonis/Broadside/issues/420)) ([#450](https://github.com/michaelstonis/Broadside/issues/450))
- **webgl:** fall back to a document canvas when OffscreenCanvas has no WebGL 2 ([#444](https://github.com/michaelstonis/Broadside/issues/444))
- **writing:** never repeat a source trailer's section keys ([#445](https://github.com/michaelstonis/Broadside/issues/445)) ([#454](https://github.com/michaelstonis/Broadside/issues/454))
- **writing:** always write a cross-reference stream as /Type /XRef ([#466](https://github.com/michaelstonis/Broadside/issues/466)) ([#467](https://github.com/michaelstonis/Broadside/issues/467))

### Performance

- **colors:** transfer 8-bit colors run by run while they are in cache ([#434](https://github.com/michaelstonis/Broadside/issues/434)) ([#461](https://github.com/michaelstonis/Broadside/issues/461))
- **colors:** vectorize the CMYK characterization and copy ICCBased samples with a device alternate ([#476](https://github.com/michaelstonis/Broadside/issues/476)) ([#494](https://github.com/michaelstonis/Broadside/issues/494))
- **filters:** vectorize the 8 x 8 islow inverse DCT ([#474](https://github.com/michaelstonis/Broadside/issues/474)) ([#495](https://github.com/michaelstonis/Broadside/issues/495))
- **filters:** vectorize the JPEG 2000 wavelet and component transforms ([#477](https://github.com/michaelstonis/Broadside/issues/477)) ([#501](https://github.com/michaelstonis/Broadside/issues/501))
- **images:** vectorize YCbCr/YCCK to RGB/CMYK rows with Vector128 ([#471](https://github.com/michaelstonis/Broadside/issues/471)) ([#490](https://github.com/michaelstonis/Broadside/issues/490))
- **images:** decode soft masks at the resolution they are drawn ([#513](https://github.com/michaelstonis/Broadside/issues/513)) ([#514](https://github.com/michaelstonis/Broadside/issues/514))
- **jpx:** tier-1 decoding at 41 ns per sample ([#255](https://github.com/michaelstonis/Broadside/issues/255)) ([#502](https://github.com/michaelstonis/Broadside/issues/502))
- **jpx:** fuse and vectorize the 9/7 rounding with the DC level shift ([#503](https://github.com/michaelstonis/Broadside/issues/503)) ([#504](https://github.com/michaelstonis/Broadside/issues/504))
- **jpx:** decode code-blocks in parallel on native builds ([#506](https://github.com/michaelstonis/Broadside/issues/506))
- **jpx:** decode JPX images without a ColorSpace at the resolution they are drawn ([#508](https://github.com/michaelstonis/Broadside/issues/508))
- **rendering:** vectorize the group source-over and partial-coverage fill rows ([#473](https://github.com/michaelstonis/Broadside/issues/473)) ([#492](https://github.com/michaelstonis/Broadside/issues/492))
- **rendering:** vectorize the box filter's channel accumulation ([#475](https://github.com/michaelstonis/Broadside/issues/475)) ([#493](https://github.com/michaelstonis/Broadside/issues/493))
- **rendering:** vectorize BGRA packing, premultiplication and gray expansion ([#472](https://github.com/michaelstonis/Broadside/issues/472)) ([#491](https://github.com/michaelstonis/Broadside/issues/491))
- **rendering:** keep box-filter footprints across rows and compose JPX rows directly ([#509](https://github.com/michaelstonis/Broadside/issues/509)) ([#510](https://github.com/michaelstonis/Broadside/issues/510))
- **rendering:** average a run of box-filter footprints per call ([#511](https://github.com/michaelstonis/Broadside/issues/511)) ([#512](https://github.com/michaelstonis/Broadside/issues/512))
- **rendering:** paint enlarged images a run at a time and composite box-filtered runs together ([#517](https://github.com/michaelstonis/Broadside/issues/517)) ([#518](https://github.com/michaelstonis/Broadside/issues/518))
- **skia:** decode images synchronously now that the core shares a synchronous decode ([#496](https://github.com/michaelstonis/Broadside/issues/496)) ([#497](https://github.com/michaelstonis/Broadside/issues/497))

### Documentation

- **benchmarks:** add the browser AOT column to the sample documents baseline ([#363](https://github.com/michaelstonis/Broadside/issues/363)) ([#487](https://github.com/michaelstonis/Broadside/issues/487))
- **research:** SIMD opportunities and per-target acceleration ([#469](https://github.com/michaelstonis/Broadside/issues/469))

### Tests

- **perf:** add SIMD kernel test and benchmark infrastructure ([#470](https://github.com/michaelstonis/Broadside/issues/470)) ([#488](https://github.com/michaelstonis/Broadside/issues/488))
- **webgl:** switch the view panel test to a document the GPU draws whole ([#456](https://github.com/michaelstonis/Broadside/issues/456))

### Build and CI

- retry the poppler-utils install and skip its checks when Ubuntu's archive is unreachable ([#500](https://github.com/michaelstonis/Broadside/issues/500))
- **blazor-wasm:** pin the browser job to ubuntu-24.04 ([#459](https://github.com/michaelstonis/Broadside/issues/459)) ([#460](https://github.com/michaelstonis/Broadside/issues/460))

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.5...v0.1.0-preview.6)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 10 | 0 |
| `Broadside.Rendering.Android` | 12 | 0 |
| `Broadside.Rendering.CoreGraphics` | 9 | 0 |
| `Broadside.Rendering.Direct2D` | 13 | 0 |
| `Broadside.Rendering.Skia` | 10 | 0 |

<details><summary><code>Broadside</code>: 10 added, 0 removed</summary>

```diff
+ Broadside.Filters.ImageHeader.IccProfile.get -> System.ReadOnlyMemory<byte>
+ Broadside.Filters.ImageHeader.IccProfile.init -> void
+ Broadside.Images.PlatformImageRequest.ChromaHorizontalSubsampling.get -> int
+ Broadside.Images.PlatformImageRequest.ChromaHorizontalSubsampling.init -> void
+ Broadside.Images.PlatformImageRequest.ChromaVerticalSubsampling.get -> int
+ Broadside.Images.PlatformImageRequest.ChromaVerticalSubsampling.init -> void
+ Broadside.Images.YCbCrConversion
+ static Broadside.Images.ImageRows.PackBgra(System.ReadOnlySpan<byte> rgb, System.ReadOnlySpan<byte> opacity, int width, System.Span<byte> pixels) -> void
+ static Broadside.Images.ImageRows.PackRgba(System.ReadOnlySpan<byte> rgb, System.ReadOnlySpan<byte> opacity, int width, System.Span<byte> pixels) -> void
+ static Broadside.Images.YCbCrConversion.ToRgb(System.ReadOnlySpan<byte> y, System.ReadOnlySpan<byte> cb, System.ReadOnlySpan<byte> cr, System.Span<byte> rgb) -> void
```

</details>

<details><summary><code>Broadside.Rendering.Android</code>: 12 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Android.AndroidCanvasBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Rendering.Android.AndroidImageDecoder
+ Broadside.Rendering.Android.AndroidImageDecoder.AndroidImageDecoder() -> void
+ Broadside.Rendering.Android.AndroidImageDecoder.CanDecode(in Broadside.Images.PlatformImageRequest request) -> bool
+ Broadside.Rendering.Android.AndroidImageDecoder.DecodeAsync(System.ReadOnlyMemory<byte> encoded, Broadside.Images.PlatformImageRequest request, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask<Broadside.Images.DecodedImage?>
+ Broadside.Rendering.Android.AndroidImageDecoder.Features.get -> Broadside.Images.PlatformImageFeatures
+ Broadside.Rendering.Android.AndroidImageDecoder.Fidelity.get -> Broadside.Images.PlatformImageFidelity
+ Broadside.Rendering.Android.AndroidImageDecoder.Name.get -> string!
+ Broadside.Rendering.Android.AndroidImageDecoderExtensions
+ const Broadside.Rendering.Android.AndroidImageDecoder.DecoderName = "android" -> string!
+ static Broadside.Rendering.Android.AndroidImageDecoder.Shared.get -> Broadside.Rendering.Android.AndroidImageDecoder!
+ static Broadside.Rendering.Android.AndroidImageDecoderExtensions.UseAndroidImageDecoder(this Broadside.PdfOptions! options) -> Broadside.PdfOptions!
```

</details>

<details><summary><code>Broadside.Rendering.CoreGraphics</code>: 9 added, 0 removed</summary>

```diff
+ Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Rendering.CoreGraphics.ImageIODecoder
+ Broadside.Rendering.CoreGraphics.ImageIODecoder.CanDecode(in Broadside.Images.PlatformImageRequest request) -> bool
+ Broadside.Rendering.CoreGraphics.ImageIODecoder.DecodeAsync(System.ReadOnlyMemory<byte> encoded, Broadside.Images.PlatformImageRequest request, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask<Broadside.Images.DecodedImage?>
+ Broadside.Rendering.CoreGraphics.ImageIODecoder.Features.get -> Broadside.Images.PlatformImageFeatures
+ Broadside.Rendering.CoreGraphics.ImageIODecoder.Fidelity.get -> Broadside.Images.PlatformImageFidelity
+ Broadside.Rendering.CoreGraphics.ImageIODecoder.Name.get -> string!
+ const Broadside.Rendering.CoreGraphics.ImageIODecoder.DecoderName = "imageio" -> string!
+ static Broadside.Rendering.CoreGraphics.ImageIODecoder.Shared.get -> Broadside.Rendering.CoreGraphics.ImageIODecoder!
```

</details>

<details><summary><code>Broadside.Rendering.Direct2D</code>: 13 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Direct2D.Direct2DRenderer.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Rendering.Direct2D.WicImageDecoder
+ Broadside.Rendering.Direct2D.WicImageDecoder.CanDecode(in Broadside.Images.PlatformImageRequest request) -> bool
+ Broadside.Rendering.Direct2D.WicImageDecoder.DecodeAsync(System.ReadOnlyMemory<byte> encoded, Broadside.Images.PlatformImageRequest request, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask<Broadside.Images.DecodedImage?>
+ Broadside.Rendering.Direct2D.WicImageDecoder.Features.get -> Broadside.Images.PlatformImageFeatures
+ Broadside.Rendering.Direct2D.WicImageDecoder.Fidelity.get -> Broadside.Images.PlatformImageFidelity
+ Broadside.Rendering.Direct2D.WicImageDecoder.Name.get -> string!
+ Broadside.Rendering.Direct2D.WicImageDecoder.WicImageDecoder() -> void
+ Broadside.Rendering.Direct2D.WicImageDecoderExtensions
+ const Broadside.Rendering.Direct2D.WicImageDecoder.DecoderName = "wic" -> string!
+ static Broadside.Rendering.Direct2D.WicImageDecoder.IsSupported.get -> bool
+ static Broadside.Rendering.Direct2D.WicImageDecoder.Shared.get -> Broadside.Rendering.Direct2D.WicImageDecoder!
+ static Broadside.Rendering.Direct2D.WicImageDecoderExtensions.UseWicImageDecoder(this Broadside.PdfOptions! options) -> Broadside.PdfOptions!
```

</details>

<details><summary><code>Broadside.Rendering.Skia</code>: 10 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Skia.SkiaImageDecoder
+ Broadside.Rendering.Skia.SkiaImageDecoder.CanDecode(in Broadside.Images.PlatformImageRequest request) -> bool
+ Broadside.Rendering.Skia.SkiaImageDecoder.DecodeAsync(System.ReadOnlyMemory<byte> encoded, Broadside.Images.PlatformImageRequest request, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask<Broadside.Images.DecodedImage?>
+ Broadside.Rendering.Skia.SkiaImageDecoder.Features.get -> Broadside.Images.PlatformImageFeatures
+ Broadside.Rendering.Skia.SkiaImageDecoder.Fidelity.get -> Broadside.Images.PlatformImageFidelity
+ Broadside.Rendering.Skia.SkiaImageDecoder.Name.get -> string!
+ Broadside.Rendering.Skia.SkiaImageDecoderExtensions
+ const Broadside.Rendering.Skia.SkiaImageDecoder.DecoderName = "skia" -> string!
+ static Broadside.Rendering.Skia.SkiaImageDecoder.Shared.get -> Broadside.Rendering.Skia.SkiaImageDecoder!
+ static Broadside.Rendering.Skia.SkiaImageDecoderExtensions.UseSkiaImageDecoder(this Broadside.PdfOptions! options) -> Broadside.PdfOptions!
```

</details>

## 0.1.0-preview.5 (2026-10-28)

Changes since [`v0.1.0-preview.4`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.4). Full diff: [`v0.1.0-preview.4...v0.1.0-preview.5`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.4...v0.1.0-preview.5).

### Features

- **android:** decode images at the resolution they are drawn ([#428](https://github.com/michaelstonis/Broadside/issues/428) part 4) ([#440](https://github.com/michaelstonis/Broadside/issues/440))
- **coregraphics:** decode images at the resolution they are drawn ([#428](https://github.com/michaelstonis/Broadside/issues/428)) ([#439](https://github.com/michaelstonis/Broadside/issues/439))
- **direct2d:** decode images at the resolution they are drawn ([#428](https://github.com/michaelstonis/Broadside/issues/428) part 5) ([#438](https://github.com/michaelstonis/Broadside/issues/438))

### Fixes

- **webgl:** fall back to a document canvas when OffscreenCanvas has no WebGL 2

### Performance

- **viewer:** pooled tile backends share converted images; bounded resampling scratch ([#432](https://github.com/michaelstonis/Broadside/issues/432))

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.4...v0.1.0-preview.5)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside.Rendering` | 2 | 0 |
| `Broadside.Rendering.Android` | 4 | 0 |
| `Broadside.Rendering.CoreGraphics` | 4 | 0 |
| `Broadside.Rendering.Direct2D` | 4 | 0 |
| `Broadside.Rendering.Skia` | 2 | 0 |

<details><summary><code>Broadside.Rendering</code>: 2 added, 0 removed</summary>

```diff
+ Broadside.Rendering.SoftwareRasterizer.ShareConvertedImages.get -> bool
+ Broadside.Rendering.SoftwareRasterizer.ShareConvertedImages.set -> void
```

</details>

<details><summary><code>Broadside.Rendering.Android</code>: 4 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Android.AndroidCanvasBackend.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.Android.AndroidCanvasBackend.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.Android.AndroidCanvasBackend.ScaledImageDecode.get -> bool
+ Broadside.Rendering.Android.AndroidCanvasBackend.ScaledImageDecode.set -> void
```

</details>

<details><summary><code>Broadside.Rendering.CoreGraphics</code>: 4 added, 0 removed</summary>

```diff
+ Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ScaledImageDecode.get -> bool
+ Broadside.Rendering.CoreGraphics.CoreGraphicsRenderer.ScaledImageDecode.set -> void
```

</details>

<details><summary><code>Broadside.Rendering.Direct2D</code>: 4 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Direct2D.Direct2DRenderer.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.Direct2D.Direct2DRenderer.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.Direct2D.Direct2DRenderer.ScaledImageDecode.get -> bool
+ Broadside.Rendering.Direct2D.Direct2DRenderer.ScaledImageDecode.set -> void
```

</details>

<details><summary><code>Broadside.Rendering.Skia</code>: 2 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Skia.SkiaBackend.ShareConvertedImages.get -> bool
+ Broadside.Rendering.Skia.SkiaBackend.ShareConvertedImages.set -> void
```

</details>

## 0.1.0-preview.4 (2026-10-26)

Changes since [`v0.1.0-preview.3`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.3). Full diff: [`v0.1.0-preview.3...v0.1.0-preview.4`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.3...v0.1.0-preview.4).

### Features

- **images:** platform image decoder seam with an asynchronous prefetch ([#372](https://github.com/michaelstonis/Broadside/issues/372))
- **skia:** decode images at the resolution they are drawn in the Skia backend and the MAUI viewer ([#428](https://github.com/michaelstonis/Broadside/issues/428))
- **viewer-blazor:** decode JPEG images with the browser's own decoder ([#373](https://github.com/michaelstonis/Broadside/issues/373))
- **webgl:** upload images at the resolution they are drawn; the render worker follows the page's decode options ([#428](https://github.com/michaelstonis/Broadside/issues/428))

### Fixes

- **document:** hinted remote files find pages without walking the page tree ([#417](https://github.com/michaelstonis/Broadside/issues/417))
- **skia:** a finer converted image serves a coarser request, so zooming out converts nothing again ([#428](https://github.com/michaelstonis/Broadside/issues/428))
- **viewer:** a resize keeps a running page jump going ([#416](https://github.com/michaelstonis/Broadside/issues/416))
- **viewer:** a tile waiting for its images holds no backend ([#372](https://github.com/michaelstonis/Broadside/issues/372))
- **viewer-blazor:** probe DCT-scaled decodes; find the script next to the worker's ([#373](https://github.com/michaelstonis/Broadside/issues/373))
- **viewer-blazor:** calibrate ImageDecoder's subsampled chroma at start-up ([#373](https://github.com/michaelstonis/Broadside/issues/373))

### Performance

- **viewer:** keep the tile job at its size; a resumed tile takes its list again ([#372](https://github.com/michaelstonis/Broadside/issues/372))

### Documentation

- host the Blazor demo at /demo/ on the docs site ([#426](https://github.com/michaelstonis/Broadside/issues/426)) ([#430](https://github.com/michaelstonis/Broadside/issues/430))
- **benchmarks:** Firefox's measured fidelity for the browser image decoder ([#373](https://github.com/michaelstonis/Broadside/issues/373))
- **benchmarks:** MAUI tile time and memory with scaled image decode on the Skia backend ([#428](https://github.com/michaelstonis/Broadside/issues/428))
- **benchmarks:** link the duplicate-conversion follow-up ([#432](https://github.com/michaelstonis/Broadside/issues/432))
- **ci:** give the measured demo publish times for the docs job ([#426](https://github.com/michaelstonis/Broadside/issues/426))

### Tests

- **viewer:** wait for the resumed tiles until idle, not a fixed number of yields ([#372](https://github.com/michaelstonis/Broadside/issues/372))
- **viewer-maui:** keep the resize test on TraceMonkey from the corpus

### Build and CI

- **blazor:** keep PR browser jobs off WebKit from another job's cache ([#421](https://github.com/michaelstonis/Broadside/issues/421))
- **docs:** host the Blazor demo at /demo/ with the docs ([#426](https://github.com/michaelstonis/Broadside/issues/426))

### Chores

- **sample:** make the photo bench report failures and zoom out where a phone reduces the cover ([#428](https://github.com/michaelstonis/Broadside/issues/428))
- **sample:** one photo-bench measurement per launch, at a chosen view width and k ([#428](https://github.com/michaelstonis/Broadside/issues/428))
- **samples:** stop packaging tracemonkey.pdf; load it from pdf.js's copy

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.3...v0.1.0-preview.4)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 56 | 0 |
| `Broadside.Rendering` | 1 | 0 |
| `Broadside.Rendering.Skia` | 4 | 0 |
| `Broadside.Rendering.WebGL` | 5 | 0 |
| `Broadside.Viewer` | 2 | 0 |
| `Broadside.Viewer.Blazor` | 29 | 0 |
| `Broadside.Viewer.Maui` | 2 | 0 |

<details><summary><code>Broadside</code>: 56 added, 0 removed</summary>

```diff
+ Broadside.Images.IPlatformImageDecoder
+ Broadside.Images.IPlatformImageDecoder.CanDecode(in Broadside.Images.PlatformImageRequest request) -> bool
+ Broadside.Images.IPlatformImageDecoder.DecodeAsync(System.ReadOnlyMemory<byte> encoded, Broadside.Images.PlatformImageRequest request, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask<Broadside.Images.DecodedImage?>
+ Broadside.Images.IPlatformImageDecoder.Features.get -> Broadside.Images.PlatformImageFeatures
+ Broadside.Images.IPlatformImageDecoder.Fidelity.get -> Broadside.Images.PlatformImageFidelity
+ Broadside.Images.IPlatformImageDecoder.Name.get -> string!
+ Broadside.Images.PlatformImageFeatures
+ Broadside.Images.PlatformImageFeatures.AppliesExifOrientation = 2 -> Broadside.Images.PlatformImageFeatures
+ Broadside.Images.PlatformImageFeatures.ArithmeticCoding = 1 -> Broadside.Images.PlatformImageFeatures
+ Broadside.Images.PlatformImageFeatures.ConvertsEmbeddedProfiles = 4 -> Broadside.Images.PlatformImageFeatures
+ Broadside.Images.PlatformImageFeatures.None = 0 -> Broadside.Images.PlatformImageFeatures
+ Broadside.Images.PlatformImageFidelity
+ Broadside.Images.PlatformImageFidelity.Exact = 0 -> Broadside.Images.PlatformImageFidelity
+ Broadside.Images.PlatformImageFidelity.Tolerance = 1 -> Broadside.Images.PlatformImageFidelity
+ Broadside.Images.PlatformImageRequest
+ Broadside.Images.PlatformImageRequest.ArithmeticCoding.get -> bool
+ Broadside.Images.PlatformImageRequest.ArithmeticCoding.init -> void
+ Broadside.Images.PlatformImageRequest.BitsPerComponent.get -> int
+ Broadside.Images.PlatformImageRequest.BitsPerComponent.init -> void
+ Broadside.Images.PlatformImageRequest.ChromaSubsampled.get -> bool
+ Broadside.Images.PlatformImageRequest.ChromaSubsampled.init -> void
+ Broadside.Images.PlatformImageRequest.ColorTransform.get -> bool
+ Broadside.Images.PlatformImageRequest.ColorTransform.init -> void
+ Broadside.Images.PlatformImageRequest.Components.get -> int
+ Broadside.Images.PlatformImageRequest.Components.init -> void
+ Broadside.Images.PlatformImageRequest.CreateImage(int reduction) -> Broadside.Images.DecodedImageBuilder!
+ Broadside.Images.PlatformImageRequest.Filter.get -> Broadside.Objects.CosName!
+ Broadside.Images.PlatformImageRequest.Filter.init -> void
+ Broadside.Images.PlatformImageRequest.HasExif.get -> bool
+ Broadside.Images.PlatformImageRequest.HasExif.init -> void
+ Broadside.Images.PlatformImageRequest.HasIccProfile.get -> bool
+ Broadside.Images.PlatformImageRequest.HasIccProfile.init -> void
+ Broadside.Images.PlatformImageRequest.Height.get -> int
+ Broadside.Images.PlatformImageRequest.Height.init -> void
+ Broadside.Images.PlatformImageRequest.PlatformImageRequest() -> void
+ Broadside.Images.PlatformImageRequest.Progressive.get -> bool
+ Broadside.Images.PlatformImageRequest.Progressive.init -> void
+ Broadside.Images.PlatformImageRequest.ReducedHeight.get -> int
+ Broadside.Images.PlatformImageRequest.ReducedWidth.get -> int
+ Broadside.Images.PlatformImageRequest.Reduction.get -> int
+ Broadside.Images.PlatformImageRequest.Reduction.init -> void
+ Broadside.Images.PlatformImageRequest.Width.get -> int
+ Broadside.Images.PlatformImageRequest.Width.init -> void
+ Broadside.PdfDocument.ReadAsync<T>(System.Func<Broadside.PdfDocument!, T>! read, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) -> System.Threading.Tasks.Task<T>!
+ Broadside.PdfDocument.UsesPlatformImageDecoder(string! name) -> bool
+ Broadside.PdfOptions.PlatformImageDecoding.get -> bool
+ Broadside.PdfOptions.PlatformImageDecoding.set -> void
+ Broadside.PdfOptions.UseManagedImageDecoding() -> Broadside.PdfOptions!
+ Broadside.PdfOptions.UsePlatformImageDecoder(Broadside.Images.IPlatformImageDecoder! decoder) -> Broadside.PdfOptions!
+ Broadside.PdfOptions.VerifyPlatformImageDecoder.get -> bool
+ Broadside.PdfOptions.VerifyPlatformImageDecoder.set -> void
+ Broadside.PdfOptions.WithPlatformImageDecoder(string! name, bool enabled) -> Broadside.PdfOptions!
+ Broadside.PdfOptions.WithPlatformImageDecoding(bool enabled) -> Broadside.PdfOptions!
+ Broadside.PdfOptions.WithPlatformImageVerification(bool verify) -> Broadside.PdfOptions!
+ Broadside.Rendering.DisplayImage.TryGetPlatformData(Broadside.Images.PlatformImageFeatures features, out Broadside.Images.PlatformImageRequest request, out System.ReadOnlyMemory<byte> data) -> bool
+ Broadside.Rendering.DisplayList.PrefetchImagesAsync(in Broadside.Graphics.Matrix deviceTransform, Broadside.PdfRectangle? region, double samplesPerPixel, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
```

</details>

<details><summary><code>Broadside.Rendering</code>: 1 added, 0 removed</summary>

```diff
+ Broadside.Rendering.SoftwareRasterizer.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
```

</details>

<details><summary><code>Broadside.Rendering.Skia</code>: 4 added, 0 removed</summary>

```diff
+ Broadside.Rendering.Skia.SkiaBackend.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.Skia.SkiaBackend.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.Skia.SkiaBackend.ScaledImageDecode.get -> bool
+ Broadside.Rendering.Skia.SkiaBackend.ScaledImageDecode.set -> void
```

</details>

<details><summary><code>Broadside.Rendering.WebGL</code>: 5 added, 0 removed</summary>

```diff
+ Broadside.Rendering.WebGL.WebGLRenderer.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.WebGL.WebGLRenderer.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.WebGL.WebGLRenderer.ScaledImageDecode.get -> bool
+ Broadside.Rendering.WebGL.WebGLRenderer.ScaledImageDecode.set -> void
+ static Broadside.Rendering.WebGL.WebGLRenderer.PrefetchImageBitmapsAsync(Broadside.Rendering.DisplayList! list, Broadside.Graphics.Matrix deviceTransform, Broadside.PdfRectangle? region, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.Task!
```

</details>

<details><summary><code>Broadside.Viewer</code>: 2 added, 0 removed</summary>

```diff
+ Broadside.Viewer.ITileBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Viewer.SoftwareTileBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
```

</details>

<details><summary><code>Broadside.Viewer.Blazor</code>: 29 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Blazor.BrowserImageDecoder
+ Broadside.Viewer.Blazor.BrowserImageDecoder.BrowserImageDecoder(Broadside.Viewer.Blazor.BrowserImageDecoderOptions? options = null) -> void
+ Broadside.Viewer.Blazor.BrowserImageDecoder.CanDecode(in Broadside.Images.PlatformImageRequest request) -> bool
+ Broadside.Viewer.Blazor.BrowserImageDecoder.DecodeAsync(System.ReadOnlyMemory<byte> encoded, Broadside.Images.PlatformImageRequest request, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask<Broadside.Images.DecodedImage?>
+ Broadside.Viewer.Blazor.BrowserImageDecoder.Description.get -> string!
+ Broadside.Viewer.Blazor.BrowserImageDecoder.Features.get -> Broadside.Images.PlatformImageFeatures
+ Broadside.Viewer.Blazor.BrowserImageDecoder.Fidelity.get -> Broadside.Images.PlatformImageFidelity
+ Broadside.Viewer.Blazor.BrowserImageDecoder.IsAvailable.get -> bool
+ Broadside.Viewer.Blazor.BrowserImageDecoder.Name.get -> string!
+ Broadside.Viewer.Blazor.BrowserImageDecoderExtensions
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.BrowserImageDecoderOptions() -> void
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.UseImageBitmapInWorker.get -> bool
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.UseImageBitmapInWorker.set -> void
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.UseImageBitmapOnPage.get -> bool
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.UseImageBitmapOnPage.set -> void
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.UseWebCodecs.get -> bool
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.UseWebCodecs.set -> void
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.WithImageBitmapInWorker(bool enabled) -> Broadside.Viewer.Blazor.BrowserImageDecoderOptions!
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.WithImageBitmapOnPage(bool enabled) -> Broadside.Viewer.Blazor.BrowserImageDecoderOptions!
+ Broadside.Viewer.Blazor.BrowserImageDecoderOptions.WithWebCodecs(bool enabled) -> Broadside.Viewer.Blazor.BrowserImageDecoderOptions!
+ Broadside.Viewer.Blazor.WebGLTileBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Viewer.Blazor.WebGLTileBackend.WebGLTileBackend(bool scaledImageDecode, double imageSamplesPerPixel) -> void
+ const Broadside.Viewer.Blazor.BrowserImageDecoder.DecoderName = "browser" -> string!
+ static Broadside.Viewer.Blazor.BrowserImageDecoder.InitializeAsync() -> System.Threading.Tasks.Task!
+ static Broadside.Viewer.Blazor.BrowserImageDecoder.Shared.get -> Broadside.Viewer.Blazor.BrowserImageDecoder!
+ static Broadside.Viewer.Blazor.BrowserImageDecoderExtensions.UseBrowserImageDecoder(this Broadside.PdfOptions! options, Broadside.Viewer.Blazor.BrowserImageDecoderOptions? decoderOptions = null) -> Broadside.PdfOptions!
+ static Broadside.Viewer.Blazor.RenderWorker.Open(System.ReadOnlySpan<byte> document, Broadside.Viewer.ViewerOptions! options) -> Broadside.Viewer.IRemoteTileRenderer?
+ static Broadside.Viewer.Blazor.RenderWorker.Open(System.Uri! address, Broadside.Viewer.ViewerOptions! options) -> Broadside.Viewer.IRemoteTileRenderer?
```

</details>

<details><summary><code>Broadside.Viewer.Maui</code>: 2 added, 0 removed</summary>

```diff
+ Broadside.Viewer.Maui.SkiaTileBackend.PrefetchImagesAsync(Broadside.Rendering.DisplayList! list, in Broadside.Graphics.Matrix deviceTransform, int width, int height, System.Threading.CancellationToken cancellationToken) -> System.Threading.Tasks.ValueTask
+ Broadside.Viewer.Maui.SkiaTileBackend.SkiaTileBackend(bool scaledImageDecode, double imageSamplesPerPixel) -> void
```

</details>

## 0.1.0-preview.3 (2026-10-25)

Changes since [`v0.1.0-preview.2`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.2). Full diff: [`v0.1.0-preview.2...v0.1.0-preview.3`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.2...v0.1.0-preview.3).

### Features

- **filters:** decode DCT images at 1/2, 1/4 and 1/8 ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **filters:** drop JPEG 2000 resolution levels for reduced decodes ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **rendering:** decode images when drawn, at the reduction the device needs ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **rendering:** reduce Flate and raw images by rows when drawn small ([#362](https://github.com/michaelstonis/Broadside/issues/362))

### Fixes

- **ci:** keep the Android emulator job alive through adb offline drops ([#344](https://github.com/michaelstonis/Broadside/issues/344))
- **document:** find a hinted page's index without the page tree ([#410](https://github.com/michaelstonis/Broadside/issues/410))

### Performance

- **filters:** read JPX reduction levels from the main header without allocating ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **images:** keep a sole image filter's data without copying it ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **rendering:** keep the reduction seam free of allocations on unscaled paths ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **rendering:** keep the display image samples and mask source at their size ([#362](https://github.com/michaelstonis/Broadside/issues/362))
- **rendering:** keep image reduction state and the image source at their earlier size ([#362](https://github.com/michaelstonis/Broadside/issues/362))

### Chores

- **bench:** record the gate baseline for [#362](https://github.com/michaelstonis/Broadside/issues/362) part 1
- **bench:** record the gate baseline for [#362](https://github.com/michaelstonis/Broadside/issues/362) part 2
- **bench:** record the gate baseline for [#362](https://github.com/michaelstonis/Broadside/issues/362) part 3
- **bench:** record the gate baseline for [#362](https://github.com/michaelstonis/Broadside/issues/362) part 4

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.2...v0.1.0-preview.3)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside` | 31 | 0 |
| `Broadside.Rendering` | 11 | 0 |
| `Broadside.Viewer` | 7 | 0 |

<details><summary><code>Broadside</code>: 31 added, 0 removed</summary>

```diff
+ Broadside.Filters.ImageFilterContext.Reduction.get -> int
+ Broadside.Filters.ImageFilterContext.Reduction.init -> void
+ Broadside.Filters.ImageHeader.MaxReduction.get -> int
+ Broadside.Filters.ImageHeader.MaxReduction.init -> void
+ Broadside.Images.DecodedImage.Reduction.get -> int
+ Broadside.Images.DecodedImageBuilder.Reduction.get -> int
+ Broadside.Images.DecodedImageBuilder.Reduction.set -> void
+ Broadside.Rendering.DisplayImage.DecodeMapFor(Broadside.Rendering.DisplayImageSamples samples) -> Broadside.Images.ImageDecodeMap!
+ Broadside.Rendering.DisplayImage.GetReduction(in Broadside.Graphics.Matrix transform, double samplesPerPixel, Broadside.Graphics.PdfColorConverter? converter) -> int
+ Broadside.Rendering.DisplayImage.GetSamplesAt(int reduction) -> Broadside.Rendering.DisplayImageSamples?
+ Broadside.Rendering.DisplayImage.GetSamplesAt(int reduction, System.Threading.CancellationToken cancellationToken) -> Broadside.Rendering.DisplayImageSamples?
+ Broadside.Rendering.DisplayImage.MaxReduction.get -> int
+ Broadside.Rendering.DisplayImageMask.GetReduction(in Broadside.Graphics.Matrix transform, double samplesPerPixel) -> int
+ Broadside.Rendering.DisplayImageSamples
+ Broadside.Rendering.DisplayImageSamples.BitsPerComponent.get -> int
+ Broadside.Rendering.DisplayImageSamples.Components.get -> int
+ Broadside.Rendering.DisplayImageSamples.DisplayImageSamples() -> void
+ Broadside.Rendering.DisplayImageSamples.Equals(Broadside.Rendering.DisplayImageSamples other) -> bool
+ Broadside.Rendering.DisplayImageSamples.GetRow(int y) -> System.ReadOnlySpan<byte>
+ Broadside.Rendering.DisplayImageSamples.Height.get -> int
+ Broadside.Rendering.DisplayImageSamples.Reduction.get -> int
+ Broadside.Rendering.DisplayImageSamples.Samples.get -> System.ReadOnlySpan<byte>
+ Broadside.Rendering.DisplayImageSamples.SourceHeight.get -> int
+ Broadside.Rendering.DisplayImageSamples.SourceWidth.get -> int
+ Broadside.Rendering.DisplayImageSamples.StorageBits.get -> int
+ Broadside.Rendering.DisplayImageSamples.Stride.get -> int
+ Broadside.Rendering.DisplayImageSamples.Width.get -> int
+ override Broadside.Rendering.DisplayImageSamples.Equals(object? obj) -> bool
+ override Broadside.Rendering.DisplayImageSamples.GetHashCode() -> int
+ static Broadside.Rendering.DisplayImageSamples.operator !=(Broadside.Rendering.DisplayImageSamples left, Broadside.Rendering.DisplayImageSamples right) -> bool
+ static Broadside.Rendering.DisplayImageSamples.operator ==(Broadside.Rendering.DisplayImageSamples left, Broadside.Rendering.DisplayImageSamples right) -> bool
```

</details>

<details><summary><code>Broadside.Rendering</code>: 11 added, 0 removed</summary>

```diff
+ Broadside.Rendering.RenderOptions.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.RenderOptions.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.RenderOptions.ScaledImageDecode.get -> bool
+ Broadside.Rendering.RenderOptions.ScaledImageDecode.set -> void
+ Broadside.Rendering.RenderOptions.WithImageSamplesPerPixel(double samplesPerPixel) -> Broadside.Rendering.RenderOptions!
+ Broadside.Rendering.RenderOptions.WithScaledImageDecode(bool scaledImageDecode) -> Broadside.Rendering.RenderOptions!
+ Broadside.Rendering.SoftwareRasterizer.ImageSamplesPerPixel.get -> double
+ Broadside.Rendering.SoftwareRasterizer.ImageSamplesPerPixel.set -> void
+ Broadside.Rendering.SoftwareRasterizer.ScaledImageDecode.get -> bool
+ Broadside.Rendering.SoftwareRasterizer.ScaledImageDecode.set -> void
+ const Broadside.Rendering.RenderOptions.DefaultImageSamplesPerPixel = 2 -> double
```

</details>

<details><summary><code>Broadside.Viewer</code>: 7 added, 0 removed</summary>

```diff
+ Broadside.Viewer.SoftwareTileBackend.SoftwareTileBackend(bool scaledImageDecode, double imageSamplesPerPixel) -> void
+ Broadside.Viewer.ViewerOptions.ImageSamplesPerPixel.get -> double
+ Broadside.Viewer.ViewerOptions.ImageSamplesPerPixel.set -> void
+ Broadside.Viewer.ViewerOptions.ScaledImageDecode.get -> bool
+ Broadside.Viewer.ViewerOptions.ScaledImageDecode.set -> void
+ Broadside.Viewer.ViewerOptions.WithImageSamplesPerPixel(double samplesPerPixel) -> Broadside.Viewer.ViewerOptions!
+ Broadside.Viewer.ViewerOptions.WithScaledImageDecode(bool scaledImageDecode) -> Broadside.Viewer.ViewerOptions!
```

</details>

## 0.1.0-preview.2 (2026-10-23)

Changes since [`v0.1.0-preview.1`](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.1). Full diff: [`v0.1.0-preview.1...v0.1.0-preview.2`](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.1...v0.1.0-preview.2).

### Fixes

- **viewer:** read WebGL tiles back for pixel surfaces and drop the hold before the bitmap goes ([#380](https://github.com/michaelstonis/Broadside/issues/380))
- **writing:** bound save memory by the objects written, not the highest object number ([#371](https://github.com/michaelstonis/Broadside/issues/371))
- **writing:** keep dangling references null and undo a refused save's changes ([#371](https://github.com/michaelstonis/Broadside/issues/371))
- **writing:** write a kept encryption dictionary direct ([#390](https://github.com/michaelstonis/Broadside/issues/390))
- **writing:** write a kept encryption dictionary as a new direct object ([#390](https://github.com/michaelstonis/Broadside/issues/390))

### Documentation

- README and docs reflect v0.1.0-preview.1 (docs only) ([#395](https://github.com/michaelstonis/Broadside/issues/395))
- drop ADR references from user-facing text and enforce it ([#396](https://github.com/michaelstonis/Broadside/issues/396))
- fix punctuation left by removing ADR citations ([#400](https://github.com/michaelstonis/Broadside/issues/400))
- bring the README and docs up to the project's current state
- install Broadside.Layout for the example, and size the Blazor viewer example
- **readme:** a plain blockquote for the preview notice, which NuGet.org renders too
- **site:** API reference for every package ([#403](https://github.com/michaelstonis/Broadside/issues/403))

### Benchmarks

- record the save's change log in the allocation baseline ([#371](https://github.com/michaelstonis/Broadside/issues/371))

### Build and CI

- **bench:** check allocations on every PR, compare times on hot paths, perf, main and nightly ([#389](https://github.com/michaelstonis/Broadside/issues/389))
- **bench:** make the gate's plan a tested script and fail the gate when plan fails ([#389](https://github.com/michaelstonis/Broadside/issues/389))
- **release:** pack the MAUI viewer's Windows target ([#381](https://github.com/michaelstonis/Broadside/issues/381))

### Public API

Entries added to and removed from each package's `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` ([diff](https://github.com/michaelstonis/Broadside/compare/v0.1.0-preview.1...v0.1.0-preview.2)).

| Package | Added | Removed |
|---|---:|---:|
| `Broadside.Viewer` | 2 | 0 |

<details><summary><code>Broadside.Viewer</code>: 2 added, 0 removed</summary>

```diff
+ Broadside.Viewer.IRenderSurface.AcceptsDevicePixels.get -> bool
+ Broadside.Viewer.ITileRender.ReadBack() -> void
```

</details>

## 0.1.0-preview.1 (2026-10-21)

The first public preview: reading, rendering, writing and editing, and the Blazor viewer path. Its notes are the [GitHub release](https://github.com/michaelstonis/Broadside/releases/tag/v0.1.0-preview.1); the changelog starts with the next preview.
