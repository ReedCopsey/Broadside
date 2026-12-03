---
title: "Roadmap"
---

# Roadmap

The build plan is [`docs/plan/README.md`](https://github.com/michaelstonis/Broadside/blob/main/docs/plan/README.md) and the full v1 specification is issue [#33](https://github.com/michaelstonis/Broadside/issues/33). Each phase is a GitHub milestone and each task is an issue, tracked on the [project board](https://github.com/users/michaelstonis/projects/1). Tracks inside a phase share nothing but the phases below them, so they run in parallel. Ticket branches merge into the integration branch `spec/33-broadside-v1`, which reaches `main` in batches.

Capability order: Read, then Render, then Write and Edit, then the cross-cutting capabilities. Rendering comes before writing because it is the differentiator and the hardest to get right.

## Phases

"Done" means every task issue in the milestone is closed; the phase's parent issue stays open until spec #33 reaches `main`.

| Phase | Scope | Status |
|---|---|---|
| 0. Scaffold | Solution and build conventions, package projects, test, benchmark and fuzz harnesses, CI, corpus fetcher, conformance map, this site. | done |
| 1. COS layer | Lexer, COS objects, object and cross-reference parsing with repair, standard filters, standard security handler, serializer, engine and options, document and page tree skeleton. | done |
| 2. Model and codecs | Fonts (§9), images and their codecs (§8.9), the document model (§7.7, §12, §14), the content interpreter (§8, §9.4). | done |
| 3. Rendering | Display list, software rasterizer, ICC colour engine, Skia, CoreGraphics, Direct2D and Android backends, golden-image suite, benchmarks. | done |
| 4. Write and Edit | Canvas API with font subsetting, incremental update and edit, forms, flow layout (`Broadside.Layout`), encryption on write. | done |
| 5. Cross-cutting | Text extraction, layout tree and auto-tagging, signatures, PDF/A and PDF/UA output, streaming sources. | done |
| 6. Viewer | Viewer core, then one shell per UI framework. | done. The viewer core and the Blazor, MAUI, Avalonia, Uno, WinUI and WPF shells, with search, outline and thumbnails, form filling and smart dark mode. The viewer packages ship as 1.0.0 with the rest. |
| 7. Hardening and v1 release | Coverage gaps, deferred hardening, release engineering. | 1.0 release candidate; 1.0.0 follows once the owner is satisfied it is ready. Done: the API review and the v1 API freeze, the published diagnostic-code catalogue, versioning and release notes, package validation, the guides, the threat model and the security review, and the performance comparison. Open: the release-candidate gate (#276) and the [notes on getting to 1.0.0](https://github.com/michaelstonis/Broadside/blob/main/docs/release/ga-criteria.md). |
| Post-v1 | Deferred and earmarked work (#232, the Post-v1 milestone). | Migration guides from PdfSharp, iText and PdfPig (#271), JBIG2 extended templates, shaping for complex scripts, and the gaps in the known limitations. |

The dependency graph between tracks, and the exit criteria of each phase, are in the plan.

## Formats

Broadside is a PDF library. It converts to and from a short list of other formats where the conversion is a natural edge of PDF work, and it says plainly which formats it does not convert, so that nobody has to ask.

### What Broadside reads and writes

From 1.1:

| Direction | Formats | Guide |
|---|---|---|
| In | PDF | [Reading](reading.md) |
| In, as images | PNG, JPEG, TIFF, GIF, BMP and WebP; SVG as vector graphics | [Writing](writing.md) |
| In, as documents | Markdown (CommonMark and the GitHub extensions) | [Building documents](building-documents.md) |
| In, as a text layer | OCR output as hOCR, ALTO or word boxes | [Writing](writing.md) |
| Out | PDF, including PDF/A and PDF/UA | [Writing](writing.md), [accessibility and conformance](accessibility-and-conformance.md) |
| Out, as images | PNG, multipage TIFF, BMP and GIF; SVG as vectors | [Rendering](rendering.md) |
| Out, as content | Plain text, Markdown, JSON, semantic HTML and CSV of tables | [Extracting text](extracting-text.md) |

### Conversions that are planned

These were decided and each has its own issue:

- **HTML and CSS to PDF** ([#635](https://github.com/michaelstonis/Broadside/issues/635)). A managed engine in its own package, `Broadside.Html`, for HTML and CSS written for print: invoices, receipts, statements, letters and reports, with `@page` rules, running headers and footers and page counters. Its output is tagged, so it can be saved as PDF/UA and PDF/A. It runs no JavaScript and does not try to render arbitrary web pages like a browser, and Broadside does not ship a package that drives a browser. For a web page that needs a browser, print it to PDF with Playwright or PuppeteerSharp and open the result in Broadside to merge, stamp, tag, convert to PDF/A or sign it.
- **Word (DOCX) to PDF** ([#655](https://github.com/michaelstonis/Broadside/issues/655)). A managed DOCX reader in its own package, `Broadside.Office.Docx`, laid out through `Broadside.Layout`, with tagged output from Word's headings, lists, tables and alternate text. Line and page breaks will not always fall where Word puts them.
- **PDF to Word (DOCX) and Excel (XLSX)** ([#674](https://github.com/michaelstonis/Broadside/issues/674)). A semantic export in its own package, `Broadside.Office`, from the layout tree: headings, paragraphs, lists, tables and figures become their Word equivalents, and tables become worksheets. It does not keep the page geometry.
- **EPUB to PDF** ([#841](https://github.com/michaelstonis/Broadside/issues/841)), on top of the HTML engine once its first milestone ships.

One more is a candidate that moves only if users ask for it:

- **XPS and OpenXPS to PDF** ([#842](https://github.com/michaelstonis/Broadside/issues/842)). XPS pages map closely onto PDF drawing, but few files are made in this format today.

### Formats Broadside does not convert

Each of these is a product of its own. Broadside does not plan to convert them; the right column says what to use instead. A PDF made by any of these tools can then be opened in Broadside to edit, tag, convert to PDF/A or sign.

| Format | What to use instead |
|---|---|
| Excel (XLSX), PowerPoint (PPTX), RTF and legacy Office files (`.doc`, `.xls`, `.ppt`) to PDF | LibreOffice in headless mode (`soffice --headless --convert-to pdf`), or the PDF conversion of Microsoft Graph for files in OneDrive or SharePoint. |
| PDF to fixed-layout Word (positioned text boxes per page), and PDF to PowerPoint | Not planned. The semantic Word and Excel export above is what editing needs; render pages to images for slides. |
| PostScript and EPS | Ghostscript (`ps2pdf`). |
| PCL 5 and PCL XL (printer languages) | GhostPCL, or the printer vendor's tools. |
| OFD (GB/T 33190) | An OFD converter from a vendor that supports the format. |
| DWG, DXF and other CAD formats | The CAD application's own PDF export, or a CAD SDK. |
| DICOM medical images | A DICOM toolkit to read the frames, then Broadside's image import to place them on pages. |
| TeX and LaTeX | A TeX distribution (`pdflatex`, `lualatex`). |
| CGM, DjVu, MHT, CorelDRAW (CDR) and Mobipocket | The application or converter of each format. |

### Templates

Broadside has no visual designer and no template format: no designer UI, no DLEX- or DITO-style template files and no data-binding expressions. Code is the template. Write a method that takes a data record and builds a document with the [document builder](building-documents.md), run it once per record, and merge the results or save one file per record. For a fillable PDF form, `PdfFormMerge` fills a copy of the form per record. Word or HTML files as templates are not planned. See [Templates and mail merge](building-documents.md#templates-and-mail-merge) (issue [#698](https://github.com/michaelstonis/Broadside/issues/698)).

## Releases

Releases are published from `main`, every package with the same version. Previews (`0.1.0-preview.N`) came first; Broadside is now at its 1.0 release candidate (`1.0.0-rc.N`), and 1.0.0 follows once the owner is satisfied it is ready. Work merged into the integration branch `spec/33-broadside-v1` reaches the next release when it merges into `main`. What each release changed is on the [releases page](https://github.com/michaelstonis/Broadside/releases) and in the [changelog](https://github.com/michaelstonis/Broadside/blob/main/CHANGELOG.md).

## Known issues

The [known limitations of v1](https://github.com/michaelstonis/Broadside/blob/main/docs/known-limitations.md) are one list, each item with the open issue that tracks it. The [open issues](https://github.com/michaelstonis/Broadside/issues) are the complete list.
