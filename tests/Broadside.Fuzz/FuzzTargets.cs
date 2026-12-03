using System.Buffers;
using System.IO.Compression;
using Broadside.Content;
using Broadside.Diagnostics;
using Broadside.Filters;
using Broadside.Fonts;
using Broadside.Fonts.Cff;
using Broadside.Fonts.Resolution;
using Broadside.Fonts.TrueType;
using Broadside.Fonts.Type1;
using Broadside.Graphics;
using Broadside.Images;
using Broadside.IO;
using Broadside.Objects;
using Broadside.Parsing;
using Broadside.Security;
using Broadside.TestSupport;
using SharpFuzz;

namespace Broadside.Fuzz;

/// <summary>
/// The fuzz targets, by name. A target takes one input and must either return or throw; the harness treats any escaped
/// exception as a finding. Every parser and codec gets a target here as it lands (CLAUDE.md, "Code conventions").
/// </summary>
internal static class FuzzTargets
{
    /// <summary>
    /// The corpus files a target is seeded with besides the PDF files, by file pattern: the targets that read another format than PDF
    /// (FDF and XFDF, issue #626) start from the corpus files of that format.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ExtraSeedPatterns { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["fdf-import"] = "*.fdf",
        ["xfdf-import"] = "*.xfdf",
        ["hocr"] = "*.hocr",
        ["alto"] = "*.alto.xml",
        ["svg"] = "*.svg",
        ["svg-css"] = "*.svg",
    };

    /// <summary>The targets whose committed seeds (<c>Seeds/&lt;target&gt;/</c>) are also mutated, as no corpus file is of their format (Markdown, issue #645).</summary>
    public static IReadOnlySet<string> MutatedCommittedSeeds { get; } = new HashSet<string>(StringComparer.Ordinal) { "markdown", "hyphenation-patterns", "hyphenation-compiled", "tsl-parse" };

    /// <summary>The corpus files that seed <paramref name="target"/>: every PDF file, then the files of its own format.</summary>
    public static string[] SeedFiles(string target)
    {
        string[] files = ExtraSeedPatterns.TryGetValue(target, out string? pattern) ? [.. CorpusLocator.CorpusFiles(), .. CorpusLocator.CorpusFiles(pattern)] : CorpusLocator.CorpusFiles();
        string committed = Path.Combine(CorpusLocator.RepositoryRoot, "tests", "Broadside.Fuzz", "Seeds", target);
        return MutatedCommittedSeeds.Contains(target) && Directory.Exists(committed)
            ? [.. files, .. Directory.GetFiles(committed).Order(StringComparer.Ordinal)]
            : files;
    }

    /// <summary>Every registered target. Names are the stable identifiers used on the command line and in CI.</summary>
    public static IReadOnlyDictionary<string, ReadOnlySpanAction> All { get; } = new Dictionary<string, ReadOnlySpanAction>(StringComparer.Ordinal)
    {
        ["lexer"] = Lexer,
        ["content-lexer"] = ContentLexer,
        ["content-interpreter"] = ContentInterpreterTarget,
        ["object-parser"] = ObjectParser,
        ["document"] = Document,
        ["windowed-document"] = WindowedDocument,
        ["range-response"] = RangeResponseTarget.Target,
        ["first-page-first"] = FirstPageFirst,
        ["save"] = Save,
        ["hint-tables"] = HintTables,
        ["xref-stream"] = XrefStream,
        ["object-stream"] = ObjectStreamTarget,
        ["repair"] = Repair,
        ["filter-asciihex"] = data => Filter(new AsciiHexDecodeFilter(), data, parameters: null, maxRatio: 1),
        ["filter-ascii85"] = data => Filter(new Ascii85DecodeFilter(), data, parameters: null, maxRatio: 4),
        ["filter-lzw"] = Lzw,
        ["filter-flate"] = data => Filter(new FlateDecodeFilter(), data, parameters: null, maxRatio: 1100),
        ["filter-runlength"] = data => Filter(new RunLengthDecodeFilter(), data, parameters: null, maxRatio: 128),
        ["filter-predictor"] = PredictorTarget,
        ["filter-sliced"] = SlicedChainTarget.Target,
        ["filter-encode"] = EncodeTarget,
        ["filter-dct"] = DctTarget.Target,
        ["filter-dct-encode"] = DctEncodeTarget.Target,
        ["png-reader"] = PngTarget.Target,
        ["tiff"] = ImageImportTarget.Tiff,
        ["gif"] = ImageImportTarget.Gif,
        ["bmp"] = ImageImportTarget.Bmp,
        ["webp"] = ImageImportTarget.WebP,
        ["jpeg-reader"] = JpegReaderTarget.Target,
        ["platform-image-eligibility"] = PlatformImageEligibilityTarget.Target,
        ["filter-ccitt"] = CcittTarget.Target,
        ["filter-ccitt-encode"] = CcittEncodeTarget.Target,
        ["filter-jpx"] = Jpx,
        ["filter-jbig2"] = Jbig2Target.Target,
        ["encrypted-document"] = EncryptedDocument,
        ["decrypt"] = Decrypt,
        ["mac-token"] = MacToken,
        ["timestamp-response"] = TimestampResponseTarget.Target,
        ["prepared-signature-state"] = PreparedSignatureStateTarget.Target,
        ["public-key"] = PublicKey.Target,
        ["xmp"] = Xmp,
        ["xmp-xml"] = XmpXmlTarget.Target,
        ["svg"] = SvgTargets.Svg,
        ["svg-css"] = SvgTargets.Css,
        ["fdf-import"] = FormDataTarget.Fdf,
        ["xfdf-import"] = FormDataTarget.Xfdf,
        ["xfa-datasets"] = XfaDatasetsTarget.Target,
        ["hocr"] = OcrTarget.Hocr,
        ["alto"] = OcrTarget.Alto,
        ["pdf-date"] = PdfDateTarget,
        ["structure-tree"] = StructureTree.Target,
        ["layout-detection"] = LayoutDetectionTarget.Target,
        ["table-detection"] = TableDetectionTarget.Target,
        ["figure-detection"] = FigureDetectionTarget.Target,
        ["function-type4"] = FunctionType4,
        ["function-sampled"] = FunctionSampled,
        ["optional-content"] = OptionalContentTarget.Target,
        ["font-truetype"] = FontTrueType,
        ["font-cff"] = FontCff,
        ["truetype-subset"] = TrueTypeSubsetTarget.Target,
        ["cff-subset"] = CffSubsetTarget.Target,
        ["font-subset-merge"] = FontSubsetMergeTarget.Target,
        ["type1-to-cff"] = Type1ToCffTarget.Target,
        ["gsub"] = GsubTarget.Target,
        ["gpos"] = GposTarget.Target,
        ["colr"] = ColorTableTargets.Colr,
        ["sbix"] = ColorTableTargets.Sbix,
        ["cbdt"] = ColorTableTargets.Cbdt,
        ["font-scanner"] = FontScanner,
        ["font-index"] = FontIndex,
        ["font-type1"] = FontType1,
        ["cmap"] = CMapFile,
        ["tounicode"] = ToUnicodeFile,
        ["colorspace"] = ColorSpaceTarget,
        ["content-objects"] = ContentObjectsTargets.ContentWithResources,
        ["inline-image-end"] = ContentObjectsTargets.InlineImageEnd,
        ["text-extraction"] = ContentObjectsTargets.TextExtraction,
        ["image-decode"] = ImageDecodeTarget.Target,
        ["image-optimize"] = ImageOptimizeTarget.Target,
        ["shading-mesh"] = ShadingMeshTarget.Target,
        ["default-appearance"] = DefaultAppearanceTarget.Target,
        ["form-script-recognizer"] = FormScriptTarget.Target,
        ["form-fill"] = FormFillTarget.Target,
        ["flatten"] = FlattenTarget.Target,
        ["display-list"] = DisplayListTarget.Target,
        ["content-rewrite"] = ContentRewriteTarget.Target,
        ["redact"] = RedactTarget.Target,
        ["sanitize"] = SanitizeTarget.Target,
        ["color-convert"] = ColorConvertTarget.Target,
        ["text-replace"] = TextReplaceTarget.Target,
        ["icc-profile"] = IccProfileTarget.Target,
        ["rasterize"] = RasterizeTarget.Target,
        ["rasterize-page"] = RasterizePageTarget.Target,
        ["signature-validation"] = SignatureValidationTarget.Target,
        ["cms"] = SignatureValidationTarget.Cms,
        ["ocsp-response"] = SignatureValidationTarget.OcspResponse,
        ["crl"] = SignatureValidationTarget.Crl,
        ["markdown"] = MarkdownTarget.Target,
        ["hyphenation-patterns"] = HyphenationTarget.Patterns,
        ["hyphenation-compiled"] = HyphenationTarget.Compiled,
        ["tsl-parse"] = TrustedListTarget.Target,
    };

    /// <summary>
    /// Names the targets use, kept out of this class's static constructor: under libFuzzer, code of the instrumented library must
    /// not run before <c>Fuzzer.LibFuzzer.Run</c> has attached the coverage memory, and looking up a target runs that constructor.
    /// </summary>
    private static class Names
    {
        public static readonly CosName Contents = new("Contents");
        public static readonly CosName Font = new("Font");
        public static readonly CosName Info = new("Info");
        public static readonly CosName Filter = new("Filter");
        public static readonly CosName DecodeParms = new("DecodeParms");
        public static readonly CosName Lang = new("Lang");
        public static readonly CosName Marker = new("Marker");

        /// <summary>
        /// The engine whole-file targets open with when they bring none (issue #620), with display-list's limits: at the defaults one
        /// stream may decode to 1 GiB (a JPEG ICC profile stream peaked above 2 GiB, more than a 3 GiB fuzzing worker holds beside
        /// what it has) and one JBIG2 pattern dictionary may hold 2^28 pixels, which takes longer than libFuzzer's 10 s timeout
        /// when instrumented.
        /// </summary>
        public static readonly PdfEngine WholeFileEngine = new(new PdfOptions().WithMaxImagePixels(1 << 16).WithMaxDecodedLength(1 << 20));
    }

    /// <summary>
    /// Opens the input as a whole file in lenient mode and reads everything the document model exposes: version, trailer, every
    /// page's boxes, rotation, user unit, resources, fonts and content, the revisions, the linearization dictionary and hint tables,
    /// the outline and the named destinations, then walks every object and decodes every stream (<see cref="DocumentWalker"/>). A
    /// <see cref="DiagnosticException"/> (no catalog even after a scan) and the password, certificate and unsupported-encryption
    /// exceptions are the documented outcomes; any other exception is a finding. Every box must be normalized and every rotation one
    /// of 0, 90, 180, 270; every revision must be a non-empty prefix of the input at its own index.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.1 to §7.5.6, §7.7.2, §7.7.3, Annex F.</remarks>
    private static void Document(ReadOnlySpan<byte> data)
    {
        using PdfDocument? document = OpenOrNull(data);
        if (document is null)
        {
            return;
        }

        _ = document.Version;
        _ = document.Trailer.Count;
        for (int index = 0; index < document.Revisions.Count; index++)
        {
            PdfRevision revision = document.Revisions[index];
            if (revision.Index != index || revision.Length <= 0 || revision.Length > data.Length)
            {
                throw new InvalidOperationException($"Revision {revision.Index} at position {index} has length {revision.Length} in a file of {data.Length} bytes.");
            }
        }

        _ = document.IsLinearized;
        if (document.Linearization is { } linearization)
        {
            _ = (linearization.FileLength, linearization.PageCount, linearization.FirstPageObjects.Count);
            _ = linearization.Hints?.Pages.Count;
        }

        ReadCatalogEssentials(document);
        foreach (PdfPage page in document.Pages)
        {
            foreach (PdfRectangle box in (ReadOnlySpan<PdfRectangle>)[page.MediaBox, page.CropBox, page.BleedBox, page.TrimBox, page.ArtBox])
            {
                if (!(box.Left <= box.Right && box.Bottom <= box.Top))
                {
                    throw new InvalidOperationException($"Page box {box} is not normalized.");
                }
            }

            if (page.Rotation is not (0 or 90 or 180 or 270) || page.UserUnit <= 0)
            {
                throw new InvalidOperationException($"Rotation {page.Rotation} or user unit {page.UserUnit} is out of range.");
            }

            ReadFonts(document, page);
            page.ProcessContent(new CheckingProcessor());

            // The content corpus gate's processor (issue #80): every event, each pattern cell, Type 3 glyph and soft mask entered once.
            page.ProcessContent(new Broadside.TestSupport.CountingContentProcessor());
        }

        Navigation(document);

        // Then everything else the document model exposes: every object reachable from the trailer or numbered below Size, and
        // every stream decoded through its filters (the walk the real-world corpus gate runs, issue #47).
        DocumentWalkResult walk = DocumentWalker.Walk(document);
        if (walk.Pages != document.Pages.Count || walk.Streams > walk.Objects)
        {
            throw new InvalidOperationException($"The walk saw {walk.Pages} pages and {walk.Streams} streams in {walk.Objects} objects; the document has {document.Pages.Count} pages.");
        }

        _ = ActionWalker.Walk(document);
        Annotations(document);
    }

    /// <summary>
    /// Reads every annotation of every page with every appearance (issue #71) and checks what the model promises: every rectangle
    /// normalized, every annotation on the page that lists it, the same view for the same dictionary.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.</remarks>
    private static void Annotations(PdfDocument document)
    {
        _ = Broadside.TestSupport.AnnotationWalker.Walk(document);
        foreach (PdfPage page in document.Pages)
        {
            IReadOnlyList<Broadside.Annotations.PdfAnnotation> annotations = page.Annotations;
            for (int index = 0; index < annotations.Count; index++)
            {
                Broadside.Annotations.PdfAnnotation annotation = annotations[index];
                PdfRectangle rect = annotation.Rect;
                if (!(rect.Left <= rect.Right && rect.Bottom <= rect.Top) || annotation.Page is null || !ReferenceEquals(annotation, page.Annotations[index]))
                {
                    throw new InvalidOperationException("An annotation's rectangle is not normalized, it has no page, or a second read gave another view.");
                }

                // Appearance streams run on the annotation rectangle (§12.5.5, issue #80).
                if (annotation.GetAppearance() is { } appearance)
                {
                    _ = annotation.ProcessAppearance(appearance, new Broadside.TestSupport.CountingContentProcessor());
                }
            }
        }
    }

    /// <summary>
    /// Walks the outline and the named destinations (issue #70) and checks what the walk promises: every item below the 256-level cap,
    /// each item reached once, every resolved page index inside the page list, every name-tree key enumerated once.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.9.6, §12.3.2, §12.3.3.</remarks>
    private static void Navigation(PdfDocument document)
    {
        var seen = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<PdfOutlineItem>(document.Outline?.Items ?? []);
        while (pending.TryPop(out PdfOutlineItem? item))
        {
            if (!seen.Add(item.Dictionary) || item.Level >= 256)
            {
                throw new InvalidOperationException($"Outline item at level {item.Level} is repeated or below the depth cap.");
            }

            _ = (item.Title, item.Color, item.Flags, item.Count, item.StructureElement);
            CheckDestination(document, item.Destination);
            if (item.Action is PdfGoToAction goTo)
            {
                CheckDestination(document, goTo.Destination);
            }

            foreach (PdfOutlineItem child in item.Children)
            {
                pending.Push(child);
            }
        }

        if (document.Names?.Dests is { } tree)
        {
            // After a complete walk, lookups agree with enumeration even in a damaged tree (the walk's first deviation switches
            // lookups to the index); before it, a lookup follows the Limits it finds.
            var keys = new HashSet<CosString>();
            foreach (KeyValuePair<CosString, CosObject> entry in tree.ToList())
            {
                if (!keys.Add(entry.Key) || !tree.TryGetValue(entry.Key, out CosObject? value) || !ReferenceEquals(value, entry.Value))
                {
                    throw new InvalidOperationException("A name tree key is enumerated twice or looks up to another value.");
                }

                CheckDestination(document, document.GetNamedDestination(entry.Key));
            }
        }
    }

    private static void CheckDestination(PdfDocument document, PdfDestination? destination)
    {
        PdfExplicitDestination? resolved = destination is PdfNamedDestination named ? named.Resolve() : destination as PdfExplicitDestination;
        if (resolved?.PageIndex is { } index && (index < 0 || index >= document.Pages.Count))
        {
            throw new InvalidOperationException($"Destination page index {index} is outside the {document.Pages.Count} pages.");
        }

        _ = (resolved?.View, resolved?.Left, resolved?.Top, resolved?.Right, resolved?.Bottom, resolved?.Zoom, resolved?.IsValid, resolved?.TargetKind);
    }

    /// <summary>Reads every font of a page's resources through the font model (#49): each simple font's 256 names and widths, and its descriptor.</summary>
    private static void ReadFonts(PdfDocument document, PdfPage page)
    {
        if (page.Resources is not { } resources
            || !resources.TryGetValue(Names.Font, out CosObject? value)
            || document.Resolve(value) is not CosDictionary fonts)
        {
            return;
        }

        foreach (KeyValuePair<CosName, CosObject> entry in fonts)
        {
            PdfFont? font = document.GetFont(entry.Value);
            if (font?.Descriptor is { } descriptor)
            {
                _ = (descriptor.Flags, descriptor.FontBBox, descriptor.FontStretch, descriptor.FontWeight, descriptor.MissingWidth, descriptor.FontFamily);
            }

            if (font is PdfSimpleFont simple)
            {
                for (int code = 0; code < 256; code++)
                {
                    if (simple.GetGlyphName((byte)code) is not { Length: > 0 } || !double.IsFinite(simple.GetWidth((byte)code)))
                    {
                        throw new InvalidOperationException($"Code {code} of font {entry.Key.Value} has no glyph name or a width that is not finite.");
                    }

                    CheckUnicode(simple, new CharacterCode((uint)code, 1, IsValid: true), entry.Key.Value);
                }
            }

            if (font is PdfType0Font composite)
            {
                ReadComposite(composite, entry.Key.Value);
            }

            if (font is PdfTrueTypeFont trueType && trueType.Program is { } program)
            {
                var outline = new GlyphOutline();
                for (int code = 0; code < 256; code++)
                {
                    int glyph = trueType.GetGlyphId((byte)code);
                    if (glyph < 0 || (glyph > 0 && glyph >= program.GlyphCount))
                    {
                        throw new InvalidOperationException($"Code {code} of font {entry.Key.Value} selects glyph {glyph} of {program.GlyphCount}.");
                    }

                    CheckOutline(program.GetOutline(glyph, outline), outline);
                }
            }

            if (font is PdfType1Font type1 && type1.Program is { } type1Program)
            {
                var outline = new GlyphOutline();
                for (int code = 0; code < 256; code++)
                {
                    int glyph = type1.GetGlyphId((byte)code);
                    if (glyph < 0 || (glyph > 0 && glyph >= type1Program.GlyphCount))
                    {
                        throw new InvalidOperationException($"Code {code} of font {entry.Key.Value} selects glyph {glyph} of {type1Program.GlyphCount}.");
                    }

                    CheckOutline(type1Program.GetOutline(glyph, outline), outline);
                }
            }
        }
    }

    /// <summary>
    /// Parses the input as a Type 1 program (issue #52) twice: stand-alone, and as a <c>FontFile</c> stream with <c>Length1</c> and
    /// <c>Length2</c> near the true ones (the last two input bytes move them), so both the exact and the repaired layouts run. Reads all
    /// of it: every glyph's outline (up to 4,096) and metrics, every glyph name and its reverse lookup, the built-in encoding. An input
    /// starting with <c>%PDF-</c> is read from its first <c>%!</c> (or PFB header), so the Type 1 corpus files (unfiltered programs)
    /// seed it. Outlines must be well-formed contours with finite points.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.9; Adobe Type 1 Font Format chapters 2, 6, 7 and 8; TN 5015; TN 5040 §3.3.</remarks>
    private static void FontType1(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("%PDF-"u8))
        {
            int text = data[5..].IndexOf("%!"u8);
            int pfb = data.IndexOf((ReadOnlySpan<byte>)[0x80, 0x01]);
            int start = text < 0 ? pfb : pfb >= 0 ? Math.Min(text + 5, pfb) : text + 5;
            if (start < 0)
            {
                return;
            }

            data = data[start..];
        }

        byte[] bytes = data.ToArray();
        var parser = new Type1FontProgramParser();
        _ = parser.CanParse(bytes);
        ReadType1(parser.Parse(bytes, new FontProgramContext()));

        int eexec = data.IndexOf("eexec"u8);
        long length1 = (eexec < 0 ? data.Length / 2 : eexec + 6) + (data.Length > 0 ? (data[^1] % 7) - 3 : 0);
        long length2 = data.Length - length1 - (data.Length > 1 ? data[^2] % 600 : 0);
        ReadType1(parser.Parse(bytes, new FontProgramContext { Source = FontProgramSource.FontFile, Length1 = length1, Length2 = length2, Length3 = 0 }));
    }

    private static void ReadType1(FontProgram? program)
    {
        if (program is null)
        {
            return;
        }

        _ = (program.FontBBox, program.PostScriptName, program.FontMatrix);
        if (program.BuiltInEncoding is { } encoding && encoding.Count != 256)
        {
            throw new InvalidOperationException($"The built-in encoding has {encoding.Count} entries.");
        }

        if (program.GlyphCount < 1 || program.GetGlyphName(0) != ".notdef")
        {
            throw new InvalidOperationException("Glyph 0 is not .notdef.");
        }

        var outline = new GlyphOutline();
        int glyphs = Math.Min(program.GlyphCount, 4096);
        for (int glyph = -1; glyph <= glyphs; glyph++)
        {
            CheckOutline(program.GetOutline(glyph, outline), outline);
            GlyphMetrics metrics = program.GetMetrics(glyph);
            if (!double.IsFinite(metrics.AdvanceWidth) || !double.IsFinite(metrics.LeftSideBearing))
            {
                throw new InvalidOperationException($"Glyph {glyph} has metrics that are not finite.");
            }

            if (program.GetGlyphName(glyph) is { } name && (!program.TryGetGlyphId(name, out int named) || named > glyph))
            {
                throw new InvalidOperationException($"Glyph {glyph} is named {name}, but the name finds glyph {named}.");
            }
        }
    }

    /// <summary>
    /// Reads a Type 0 font (#53): its CMap and CIDFont, and every glyph of a fixed string of varied bytes. Each code takes 1 to 4
    /// bytes of what is left, CIDs lie in 0 to 65,535, metrics are finite, and an embedded TrueType CIDFont's glyph ids lie inside
    /// its program.
    /// </summary>
    private static void ReadComposite(PdfType0Font font, string name)
    {
        _ = (font.Encoding.Name, font.Encoding.SystemInfo, font.WritingMode);
        if (font.DescendantFont is { } descendant)
        {
            _ = (descendant.BaseFont, descendant.SystemInfo, descendant.DefaultWidth, descendant.Descriptor?.Flags);
        }

        FontProgram? program = font.DescendantFont?.Program;
        bool embedded = font.DescendantFont?.IsEmbedded == true;
        Span<byte> text = stackalloc byte[512];
        for (int index = 0; index < text.Length; index++)
        {
            text[index] = (byte)((index * 37) ^ (index >> 3));
        }

        ReadOnlySpan<byte> rest = text;
        while (!rest.IsEmpty)
        {
            CidGlyph glyph = font.ReadGlyph(rest);
            if (glyph.Code.Length < 1 || glyph.Code.Length > Math.Min(4, rest.Length) || glyph.Cid is < 0 or > 0xFFFF
                || !double.IsFinite(glyph.Width) || !double.IsFinite(glyph.VerticalMetrics.VerticalAdvance)
                || !double.IsFinite(glyph.VerticalMetrics.PositionX) || !double.IsFinite(glyph.VerticalMetrics.PositionY)
                || (program is not null && embedded && (glyph.GlyphId < 0 || (glyph.GlyphId > 0 && glyph.GlyphId >= program.GlyphCount))))
            {
                throw new InvalidOperationException("Font " + name + " read " + glyph + " from " + rest.Length + " bytes.");
            }

            CheckUnicode(font, glyph.Code, name);
            rest = rest[glyph.Code.Length..];
        }
    }

    /// <summary>Maps a code to Unicode (§9.10.2, #58): at most 512 units, never an unpaired surrogate, U+FFFD when unmapped.</summary>
    private static void CheckUnicode(PdfFont font, CharacterCode code, string name)
    {
        Span<char> buffer = stackalloc char[512];
        int written = font.GetUnicode(code, buffer, out UnicodeSource source);
        ReadOnlySpan<char> text = buffer[..written];
        if (written is < 0 or > 512 || (source == UnicodeSource.Unmapped && !text.SequenceEqual("�")) || !IsWellFormed(text))
        {
            throw new InvalidOperationException($"Font {name} maps {code} to {written} units from {source}.");
        }
    }

    private static bool IsWellFormed(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            if (System.Text.Rune.DecodeFromUtf16(text, out _, out int consumed) != System.Buffers.OperationStatus.Done)
            {
                return false;
            }

            text = text[consumed..];
        }

        return true;
    }

    /// <summary>
    /// Parses the input as a CMap file (issue #53) in lenient mode, with <c>usecmap</c> reaching only the built-in Identity CMaps,
    /// then reads the input itself as a shown string with it: each code takes 1 to 4 bytes of what is left, the codes cover the
    /// input exactly, and every CID lies in 0 to 65,535. Whole files are read as they are (the parser skips what is not a CMap
    /// operator), so the corpus files with embedded CMap and ToUnicode streams are seeds in smoke mode.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.7.5 and §9.7.6.2-§9.7.6.3; Adobe TN 5014 §7.</remarks>
    private static void CMapFile(ReadOnlySpan<byte> data)
    {
        CMap cmap = CMap.Parse(data, new CMapContext { MaxEntries = 100_000 });
        _ = (cmap.Name, cmap.WritingMode, cmap.SystemInfo, cmap.Parent);
        int consumed = 0;
        ReadOnlySpan<byte> rest = data;
        while (!rest.IsEmpty)
        {
            CharacterCode code = cmap.ReadCode(rest);
            if (code.Length < 1 || code.Length > Math.Min(4, rest.Length))
            {
                throw new InvalidOperationException("A code of " + code.Length + " bytes was read from " + rest.Length + ".");
            }

            int cid = cmap.GetCid(code);
            if (cid is < 0 or > 0xFFFF || (cmap.TryGetCid(code, out int mapped) && mapped is < 0 or > 0xFFFF))
            {
                throw new InvalidOperationException("Code " + code + " maps to CID " + cid + ".");
            }

            consumed += code.Length;
            rest = rest[code.Length..];
        }

        if (consumed != data.Length)
        {
            throw new InvalidOperationException("The codes cover " + consumed + " of " + data.Length + " bytes.");
        }
    }

    /// <summary>
    /// The input as a ToUnicode CMap file, parsed leniently (a <c>usecmap</c> can name only Identity-H/V); then every 1-, 2- and
    /// 4-byte window of the input (the first 4,096 positions) is looked up as a code of that length into a 1,024-unit buffer. The
    /// parse must not throw; a lookup must write no more than the buffer and never an unpaired surrogate.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.10.3; Adobe TN 5014 §7.4 (beginbfchar, beginbfrange).</remarks>
    private static void ToUnicodeFile(ReadOnlySpan<byte> data)
    {
        ToUnicodeMap map = ToUnicodeMap.Parse(data, new CMapContext { MaxEntries = 100_000 });
        Span<char> buffer = stackalloc char[1024];
        int positions = Math.Min(data.Length, 4096);
        foreach (int length in (ReadOnlySpan<int>)[1, 2, 4])
        {
            for (int position = 0; position + length <= positions; position++)
            {
                uint code = 0;
                for (int index = 0; index < length; index++)
                {
                    code = (code << 8) | data[position + index];
                }

                if (!map.TryMap(code, length, buffer, out int written, out _))
                {
                    continue;
                }

                if (written is < 0 or > 1024)
                {
                    throw new InvalidOperationException("Code " + code + " wrote " + written + " units.");
                }

                if (!IsWellFormed(buffer[..written]))
                {
                    throw new InvalidOperationException("Code " + code + " maps to an unpaired surrogate.");
                }
            }
        }
    }

    /// <summary>
    /// The operating-system font scanner (#59) over the input as an installed font file: TrueType, OpenType or a collection,
    /// read through the same bounded reads a font directory scan makes. Every face found must have a face index inside the
    /// collection limit, a non-empty PostScript name and family without a vertical bar or NUL, and a weight from 1 to 1,000; the
    /// faces are then indexed and each must be found by its own PostScript name. An input starting with <c>%PDF-</c> is read from
    /// its first <c>00 01 00 00</c>, so the embedded TrueType programs of the corpus seed it.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.6.2.1 and §9.8 (finding a non-embedded font's program); OpenType table directory, "ttcf", "name", "OS/2", "head", "post", "cmap".</remarks>
    private static void FontScanner(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("%PDF-"u8))
        {
            int start = data.IndexOf((ReadOnlySpan<byte>)[0, 1, 0, 0]);
            if (start < 0)
            {
                return;
            }

            data = data[start..];
        }

        List<SystemFontFace> faces = FontFaceScanner.Scan(new MemoryFontFileReader(data.ToArray()), "fuzz.ttf");
        foreach (SystemFontFace face in faces)
        {
            if (face.FaceIndex is < 0 or >= 256 || string.IsNullOrEmpty(face.PostScriptName) || string.IsNullOrEmpty(face.Family)
                || face.PostScriptName.Contains('|', StringComparison.Ordinal) || face.Family.Contains('\0', StringComparison.Ordinal)
                || face.Weight is < 1 or > 1000)
            {
                throw new InvalidOperationException($"The scanner returned an impossible face: {face}.");
            }
        }

        SystemFontIndex index = SystemFontIndex.FromFaces(faces);
        foreach (SystemFontFace face in faces)
        {
            if (!index.ByPostScriptName.ContainsKey(face.PostScriptName))
            {
                throw new InvalidOperationException($"A scanned face is not found by its own PostScript name {face.PostScriptName}.");
            }

            _ = new FontQuery(face.PostScriptName) { FontFamily = face.Family }.IsBold;
        }
    }

    /// <summary>
    /// The stored system font index (#93) over the input as the files part of a store for the directory <c>/fonts</c> (an input
    /// starting with <c>BSFI</c> is read as a whole store, for the directories it names). A store that reads must list each file once with a path, faces of
    /// non-empty names, face indexes under 256 and weights from 1 to 1,000, and must write back to bytes that read to the same
    /// faces.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.6.2.1 and §9.8 (finding a non-embedded font's program); ADR 0009.</remarks>
    /// <summary>The directories a whole store names (after the magic and the version), so a real store seeds <see cref="FontIndex"/>.</summary>
    private static string[]? StoredDirectories(byte[] store)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(store, 8, store.Length - 8, writable: false));
            int count = reader.ReadInt32();
            return count is >= 0 and <= 64 ? [.. Enumerable.Range(0, count).Select(_ => reader.ReadString())] : null;
        }
        catch (Exception exception) when (exception is EndOfStreamException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static void FontIndex(ReadOnlySpan<byte> data)
    {
        string[] directories = ["/fonts"];
        byte[] store;
        if (data.StartsWith("BSFI"u8))
        {
            store = data.ToArray();
            directories = StoredDirectories(store) ?? directories;
        }
        else
        {
            using var header = new MemoryStream();
            SystemFontIndexFile.Write(header, directories, []);
            store = [.. header.ToArray().AsSpan(0, (int)header.Length - 4), .. data];
        }

        if (SystemFontIndexFile.Read(store, directories) is not { } files)
        {
            return;
        }

        var listed = new List<(FontFileEntry File, SystemFontFace[] Faces)>();
        foreach ((string path, StoredFontFile file) in files)
        {
            if (path.Length == 0 || file.Faces.Any(face => face.FaceIndex is < 0 or >= 256 || face.PostScriptName.Length == 0 || face.Family.Length == 0 || face.Weight is < 1 or > 1000 || face.Path != path))
            {
                throw new InvalidOperationException($"The store read an impossible file or face for {path}.");
            }

            listed.Add((new FontFileEntry(path, string.Empty, file.Length, file.WriteTime), file.Faces));
        }

        using var output = new MemoryStream();
        SystemFontIndexFile.Write(output, directories, listed);
        Dictionary<string, StoredFontFile> again = SystemFontIndexFile.Read(output.ToArray(), directories)
            ?? throw new InvalidOperationException("A store written from a store that read does not read.");
        if (again.Count != files.Count || files.Any(pair => !again.TryGetValue(pair.Key, out StoredFontFile? other) || !other.Faces.SequenceEqual(pair.Value.Faces) || other.Length != pair.Value.Length || other.WriteTime != pair.Value.WriteTime))
        {
            throw new InvalidOperationException("A store written from a store that read reads to other files or faces.");
        }
    }

    /// <summary>
    /// Parses the input as a TrueType program (issue #50) and reads all of it: every glyph's outline (up to 4,096 glyphs) and metrics,
    /// every "cmap" subtable for the codes 0 to 0x1FF and 0xF000 to 0xF0FF, every "post" name and its reverse lookup. An input that
    /// starts with <c>%PDF-</c> is read from its first <c>00 01 00 00</c>, so the TrueType corpus files seed the target with their
    /// unfiltered programs. Every outline must be well formed (each contour a moveto ... close, as many points as its verbs take,
    /// finite coordinates, empty exactly when not <see cref="GlyphOutlineStatus.Complete"/>) and every glyph id inside the program.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.9 and §9.6.5.4; OpenType "glyf", "loca", "cmap", "post", "hmtx" tables.</remarks>
    private static void FontTrueType(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("%PDF-"u8))
        {
            int start = data.IndexOf((ReadOnlySpan<byte>)[0, 1, 0, 0]);
            if (start < 0)
            {
                return;
            }

            data = data[start..];
        }

        byte[] bytes = data.ToArray();
        var parser = new TrueTypeFontProgramParser();
        _ = parser.CanParse(bytes);
        if (parser.Parse(bytes, new FontProgramContext()) is not { } program)
        {
            return;
        }

        _ = (program.FontBBox, program.Ascender, program.Descender, program.LineGap, program.PostScriptName, program.FontMatrix);
        var outline = new GlyphOutline();
        int glyphs = Math.Min(program.GlyphCount, 4096);
        for (int glyph = -1; glyph <= glyphs; glyph++)
        {
            CheckOutline(program.GetOutline(glyph, outline), outline);
            GlyphMetrics metrics = program.GetMetrics(glyph);
            if (!double.IsFinite(metrics.AdvanceWidth) || !double.IsFinite(metrics.LeftSideBearing))
            {
                throw new InvalidOperationException($"Glyph {glyph} has metrics that are not finite.");
            }

            if (program.GetGlyphName(glyph) is { } name && (!program.TryGetGlyphId(name, out int named) || named > glyph))
            {
                throw new InvalidOperationException($"Glyph {glyph} is named {name}, but the name finds glyph {named}.");
            }
        }

        foreach (FontCharacterMap map in program.CharacterMaps)
        {
            for (int code = 0; code < 0x200; code++)
            {
                CheckGlyphId(map, code, program.GlyphCount);
            }

            for (int code = 0xF000; code < 0xF100; code++)
            {
                CheckGlyphId(map, code, program.GlyphCount);
            }
        }
    }

    private static void CheckGlyphId(FontCharacterMap map, int code, int glyphCount)
    {
        int glyph = map.GetGlyphId(code);
        if (glyph < 0 || (glyph > 0 && glyph >= glyphCount))
        {
            throw new InvalidOperationException($"The ({map.PlatformId}, {map.EncodingId}) subtable maps code {code} to glyph {glyph} of {glyphCount}.");
        }
    }

    /// <summary>Every deviation a parser reports carries a code of the diagnostic catalog (issue #248), never free text.</summary>
    private static void CheckCatalogCodes(IReadOnlyList<Diagnostic> diagnostics)
    {
        foreach (Diagnostic diagnostic in diagnostics)
        {
            if (diagnostic.Kind.Area == DiagnosticArea.None)
            {
                throw new InvalidOperationException($"{diagnostic.Code} is not a code of the diagnostic catalog.");
            }
        }
    }

    /// <summary>A glyph outline must be contours of moveto, segments and close, with the points its verbs take, all finite.</summary>
    /// <summary>
    /// Parses the input as a CFF or OpenType-CFF program (issue #51) and reads all of it: every glyph's outline and advance (up to
    /// 4,096 glyphs, with a 10,000-operator budget per glyph so hostile subroutine fan-out stays fast), every glyph name and its
    /// reverse lookup, the built-in encoding of every code, and the "cmap" subtables. An input that starts with <c>%PDF-</c> is
    /// read from its first <c>OTTO</c>, else from its first CFF header (<c>01 00 04</c>), so the CFF corpus files seed the target
    /// with their unfiltered programs. Every outline must be well formed and every glyph id inside the program.
    /// </summary>
    /// <remarks>ISO 32000-2 §9.9 and §9.6.5.2; Adobe Technical Notes #5176 (CFF) and #5177 (Type 2 charstrings).</remarks>
    private static void FontCff(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("%PDF-"u8))
        {
            int start = data.IndexOf("OTTO"u8);
            if (start < 0)
            {
                start = data.IndexOf((ReadOnlySpan<byte>)[1, 0, 4]);
            }

            if (start < 0)
            {
                return;
            }

            data = data[start..];
        }

        byte[] bytes = data.ToArray();
        var parser = new CffFontProgramParser();
        _ = parser.CanParse(bytes);
        var context = new FontProgramContext { MaxCharStringOperators = 10_000 };
        if (parser.Parse(bytes, context) is not { } program)
        {
            CheckCatalogCodes(context.Diagnostics);
            return;
        }

        _ = (program.FontBBox, program.PostScriptName, program.FontMatrix, program.Format);
        var outline = new GlyphOutline();
        int glyphs = Math.Min(program.GlyphCount, 4096);
        for (int glyph = -1; glyph <= glyphs; glyph++)
        {
            CheckOutline(program.GetOutline(glyph, outline), outline);
            if (!double.IsFinite(program.GetMetrics(glyph).AdvanceWidth))
            {
                throw new InvalidOperationException($"Glyph {glyph} has an advance that is not finite.");
            }

            if (program.GetGlyphName(glyph) is { } name && (!program.TryGetGlyphId(name, out int named) || named > glyph))
            {
                throw new InvalidOperationException($"Glyph {glyph} is named {name}, but the name finds glyph {named}.");
            }
        }

        // Issue #248: damaged INDEXes and every other deviation report codes of the catalog, never free text.
        CheckCatalogCodes(context.Diagnostics);

        if (program.BuiltInEncoding is { } encoding)
        {
            if (encoding.Count != 256)
            {
                throw new InvalidOperationException($"The built-in encoding has {encoding.Count} codes.");
            }

            foreach (string name in encoding)
            {
                if (program.TryGetGlyphId(name, out int glyph) && (uint)glyph >= (uint)program.GlyphCount)
                {
                    throw new InvalidOperationException($"The built-in encoding's {name} selects glyph {glyph} of {program.GlyphCount}.");
                }
            }
        }

        foreach (FontCharacterMap map in program.CharacterMaps)
        {
            for (int code = 0; code < 0x200; code++)
            {
                CheckGlyphId(map, code, program.GlyphCount);
            }
        }

        // A CID-keyed program (#54): the CID of every glyph finds that glyph or an earlier one with the same CID.
        if (program is CffFontProgram { Font: { IsCidKeyed: true } cid })
        {
            for (int glyph = 0; glyph < glyphs; glyph++)
            {
                int key = cid.Charset[glyph];
                if (!cid.TryGetGlyphForCid(key, out int found) || found > glyph || cid.Charset[found] != key)
                {
                    throw new InvalidOperationException($"CID {key} of glyph {glyph} finds glyph {found}.");
                }
            }
        }
    }

    private static void CheckOutline(GlyphOutlineStatus status, GlyphOutline outline)
    {
        PathView path = outline.Path;
        if ((status == GlyphOutlineStatus.Complete) == path.IsEmpty)
        {
            throw new InvalidOperationException($"Status {status} with {path.Verbs.Length} verbs.");
        }

        int points = 0;
        bool open = false;
        foreach (PathVerb verb in path.Verbs)
        {
            if (open == (verb == PathVerb.MoveTo) || (!open && verb == PathVerb.Close))
            {
                throw new InvalidOperationException($"A {verb} where a contour is {(open ? "open" : "not open")}.");
            }

            open = verb != PathVerb.Close;
            points += verb switch { PathVerb.MoveTo or PathVerb.LineTo => 1, PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, _ => 0 };
        }

        if (open || points != path.Points.Length)
        {
            throw new InvalidOperationException($"The outline ends inside a contour or has {path.Points.Length} points for verbs taking {points}.");
        }

        foreach (PathPoint point in path.Points)
        {
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
            {
                throw new InvalidOperationException($"Point {point} is not finite.");
            }
        }
    }

    /// <summary>
    /// Opens the input twice, from memory (the whole file in one view) and through a seekable stream (read in place, in windows that
    /// grow while an object does not end inside them), and requires the two to read the same: the same outcome when the file cannot
    /// be opened, else the same pages, the same object for every number below the trailer's Size (capped), and the same diagnostics
    /// in any order (issue #620: a window that grows from 16 bytes loads some objects earlier while the catalog is searched for).
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.4: random access to indirect objects through the cross-reference table (issue #45).</remarks>
    private static void WindowedDocument(ReadOnlySpan<byte> data)
    {
        byte[] bytes = data.ToArray();
        string whole = ReadEverything(() => PdfDocument.Open(bytes));
        using var stream = new MemoryStream(bytes, writable: false);
        string windowed = ReadEverything(() => PdfDocument.Open(stream));
        if (whole != windowed)
        {
            throw new InvalidOperationException($"Reading in windows differs from reading the whole file:\n{whole}\n---\n{windowed}");
        }

        // Windows that start at 16 bytes and double: every object and section is read through the growth paths.
        using var tiny = new MemoryStream(bytes, writable: false);
        string grown = ReadEverything(() => PdfDocument.Read(new StreamSource(tiny, ownsStream: false, initialWindow: 16), EngineConfiguration.From(new PdfOptions())));
        if (whole != grown)
        {
            throw new InvalidOperationException($"Reading in growing windows differs from reading the whole file:\n{whole}\n---\n{grown}");
        }
    }

    /// <summary>
    /// Opens the input from memory through a source that says it is not local, as a remote file is read (issue #208): a linearized
    /// file starts from its first-page cross-reference section, finds its pages through the page offset hint table and places other
    /// pages' objects through the hint tables before the rest of its cross-reference information is read. Then reads what
    /// <c>windowed-document</c> reads. The hints are untrusted: whatever they say, the read must end with a document or a diagnostic.
    /// </summary>
    /// <remarks>ISO 32000-2 Annex F, F.3.4, F.4.2, F.4.3 and Annex G, G.2 to G.4.</remarks>
    private static void FirstPageFirst(ReadOnlySpan<byte> data)
    {
        byte[] bytes = data.ToArray();
        _ = ReadEverything(() => PdfDocument.Read(new RemoteLikeSource(PdfSource.FromMemory(bytes)), EngineConfiguration.From(new PdfOptions())));
    }

    private static string ReadEverything(Func<PdfDocument> open)
    {
        PdfDocument document;
        try
        {
            document = open();
        }
        catch (DiagnosticException exception)
        {
            return exception.Diagnostic.ToString();
        }
        catch (PdfPasswordException exception)
        {
            return exception.Failure.ToString();
        }
        catch (PdfEncryptionNotSupportedException exception)
        {
            return exception.Reason.ToString();
        }
        catch (PdfCertificateException exception)
        {
            return exception.Failure.ToString();
        }

        using (document)
        {
            var text = new System.Text.StringBuilder();
            foreach (PdfPage page in document.Pages)
            {
                text.Append(page.Reference).Append(' ').Append(page.MediaBox).Append('\n');
            }

            long size = document.Trailer.TryGetValue(new CosName("Size"), out CosObject? entry) && entry is CosInteger integer ? integer.Value : 0;
            for (int number = 1; number < Math.Min(size, 2048); number++)
            {
                text.Append(document.Resolve(new CosReference(number, 0))).Append('\n');
            }

            foreach (string diagnostic in document.Diagnostics.Select(static diagnostic => diagnostic.ToString()).Order(StringComparer.Ordinal))
            {
                text.Append(diagnostic).Append('\n');
            }

            return text.ToString();
        }
    }

    /// <summary>
    /// Opens the input as a whole file in lenient mode, saves it in the layout, object numbering and garbage collection the input's
    /// length selects, and reopens the output. Whatever opened must save, and what was saved must open again with the same number of
    /// pages: a full save writes every object the trailer reaches (repaired ones re-serialized, references renumbered), so nothing the
    /// first open could read through the page tree may become unreadable. The input's length also selects the encryption: the
    /// document's own, new AES-256 or AES-GCM with an integrity MAC encryption with an empty user password, or none (issues #180,
    /// #181); either way the output opens without a password, and a MAC written new or kept from a verified one verifies. It also
    /// selects a linearized save (issue #228), which must read as linearized, with hint tables that read.
    /// <see cref="NotSupportedException"/> is the documented outcome for what a save cannot write (data its credentials do not decrypt,
    /// a linearized save of a document without pages, whose page tree lists a page twice, or that carries an integrity MAC).
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5, §7.3.10, §7.6, Annex F; ISO/TS 32003, ISO/TS 32004 (issues #44, #144, #180, #181, #228).</remarks>
    private static void Save(ReadOnlySpan<byte> data)
    {
        using PdfDocument? document = OpenOrNull(data);
        if (document is null)
        {
            return;
        }

        int pages = document.Pages.Count;
        if (data.Length / 12 % 2 == 1)
        {
            SaveIncrementally(document, data, pages);
            return;
        }

        var layout = (PdfCrossReferenceLayout)(data.Length % 3);
        var numbering = (PdfObjectNumbering)(data.Length / 3 % 2);
        bool removeUnreachable = data.Length / 6 % 2 == 1;
        bool linearize = data.Length / 144 % 2 == 1;
        PdfSaveOptions options = new PdfSaveOptions().WithCrossReferenceLayout(layout).WithObjectNumbering(numbering).WithRemoveUnreachableObjects(removeUnreachable).WithLinearize(linearize);
        bool protect = false;
        switch (data.Length / 24 % 3)
        {
            case 1:
                protect = data.Length / 72 % 2 == 1;
                options.WithEncryption(protect
                    ? new PdfEncryptionOptions(null, "owner").WithAlgorithm(PdfEncryptionAlgorithm.Aes256Gcm).WithIntegrityProtection(true)
                    : new PdfEncryptionOptions(null, "owner"));
                break;
            case 2:
                options.WithRemoveEncryption(true);
                break;
            default:
                // The document's own encryption: a MAC it verified is computed again over the saved file (issue #181).
                protect = document.Security is { Integrity: PdfIntegrityStatus.Verified };
                break;
        }

        using var output = new MemoryStream();
        try
        {
            document.Save(output, options);
        }
        catch (NotSupportedException)
        {
            return;
        }

        using PdfDocument saved = PdfDocument.Open(output.ToArray());
        if (saved.Pages.Count != pages)
        {
            throw new InvalidOperationException($"The saved file has {saved.Pages.Count} pages; the input had {pages}.");
        }

        if (linearize && (!saved.IsLinearized || saved.Linearization!.Hints is null))
        {
            throw new InvalidOperationException("A file saved linearized does not read as linearized, or its hint tables do not read.");
        }

        if (protect && saved.Security?.Integrity != PdfIntegrityStatus.Verified)
        {
            throw new InvalidOperationException($"The saved file's integrity MAC is {saved.Security?.Integrity}, not verified.");
        }
    }

    /// <summary>
    /// Saves <paramref name="document"/> (the input, opened) twice as incremental updates, the catalog changed before each and an
    /// object added before the second. Each output must start with the bytes before it (§7.5.6: the original is left intact) and
    /// reopen, with the same number of pages when the input opened without a warning; the document must keep its pages once it reads
    /// from the updated file.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.6 (issue #145).</remarks>
    private static void SaveIncrementally(PdfDocument document, ReadOnlySpan<byte> data, int pages)
    {
        byte[] previous = data.ToArray();
        bool clean = !document.Diagnostics.Any(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        for (int round = 0; round < 2; round++)
        {
            document.Catalog[Names.Lang] = new CosString(round == 0 ? "x"u8 : "y"u8);
            if (round == 1)
            {
                // An integer: a damaged input may hold dangling references to numbers above its Size, and a new object under
                // such a number is what they now reach; an integer is never read as a page.
                document.Catalog[Names.Marker] = document.AddObject(new CosInteger(1));
            }

            using var output = new MemoryStream();
            try
            {
                document.Save(output, new PdfSaveOptions().WithIncrementalUpdate(true));
            }
            catch (NotSupportedException)
            {
                // An expected refusal: among others, a damaged input whose trailer (or an earlier one) has an Encrypt entry that is
                // not an encryption dictionary reads as not encrypted, and an update of it is refused, as is an update of an input
                // whose cross-reference information had to be rebuilt, whose damaged sections the update's Prev would lead back
                // through (issue #620).
                return;
            }

            byte[] written = output.ToArray();
            if (written.Length < previous.Length || !written.AsSpan(0, previous.Length).SequenceEqual(previous))
            {
                throw new InvalidOperationException("An incremental update changed the bytes it was appended to.");
            }

            // A damaged input's old sections stay in the file, and a reader repairs them from where the new chain reaches them,
            // which may read differently from the original's own repair; only a clean input must reopen with the same pages.
            using PdfDocument saved = PdfDocument.Open(written);
            if ((clean && saved.Pages.Count != pages) || document.Pages.Count != pages)
            {
                throw new InvalidOperationException($"The updated file has {saved.Pages.Count} pages; the input had {pages}.");
            }

            previous = written;
        }
    }

    /// <summary>
    /// Decodes the input as a raw stream body with one filter in lenient mode. The output must stay within <paramref name="maxRatio"/>
    /// bytes per input byte (plus one group), the most any encoding of that filter can expand.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.4.2 to §7.4.5.</remarks>
    private static void Filter(IStreamFilter filter, ReadOnlySpan<byte> data, CosDictionary? parameters, long maxRatio)
    {
        var output = new ArrayBufferWriter<byte>();
        filter.Decode(data.ToArray(), output, new FilterContext { Parameters = parameters });
        if (output.WrittenCount > (data.Length * maxRatio) + 8)
        {
            throw new InvalidOperationException($"{filter.Name.Value} decoded {data.Length} bytes to {output.WrittenCount}, more than the encoding allows.");
        }
    }

    /// <summary>
    /// JPXDecode: the input is a JPEG 2000 file or codestream (a whole PDF is read from its first JP2 signature or SOC + SIZ, so
    /// <c>jpx-lossless.pdf</c> seeds it in smoke mode), decoded through the image facet with a 2^16-pixel limit and through the
    /// plain filter path; an odd-length input also asks for the opacity channel (SMaskInData). A decoded image must have the size,
    /// channels and alpha its header declares and exactly Stride x Height bytes (its alpha plane too), and without the opacity
    /// channel the plain path must write those same bytes; decoded again with 1 to 3 resolution levels dropped (issue #362), it
    /// must have the header's size divided by 2^d, rounded up, d no more than asked for nor than the header offers.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.4.9; ITU-T T.800 | ISO/IEC 15444-1 Annexes A to G and I.</remarks>
    private static void Jpx(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("%PDF-"u8))
        {
            int jp2 = data.IndexOf((ReadOnlySpan<byte>)[0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20]);
            int soc = data.IndexOf((ReadOnlySpan<byte>)[0xFF, 0x4F, 0xFF, 0x51]);
            int start = jp2 >= 0 && (soc < 0 || jp2 < soc) ? jp2 : soc;
            if (start < 0)
            {
                return;
            }

            data = data[start..];
        }

        var filter = new JpxDecodeFilter();
        bool wantsAlpha = (data.Length & 1) == 1;
        var context = new ImageFilterContext(new FilterContext { MaxDecodedLength = 1 << 20 }) { MaxPixels = 1 << 16, SoftMaskInData = wantsAlpha ? PdfSoftMaskInData.Alpha : PdfSoftMaskInData.None };
        bool hasHeader = filter.TryReadHeader(data, context, out ImageHeader header);
        byte[] bytes = data.ToArray();
        using DecodedImage? image = filter.DecodeImage(bytes, context);
        if (image is null)
        {
            return;
        }

        if (!hasHeader || (image.Geometry.Width, image.Geometry.Height, image.Geometry.Components, image.Geometry.BitsPerComponent, image.Alpha is not null) != (header.Geometry.Width, header.Geometry.Height, header.Geometry.Components, header.Geometry.BitsPerComponent, header.HasAlpha)
            || image.Samples.Length != (long)image.Stride * image.Geometry.Height
            || (image.Alpha is { } alpha && (alpha.Geometry.Width, alpha.Geometry.Height, alpha.Samples.Length) != (image.Geometry.Width, image.Geometry.Height, alpha.Stride * alpha.Geometry.Height)))
        {
            throw new InvalidOperationException($"JPXDecode made a {image.Geometry.Width} x {image.Geometry.Height} x {image.Geometry.Components} image of {image.Samples.Length} bytes where the header says {header}.");
        }

        // Issue #365: a decode in slices that pauses at every code-block and wavelet level gives the same samples.
        var slicedContext = new ImageFilterContext(new FilterContext { MaxDecodedLength = 1 << 20 }) { MaxPixels = 1 << 16, SoftMaskInData = context.SoftMaskInData };
        using (ImageDecodeJob job = ((ISlicedImageFilter)filter).BeginDecodeImage(bytes, slicedContext))
        {
            while (!job.Continue(0, CancellationToken.None))
            {
            }

            using DecodedImage? sliced = job.Result;
            if (sliced is null || !sliced.Samples.SequenceEqual(image.Samples) || (sliced.Alpha is null) != (image.Alpha is null)
                || (image.Alpha is { } opacity && !opacity.Samples.SequenceEqual(sliced.Alpha!.Samples)))
            {
                throw new InvalidOperationException("JPXDecode in slices decoded other samples than one whole decode.");
            }
        }

        if (wantsAlpha)
        {
            return;
        }

        var output = new ArrayBufferWriter<byte>();
        filter.Decode(bytes, output, new FilterContext { MaxDecodedLength = 1 << 20 });
        if (!output.WrittenSpan.SequenceEqual(image.Samples) && output.WrittenCount != 0)
        {
            throw new InvalidOperationException("JPXDecode's plain filter path wrote other bytes than the image facet decoded.");
        }

        // Issue #362: dropping resolution levels gives the header's size divided by 2^d (rounded up), d at most what it offers.
        int asked = 1 + (data.Length % 3);
        var reducedContext = new ImageFilterContext(new FilterContext { MaxDecodedLength = 1 << 20 }) { MaxPixels = 1 << 16, Reduction = asked };
        using DecodedImage? reduced = filter.DecodeImage(bytes, reducedContext);
        if (reduced is null)
        {
            return;
        }

        int d = reduced.Reduction;
        if (d > Math.Min(asked, header.MaxReduction) || reduced.Geometry.Width != (int)(((long)header.Geometry.Width + (1L << d) - 1) >> d)
            || reduced.Geometry.Height != (int)(((long)header.Geometry.Height + (1L << d) - 1) >> d) || reduced.Geometry.Components != image.Geometry.Components
            || reduced.Samples.Length != (long)reduced.Stride * reduced.Geometry.Height)
        {
            throw new InvalidOperationException($"JPXDecode at reduction {d} (asked {asked}, header {header.MaxReduction}) made a {reduced.Geometry.Width} x {reduced.Geometry.Height} x {reduced.Geometry.Components} image from {header.Geometry.Width} x {header.Geometry.Height}.");
        }
    }

    /// <summary>LZWDecode: the first byte's low bit selects EarlyChange (Table 8); the rest is the stream body.</summary>
    /// <remarks>ISO 32000-2 §7.4.4.2 and §7.4.4.3.</remarks>
    private static void Lzw(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        var parameters = new CosDictionary { [new CosName("EarlyChange")] = new CosInteger(data[0] & 1) };

        // One code (at least 9 bits) expands to at most 4096 bytes.
        Filter(new LzwDecodeFilter(), data[1..], parameters, maxRatio: 4096);
    }

    /// <summary>
    /// The LZW and Flate predictor functions over the input: the first four bytes select Predictor (1, 2, 10 to 15, or an invalid 3),
    /// Colors (1 to 4), BitsPerComponent (1, 2, 4, 8, 16) and Columns (1 to 64, or a power of two up to 2^30 when byte 3 is 192 or
    /// more: rows far longer than the data, issue #48); the rest is the filter's output to undo. The output is never more than twice
    /// the input; when the data holds at least one full row it is whole rows, no more than the input holds, and shorter data yields at
    /// most one partial row.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.4.4.3 Table 8 and §7.4.4.4.</remarks>
    private static void PredictorTarget(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return;
        }

        ReadOnlySpan<int> predictors = [1, 2, 10, 11, 12, 13, 14, 15, 3];
        ReadOnlySpan<int> depths = [1, 2, 4, 8, 16];
        int predictor = predictors[data[0] % predictors.Length];
        int colors = 1 + (data[1] % 4);
        int bitsPerComponent = depths[data[2] % depths.Length];
        long columns = data[3] >= 192 ? 1L << Math.Min(data[3] - 192, 30) : 1 + (data[3] % 64);
        var parameters = new CosDictionary
        {
            [new CosName("Predictor")] = new CosInteger(predictor),
            [new CosName("Colors")] = new CosInteger(colors),
            [new CosName("BitsPerComponent")] = new CosInteger(bitsPerComponent),
            [new CosName("Columns")] = new CosInteger(columns),
        };
        ReadOnlySpan<byte> body = data[4..];
        var output = new ArrayBufferWriter<byte>();
        Predictor.Decode(body, output, new FilterContext { Parameters = parameters });

        if (output.WrittenCount > (2L * body.Length) + 8)
        {
            throw new InvalidOperationException($"Predictor {predictor} with Columns {columns} turned {body.Length} bytes into {output.WrittenCount}.");
        }

        long row = (((long)colors * bitsPerComponent * columns) + 7) / 8;
        if (predictor is 1 or 3)
        {
            return;
        }

        // A PNG row carries one tag byte before its samples. Data shorter than one full row decodes as a single partial row (#48 review fix).
        long fullRow = predictor >= 10 ? row + 1 : row;
        if (fullRow > body.Length)
        {
            if (output.WrittenCount > row)
            {
                throw new InvalidOperationException($"Predictor {predictor} turned {body.Length} bytes, shorter than one row of {row}, into {output.WrittenCount}.");
            }

            return;
        }

        long rowsIn = predictor >= 10 ? (body.Length + row) / (row + 1) : (body.Length + row - 1) / row;
        if (output.WrittenCount % row != 0 || output.WrittenCount > rowsIn * row)
        {
            throw new InvalidOperationException($"Predictor {predictor} turned {body.Length} bytes into {output.WrittenCount}, not whole rows of {row}.");
        }
    }

    /// <summary>
    /// The encoders (issue #142): byte 0 selects ASCIIHex, ASCII85, RunLength, Flate at one of four compression levels, Flate after a
    /// predictor whose Predictor (2, 10 to 15), Colors, BitsPerComponent and Columns come from bytes 1 to 3 (the data is cut to whole
    /// rows), or the chain <c>[/ASCII85Decode /RunLengthDecode /FlateDecode]</c>; the rest is the data. The data is encoded through
    /// the document's encoding pipeline and decoded through the decoding pipeline with the managed defaults in strict mode, which
    /// must give it back exactly and report nothing. Any input is a valid seed.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.4.1 to §7.4.5, §7.4.4.3 Table 8 and §7.4.4.4.</remarks>
    private static void EncodeTarget(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        ReadOnlySpan<int> predictors = [2, 10, 11, 12, 13, 14, 15];
        ReadOnlySpan<int> depths = [1, 2, 4, 8, 16];
        ReadOnlySpan<CompressionLevel> levels = [CompressionLevel.Optimal, CompressionLevel.Fastest, CompressionLevel.NoCompression, CompressionLevel.SmallestSize];
        int mode = data[0] % 10;
        ReadOnlySpan<byte> body = data[1..];
        var dictionary = new CosDictionary();
        switch (mode)
        {
            case 0:
                dictionary[Names.Filter] = new CosName("ASCIIHexDecode");
                break;
            case 1:
                dictionary[Names.Filter] = new CosName("ASCII85Decode");
                break;
            case 2:
                dictionary[Names.Filter] = new CosName("RunLengthDecode");
                break;
            case 3 or 4 or 5 or 6:
                dictionary[Names.Filter] = new CosName("FlateDecode");
                break;
            case 7 or 8:
                if (body.Length < 3)
                {
                    return;
                }

                int colors = 1 + (body[0] % 4);
                int bitsPerComponent = depths[body[1] % depths.Length];
                int columns = 1 + (body[2] % 64);
                int row = ((colors * bitsPerComponent * columns) + 7) / 8;
                dictionary[Names.Filter] = new CosName("FlateDecode");
                dictionary[Names.DecodeParms] = new CosDictionary
                {
                    [new CosName("Predictor")] = new CosInteger(predictors[(body[0] / 4) % predictors.Length]),
                    [new CosName("Colors")] = new CosInteger(colors),
                    [new CosName("BitsPerComponent")] = new CosInteger(bitsPerComponent),
                    [new CosName("Columns")] = new CosInteger(columns),
                };
                body = body[3..];
                body = body[..(body.Length / row * row)];
                break;
            default:
                dictionary[Names.Filter] = new CosArray([new CosName("ASCII85Decode"), new CosName("RunLengthDecode"), new CosName("FlateDecode")]);
                break;
        }

        var encoded = new ArrayBufferWriter<byte>();
        new StreamEncoder(StreamEncoderRegistry.Default, Unresolved).Encode(body, dictionary, encoded, levels[mode % levels.Length]);
        var decoder = new StreamDecoder(ImageCodecRegistry.All, PdfOptions.DefaultMaxDecodedLength, new DiagnosticSink(strict: true), Unresolved);
        ReadOnlyMemory<byte> decoded = decoder.Decode(new CosStream(dictionary, encoded.WrittenSpan.ToArray()));
        if (!decoded.Span.SequenceEqual(body))
        {
            throw new InvalidOperationException($"Encoding {body.Length} bytes in mode {mode} decoded to {decoded.Length} other bytes.");
        }

        static CosObject Unresolved(CosObject? value) => value ?? CosNull.Instance;
    }

    /// <summary>
    /// Decodes the input as linearization hint data: byte 0 gives the page count (1 to 16), bytes 1 and 2 the position of the shared
    /// object table, the rest is the hint stream. Decoding either fails with a reason or yields one entry per page, groups of at
    /// least one object, and never throws.
    /// </summary>
    /// <remarks>ISO 32000-2 F.4.1 to F.4.3.</remarks>
    private static void HintTables(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return;
        }

        int pages = (data[0] & 15) + 1;
        ReadOnlySpan<byte> hints = data[3..];
        int shared = ((data[1] << 8) | data[2]) % hints.Length;
        var layout = new HintTableLayout(HeaderOffset: 0, HintOffset: 100, HintLength: 50, FirstPageObjectNumber: 1, PageCount: pages, FileLength: 1 << 16);

        PdfLinearizationHints? decoded = HintTableReader.Parse(hints, shared, layout, out string? error);

        if ((decoded is null) == (error is null))
        {
            throw new InvalidOperationException("Hint decoding must yield either tables or a reason, not both or neither.");
        }

        if (decoded is not null
            && (decoded.Pages.Count != pages
                || decoded.SharedObjects.Any(group => group.ObjectCount < 1)
                || decoded.Pages.Any(page => page.ObjectCount < 0 || page.Length < 0)))
        {
            throw new InvalidOperationException("Decoded hint tables are inconsistent with the layout.");
        }
    }

    /// <summary>
    /// Scans the input as a damaged file and rebuilds its cross-reference information from the scan, as a lenient open does when the
    /// file's own cannot be read. Every position the scan reports must lie inside the input, in file order, and every rebuilt in-use
    /// entry must point at an object header the scan found.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.4, §7.5.5 and §7.5.7 (repair itself is not specified; issue #41).</remarks>
    private static void Repair(ReadOnlySpan<byte> data)
    {
        var diagnostics = new DiagnosticSink(strict: false);
        var streams = new StreamDecoder(ImageCodecRegistry.All, PdfOptions.DefaultMaxDecodedLength, diagnostics, static value => value ?? CosNull.Instance);
        using PdfSource source = PdfSource.FromMemory(data.ToArray());
        FileHeader header = FileHeader.Locate(source, diagnostics);

        FileScan scan = FileScan.Run(source);
        CrossReference? crossReference = CrossReferenceReconstructor.Reconstruct(source, header, scan, streams, diagnostics);

        IReadOnlyList<long>[] found =
        [
            scan.XrefKeywords, scan.TrailerKeywords, scan.XrefStreamNames, scan.ObjectStreamNames, scan.CatalogNames,
            [.. scan.Objects.Select(static item => item.Offset)],
        ];
        foreach (IReadOnlyList<long> positions in found)
        {
            for (int index = 0; index < positions.Count; index++)
            {
                if (positions[index] < 0 || positions[index] >= data.Length || (index > 0 && positions[index] <= positions[index - 1]))
                {
                    throw new InvalidOperationException($"Scan position {positions[index]} is outside the input or out of order.");
                }
            }
        }

        if (crossReference is null)
        {
            return;
        }

        HashSet<long> headers = [.. scan.Objects.Select(static item => item.Offset)];
        foreach (XrefEntry entry in crossReference.Sections.SelectMany(static section => section.Entries.Values))
        {
            if (entry.Kind == XrefEntryKind.InUse && !headers.Contains(header.Offset + entry.Offset))
            {
                throw new InvalidOperationException($"Rebuilt entry offset {entry.Offset} is not an object header the scan found.");
            }
        }

        if (!crossReference.Trailer.ContainsKey(KnownNames.Root))
        {
            throw new InvalidOperationException("A rebuilt cross-reference has a trailer without Root.");
        }
    }

    /// <summary>
    /// Reads the input as cross-reference stream data: bytes 0 to 2 are the field widths of <c>W</c> (0 to 9, so invalid widths are
    /// tried too), byte 3 selects whether <c>Index</c> is <c>[0 Size]</c> by default or two subsections, the rest is the data. The
    /// section must have at most one entry per whole row of data, never object number 0, and in-use offsets and compressed indexes
    /// that are not negative.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.8.2 Table 17 and §7.5.8.3 Table 18.</remarks>
    private static void XrefStream(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return;
        }

        int[] widths = [data[0] % 10, data[1] % 10, data[2] % 10];
        ReadOnlySpan<byte> rows = data[4..];
        string index = (data[3] & 1) == 0 ? string.Empty : "/Index [0 3 1000 1000000]";
        byte[] head = System.Text.Encoding.ASCII.GetBytes(
            $"7 0 obj\n<< /Type /XRef /Size 1000 {index} /W [{widths[0]} {widths[1]} {widths[2]}] /Length {rows.Length} >>\nstream\n");
        byte[] file = [.. head, .. rows, .. "\nendstream\nendobj\n"u8];
        var diagnostics = new DiagnosticSink(strict: false);
        var streams = new StreamDecoder(ImageCodecRegistry.All, PdfOptions.DefaultMaxDecodedLength, diagnostics, static value => value ?? CosNull.Instance);
        using PdfSource source = PdfSource.FromMemory(file);

        XrefSection? section = XrefStreamReader.Read(source, 0, streams, diagnostics);

        if (section is null)
        {
            return;
        }

        int entryWidth = widths.Sum();
        if (section.Entries.Count > rows.Length / entryWidth
            || section.Entries.ContainsKey(0)
            || section.Entries.Values.Any(entry => entry.Offset < 0 || entry.Generation < 0)
            || section.Trailer.ContainsKey(new CosName("W")))
        {
            throw new InvalidOperationException("The cross-reference stream section is inconsistent with its data.");
        }
    }

    /// <summary>
    /// Reads the input as decoded object stream data: byte 0 is <c>N</c>, byte 1 is <c>First</c> (both modulo the data length plus
    /// one), the rest is the data. Every member the header names is then parsed, at its own index and at a wrong one; none may throw.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.7 Table 16.</remarks>
    private static void ObjectStreamTarget(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2)
        {
            return;
        }

        byte[] body = data[2..].ToArray();
        var diagnostics = new DiagnosticSink(strict: false);
        var reference = new CosReference(1, 0);
        ObjectStream contents = ObjectStream.Read(reference, body, new CosInteger(data[0]), new CosInteger(data[1] % (body.Length + 1)), diagnostics);
        for (int index = 0; index < contents.ObjectNumbers.Count; index++)
        {
            var member = new CosReference(contents.ObjectNumbers[index], 0);
            _ = contents.Parse(member, index, diagnostics);
            _ = contents.Parse(member, index + 1, diagnostics);
        }
    }

    /// <summary>Opens fuzz input, or returns <see langword="null"/> for the documented outcomes (unreadable, password, certificate, unsupported encryption).</summary>
    /// <param name="data">The input.</param>
    /// <param name="engine">The engine to open with (a target's own limits), or <see langword="null"/> for the small limits of <see cref="Names.WholeFileEngine"/>.</param>
    /// <returns>The document, or <see langword="null"/>.</returns>
    internal static PdfDocument? OpenOrNull(ReadOnlySpan<byte> data, PdfEngine? engine = null)
    {
        try
        {
            return (engine ?? Names.WholeFileEngine).Open(data.ToArray());
        }
        catch (DiagnosticException)
        {
            return null;
        }
        catch (PdfPasswordException)
        {
            return null;
        }
        catch (PdfEncryptionNotSupportedException)
        {
            return null;
        }
        catch (PdfCertificateException)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the input as an encrypted file with the corpus owner password <c>owner</c> (so mutations of the encrypted corpus files
    /// get past authentication) and decodes every page's content streams and the Info dictionary's strings. A password or
    /// unsupported-encryption exception is a documented outcome; anything else is a finding. A decoded stream is never longer than
    /// the engine's limit.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6; ISO/TS 32003; ISO/TS 32004.</remarks>
    private static void EncryptedDocument(ReadOnlySpan<byte> data)
    {
        PdfDocument document;
        try
        {
            document = new PdfEngine().Open(data.ToArray(), new PdfPassword("owner"));
        }
        catch (DiagnosticException)
        {
            return;
        }
        catch (PdfPasswordException)
        {
            return;
        }
        catch (PdfEncryptionNotSupportedException)
        {
            return;
        }
        catch (PdfCertificateException)
        {
            return;
        }

        using (document)
        {
            _ = (document.Permissions, document.Security?.Integrity);
            foreach (PdfPage page in document.Pages)
            {
                CosObject contents = document.Resolve(page.Dictionary.TryGetValue(Names.Contents, out CosObject? value) ? value : null);
                IEnumerable<CosObject> streams = contents is CosArray array ? array : [contents];
                foreach (CosObject item in streams)
                {
                    if (document.Resolve(item) is CosStream stream && document.DecodeStream(stream).Length > PdfOptions.DefaultMaxDecodedLength)
                    {
                        throw new InvalidOperationException("A decoded stream exceeds the decoded-length limit.");
                    }
                }
            }

            if (document.Resolve(document.Trailer.TryGetValue(Names.Info, out CosObject? info) ? info : null) is CosDictionary dictionary)
            {
                foreach (KeyValuePair<CosName, CosObject> entry in dictionary)
                {
                    _ = (document.Resolve(entry.Value) as CosString)?.DecodeText();
                }
            }
        }
    }

    /// <summary>
    /// Decrypts the input as a string of object 1 0 with the crypt filter method its first byte selects (RC4, AES-128-CBC with
    /// Algorithm 1's object key, AES-256-CBC, AES-256-GCM) and a fixed key, in lenient mode. The plaintext is never longer than the
    /// ciphertext.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.3 Algorithms 1 and 1.A; ISO/TS 32003 §5.2.</remarks>
    private static void Decrypt(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        (int version, string method) = (data[0] % 4) switch
        {
            0 => (4, "V2"),
            1 => (4, "AESV2"),
            2 => (5, "AESV3"),
            _ => (6, "AESV4"),
        };
        byte[] key = new byte[version == 4 ? 16 : 32];
        key.AsSpan().Fill(0x42);
        var encryption = (CosDictionary)CosObject.Parse(System.Text.Encoding.ASCII.GetBytes(
            $"<< /V {version} /CF << /StdCF << /CFM /{method} >> >> /StmF /StdCF /StrF /StdCF >>"));
        var diagnostics = new DiagnosticSink(strict: false);
        DocumentDecryptor decryptor = DocumentDecryptor.Create(
            encryption, version, new SecurityHandlerResult(key, PdfAccessLevel.User, PdfPermissions.All, -4), diagnostics, value => value ?? CosNull.Instance);
        ReadOnlyMemory<byte> plain = decryptor.Apply(decryptor.Strings, data[1..], new CosReference(1, 0));
        if (plain.Length > data.Length - 1)
        {
            throw new InvalidOperationException($"{plain.Length} bytes of plaintext from {data.Length - 1} bytes of ciphertext.");
        }
    }

    /// <summary>
    /// Compiles the input as a Type 4 program and evaluates it at fixed points. Byte 0 picks m (1 to 4 inputs, Domain [-1 1] each)
    /// and n (1 to 4 outputs, Range [-10 10] each); the rest is the program. Compiling never throws in lenient mode; every output
    /// must lie in the range, and once warm an evaluation must allocate nothing.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.10.5, Annex B.</remarks>
    /// <summary>
    /// Colour spaces (ISO 32000-2 §8.6). The input's first 128 bytes are read as an ICC profile header. An input that starts with
    /// <c>%PDF-</c> is opened as a file and every value of its first page's <c>ColorSpace</c> resources is read (the corpus seed
    /// <c>colorspace-families.pdf</c> mutates into every family); any other input is parsed leniently as one COS object and read as
    /// a colour space. Each space is read completely (every view property) and converted to RGB, gray and CMYK, from floats inside
    /// and outside the component ranges and from bytes: every output must lie in 0..1 and lenient reading must never throw.
    /// </summary>
    private static void ColorSpaceTarget(ReadOnlySpan<byte> data)
    {
        _ = IccProfileHeader.Parse(data);
        if (data.StartsWith("%PDF-"u8))
        {
            using PdfDocument? file = OpenOrNull(data);
            if (file is null || file.Pages.Count == 0
                || file.Pages[0].Resources is not { } resources
                || file.Resolve(resources.GetValueOrDefault(new CosName("ColorSpace"))) is not CosDictionary spaces)
            {
                return;
            }

            foreach (KeyValuePair<CosName, CosObject> entry in spaces)
            {
                ExerciseColorSpace(file, file.GetColorSpace(entry.Value), file.GetDefaultColorSpaces(resources));
            }

            return;
        }

        using PdfDocument document = PdfDocument.Create();
        CosObject value = new CosParser(data, repairs: null).ParseObject();
        ExerciseColorSpace(document, document.GetColorSpace(value), PdfDefaultColorSpaces.None);
    }

    private static void ExerciseColorSpace(PdfDocument document, PdfColorSpace space, PdfDefaultColorSpaces defaults)
    {
        int count = space.ComponentCount;
        _ = (space.Family, space.MinimumVersion, space.GetDefaultDecode(8), space.GetInitialColor());
        for (int i = 0; i < count; i++)
        {
            _ = space.GetComponentRange(i);
        }

        switch (space)
        {
            case PdfCalGrayColorSpace gray:
                _ = (gray.WhitePoint, gray.BlackPoint, gray.Gamma);
                break;
            case PdfCalRgbColorSpace rgb:
                _ = (rgb.WhitePoint, rgb.BlackPoint, rgb.Gamma.Count, rgb.Matrix.Count);
                break;
            case PdfLabColorSpace lab:
                _ = (lab.WhitePoint, lab.Range.Count);
                break;
            case PdfIccBasedColorSpace icc:
                _ = (icc.ProfileHeader?.IsSupportedForPdf, icc.Alternate, icc.Range.Count, icc.Metadata, icc.DeclaredComponentCount);
                break;
            case PdfIndexedColorSpace indexed:
                _ = (indexed.Base, indexed.HighValue, indexed.GetLookup().Length);
                break;
            case PdfSeparationColorSpace separation:
                _ = (separation.ColorantName, separation.IsAll, separation.IsNone, separation.Alternate, separation.TintTransform);
                break;
            case PdfDeviceNColorSpace deviceN:
                _ = (deviceN.ColorantNames.Count, deviceN.AreAllNone, deviceN.Alternate, deviceN.TintTransform);
                if (deviceN.Attributes is { } attributes)
                {
                    _ = (attributes.Subtype, attributes.Colorants.Count, attributes.Process?.ColorSpace, attributes.Process?.Components.Count);
                    _ = (attributes.MixingHints?.Solidities.Count, attributes.MixingHints?.PrintingOrder.Count, attributes.MixingHints?.DotGain.Count);
                }

                break;
            case PdfPatternColorSpace pattern:
                _ = pattern.Underlying;
                break;
        }

        int inputs = Math.Min(count, 64);
        float[] components = new float[3 * Math.Max(inputs, 1)];
        float[] points = [-1e30f, 0.5f, 300f];
        for (int c = 0; c < 3; c++)
        {
            components.AsSpan(c * Math.Max(inputs, 1), Math.Max(inputs, 1)).Fill(points[c]);
        }

        byte[] samples = new byte[3 * Math.Max(inputs, 1)];
        new Random(count).NextBytes(samples);
        foreach (DeviceColorModel target in new[] { DeviceColorModel.Rgb, DeviceColorModel.Gray, DeviceColorModel.Cmyk })
        {
            PdfColorConverter converter = document.GetColorConverter(space, new ColorConversion { Target = target }, defaults);
            if (converter.InputCount != count)
            {
                throw new InvalidOperationException($"A converter takes {converter.InputCount} components for a space of {count}.");
            }

            if (count > 64)
            {
                continue;
            }

            float[] colors = new float[3 * converter.OutputCount];
            converter.Convert(components, colors, 3);
            foreach (float value in colors)
            {
                if (!(value >= 0 && value <= 1))
                {
                    throw new InvalidOperationException($"A {space.Family} colour converted to {value}, outside 0..1.");
                }
            }

            converter.Convert(samples, new byte[3 * converter.OutputCount], 3);
        }
    }

    private static void FunctionType4(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        int inputs = 1 + (data[0] % 4);
        int outputs = 1 + ((data[0] >> 2) % 4);
        var dictionary = new CosDictionary
        {
            [new CosName("FunctionType")] = new CosInteger(4),
            [new CosName("Domain")] = Pairs(inputs, -1, 1),
            [new CosName("Range")] = Pairs(outputs, -10, 10),
        };
        EvaluateFunction(new CosStream(dictionary, data[1..].ToArray()), inputs, outputs, -10, 10);
    }

    /// <summary>
    /// Builds a Type 0 function from the input and evaluates it at fixed points. Byte 0 picks m (1 to 3) and n (1 to 4), byte 1
    /// BitsPerSample (one of the eight, or 3 or 5), Order (1 or 3) and whether Encode reverses the first input, bytes 2 to 4 the Size
    /// of each input (1 to 8); the rest is the sample data, as short or long as it comes. Every output must lie in the Range [0 1].
    /// </summary>
    /// <remarks>ISO 32000-2 §7.10.2.</remarks>
    private static void FunctionSampled(ReadOnlySpan<byte> data)
    {
        if (data.Length < 5)
        {
            return;
        }

        int[] widths = [1, 2, 4, 8, 12, 16, 24, 32, 3, 5];
        int inputs = 1 + (data[0] % 3);
        int outputs = 1 + ((data[0] >> 2) % 4);
        var size = new CosArray();
        for (int i = 0; i < inputs; i++)
        {
            size.Add(new CosInteger(1 + (data[2 + i] % 8)));
        }

        var dictionary = new CosDictionary
        {
            [new CosName("FunctionType")] = new CosInteger(0),
            [new CosName("Domain")] = Pairs(inputs, -1, 1),
            [new CosName("Range")] = Pairs(outputs, 0, 1),
            [new CosName("Size")] = size,
            [new CosName("BitsPerSample")] = new CosInteger(widths[data[1] % widths.Length]),
            [new CosName("Order")] = new CosInteger((data[1] & 0x10) != 0 ? 3 : 1),
        };
        if ((data[1] & 0x20) != 0)
        {
            var encode = Pairs(inputs, 0, 1);
            encode[0] = new CosInteger(1 + (data[2] % 8));
            encode[1] = new CosInteger(0);
            dictionary[new CosName("Encode")] = encode;
        }

        EvaluateFunction(new CosStream(dictionary, data[5..].ToArray()), inputs, outputs, 0, 1);
    }

    private static CosArray Pairs(int count, int low, int high)
    {
        var pairs = new CosArray();
        for (int i = 0; i < count; i++)
        {
            pairs.Add(new CosInteger(low));
            pairs.Add(new CosInteger(high));
        }

        return pairs;
    }

    /// <summary>Evaluates a function at inputs below, inside and above its domain; checks the outputs and that warm evaluations allocate nothing.</summary>
    private static void EvaluateFunction(CosStream stream, int inputs, int outputs, double low, double high)
    {
        using PdfDocument document = PdfDocument.Create();
        PdfFunction function = document.GetFunction(stream) ?? throw new InvalidOperationException("A function stream was not seen as a function.");
        if (function.IsValid && (function.InputCount != inputs || function.OutputCount != outputs))
        {
            throw new InvalidOperationException($"A valid function has {function.InputCount} inputs and {function.OutputCount} outputs; the dictionary says {inputs} and {outputs}.");
        }

        float[] points = [-2f, -1f, -0.5f, 0f, 0.3f, 1f, 2f, float.NaN];
        Span<float> input = stackalloc float[inputs];
        Span<float> output = stackalloc float[outputs];
        long allocated = long.MaxValue;
        for (int round = 0; round < 3 && allocated != 0; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (float point in points)
            {
                input.Fill(point);
                input[0] = -point;
                function.Evaluate(input, output);
                foreach (float value in output[..function.OutputCount])
                {
                    if (!(value >= low && value <= high))
                    {
                        throw new InvalidOperationException($"Output {value} is outside the range [{low} {high}].");
                    }
                }
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        if (allocated != 0)
        {
            throw new InvalidOperationException($"Evaluating allocated {allocated} bytes in every round.");
        }
    }

    /// <summary>Parses the input as a DER-encoded PDF MAC token (a CMS AuthenticatedData) and checks its structure.</summary>
    /// <remarks>ISO/TS 32004 §6.2-6.3; RFC 5652 §9.</remarks>
    private static void MacToken(ReadOnlySpan<byte> data) => _ = IntegrityVerifier.TryParseToken(data.ToArray(), out _);

    /// <summary>
    /// Tokenizes the whole input. Every token must lie inside the input and start at or after the previous one's end, and the lexer
    /// must reach the end of input.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.2.</remarks>
    private static void Lexer(ReadOnlySpan<byte> data)
    {
        var lexer = new CosLexer(data);
        int previousEnd = 0;
        while (true)
        {
            CosToken token = lexer.Next();
            if (token.Start < previousEnd || token.Length < 0 || token.End > data.Length)
            {
                throw new InvalidOperationException($"Token {token} lies outside the input of {data.Length} bytes or before the previous token's end {previousEnd}.");
            }

            if (token.Kind == CosTokenKind.EndOfInput)
            {
                return;
            }

            if (token.Length == 0)
            {
                throw new InvalidOperationException($"Token {token} is empty; the lexer would not make progress.");
            }

            previousEnd = token.End;
        }
    }

    /// <summary>
    /// Reads the input as decoded content: operator by operator, with operands. Every operator's ranges must lie inside the input,
    /// after the previous operator, with a keyword of one byte or more (so the reader always progresses), and every operand,
    /// nested ones included, must be readable.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.8.2 (issue #55).</remarks>
    private static void ContentLexer(ReadOnlySpan<byte> data)
    {
        var arena = new OperandArena();
        var reader = new ContentReader(data, arena);
        int previousEnd = 0;
        while (reader.Next(out ReadOperator op))
        {
            if (op.Start > op.KeywordStart || op.KeywordStart < previousEnd || op.KeywordLength < 1 || op.KeywordStart + op.KeywordLength > op.End
                || op.End > data.Length || op.DataStart < 0 || op.DataLength < 0 || op.DataStart + op.DataLength > data.Length)
            {
                throw new InvalidOperationException($"Operator {op} lies outside the input of {data.Length} bytes or before the previous end {previousEnd}.");
            }

            _ = Walk(arena.Operands);
            arena.Clear();
            previousEnd = op.KeywordStart + op.KeywordLength;
        }
    }

    private static double Walk(ContentOperands operands)
    {
        double sum = 0;
        foreach (ContentOperand operand in operands)
        {
            sum += operand.Number + operand.Bytes.Length + Walk(operand.Items);
        }

        return sum;
    }

    /// <summary>
    /// Runs the input as a page's decoded content through the interpreter with a processor that asks for every event and checks
    /// what it receives: path verbs and points agree, clip handles resolve and chain back to the initial clip, the state stack is
    /// balanced at the end of the run. Lenient mode: no exception may escape. Each call runs in a new empty document, so no
    /// diagnostic or cache carries over and <c>--run</c> replays a finding exactly.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.8.2, §8.4, §8.5 (issue #55).</remarks>
    private static void ContentInterpreterTarget(ReadOnlySpan<byte> data)
    {
        using PdfDocument document = PdfDocument.Create();
        ContentInterpreter.RunBytes(data, document, new CheckingProcessor(), ContentInterpreter.DefaultOptions);
    }

    /// <summary>
    /// Parses the input as a sequence of objects in lenient mode, the way a reader scans a file body, then checks the round-trip
    /// property for each object: what <see cref="CosObject.WriteTo"/> writes parses back, with no repair, to an equal object. Also
    /// runs the strict public <see cref="CosObject.TryParse"/> over the whole input, which must not throw.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.3.</remarks>
    private static void ObjectParser(ReadOnlySpan<byte> data)
    {
        _ = CosObject.TryParse(data, out _);

        var parser = new CosParser(data, repairs: null);
        while (!parser.IsAtEnd())
        {
            int start = parser.Position;
            CosObject parsed = parser.ParseObject();
            if (parser.Position <= start)
            {
                throw new InvalidOperationException($"The parser did not advance past offset {start}.");
            }

            CheckRoundTrip(parsed);
        }
    }

    private static void CheckRoundTrip(CosObject parsed)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        parsed.WriteTo(buffer);

        var repairs = new CosRepairLog();
        var reparser = new CosParser(buffer.WrittenSpan, repairs);
        CosObject reparsed = reparser.ParseObject();
        reparser.ExpectEndOfInput();
        if (repairs.First is { } repair)
        {
            throw new InvalidOperationException($"Writing {parsed.GetType().Name} produced syntax that needs a repair: {repair}.");
        }

        if (!CosObject.DeepEquals(parsed, reparsed))
        {
            throw new InvalidOperationException($"Writing and reparsing a {parsed.GetType().Name} changed it: {parsed} became {reparsed}.");
        }
    }

    /// <summary>
    /// Reads every document-level entry of issue #69 (version, extensions, requirements, layout, mode, viewer preferences, language,
    /// page labels of every page, Info, XMP packet, resolved properties, file identifier): none may throw in lenient mode.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.7.2, §7.12, §12.2, §12.4.2, §12.11, §14.3, §14.4.</remarks>
    private static void ReadCatalogEssentials(PdfDocument document)
    {
        _ = (document.HeaderVersion, document.CatalogVersion, document.PageLayout, document.PageMode, document.Language);
        foreach (PdfDeveloperExtension extension in document.Extensions)
        {
            _ = (extension.BaseVersion, extension.ExtensionLevel, extension.Url, extension.ExtensionRevision);
        }

        foreach (PdfRequirement requirement in document.Requirements)
        {
            _ = (requirement.RequirementType, requirement.Version, requirement.Penalty);
            foreach (PdfRequirementHandler handler in requirement.Handlers)
            {
                _ = (handler.HandlerType, handler.Script);
            }
        }

        if (document.ViewerPreferences is { } preferences)
        {
            _ = (preferences.HideToolbar, preferences.HideMenubar, preferences.HideWindowUI, preferences.FitWindow, preferences.CenterWindow);
            _ = (preferences.DisplayDocTitle, preferences.NonFullScreenPageMode, preferences.Direction, preferences.ViewArea, preferences.ViewClip);
            _ = (preferences.PrintArea, preferences.PrintClip, preferences.PrintScaling, preferences.Duplex, preferences.PickTrayByPdfSize);
            _ = (preferences.PrintPageRange, preferences.NumCopies, preferences.Enforce);
        }

        if (document.PageLabels is { } labels)
        {
            // A label is its range's prefix (any length, Table 161) and a number of at most MaxNumeralLength characters.
            IReadOnlyList<string> all = labels.GetLabels();
            int longestPrefix = labels.Ranges.Select(range => range.Prefix.Length).DefaultIfEmpty(0).Max();
            if (all.Count != document.Pages.Count || all.Any(label => label.Length > longestPrefix + PdfPageLabelRange.MaxNumeralLength))
            {
                throw new InvalidOperationException("Page labels must give one bounded label per page.");
            }

            foreach (PdfPageLabelRange range in labels.Ranges)
            {
                _ = (range.Style, range.Prefix, range.FirstNumber);
            }
        }

        if (document.Information is { } info)
        {
            _ = (info.Title, info.Author, info.Subject, info.Keywords, info.Creator, info.Producer, info.CreationDate, info.ModificationDate, info.Trapped);
        }

        if (document.Metadata?.Packet is { } packet)
        {
            WalkPacket(packet);
        }

        PdfDocumentProperties properties = document.Properties;
        _ = (properties.Title, properties.Author, properties.Subject, properties.Keywords, properties.Creator, properties.Producer);
        _ = (properties.CreationDate, properties.ModificationDate, document.FileIdentifier);
    }

    /// <summary>
    /// Reads the input as an XMP packet (ISO 16684-1 §7) through the reader the document uses. The packet is null exactly when an
    /// Error diagnostic says why; a readable packet's every property, item, field and qualifier, and every typed getter, must read.
    /// The XML reader must refuse document type declarations, so no input can expand entities or fetch anything.
    /// </summary>
    private static void Xmp(ReadOnlySpan<byte> data)
    {
        // Whole corpus files are the smoke seeds: start at a packet when the input holds one, so mutations reach the XML.
        int packet = data.IndexOf("<?xpacket"u8);
        XmpSlice(data);
        if (packet > 0)
        {
            XmpSlice(data[packet..]);
        }
    }

    private static void XmpSlice(ReadOnlySpan<byte> data)
    {
        var errors = new List<string>();
        XmpPacket? packet = XmpPacketReader.Read(data, (code, severity, _) =>
        {
            if (severity == DiagnosticSeverity.Error)
            {
                errors.Add(code.Name);
            }
        });
        if ((packet is null) != (errors.Count > 0))
        {
            throw new InvalidOperationException($"An XMP packet must be null exactly when an error is reported; errors: {string.Join(", ", errors)}.");
        }

        if (XmpPacket.TryParse(data, out XmpPacket? again) != packet is not null || (again?.Properties.Count ?? 0) != (packet?.Properties.Count ?? 0))
        {
            throw new InvalidOperationException("TryParse must agree with the document's reader.");
        }

        if (packet is not null)
        {
            WalkPacket(packet);
            RewritePacket(packet);
        }
    }

    /// <summary>
    /// Writes a readable packet back (issue #162, ISO 16684-1 §7): the writer must not throw, and the written packet must read
    /// with no diagnostic at all into the same data model, less the properties named in the RDF or XML namespace, which are syntax.
    /// </summary>
    private static void RewritePacket(XmpPacket packet)
    {
        byte[] written = XmpPacketWriter.Write(packet.Properties, packet.About ?? string.Empty);
        var reported = new List<string>();
        XmpPacket? reread = XmpPacketReader.Read(written, (code, _, _) => reported.Add(code.Name));
        if (reread is null || reported.Count > 0)
        {
            throw new InvalidOperationException($"A written XMP packet must read cleanly; reported: {string.Join(", ", reported)}.");
        }

        string expected = string.Join("\n", packet.Properties.Where(XmpPacketWriter.IsProperty).Select(DescribeXmp));
        string actual = string.Join("\n", reread.Properties.Select(DescribeXmp));
        if (expected != actual || (packet.About ?? string.Empty) != reread.About)
        {
            throw new InvalidOperationException($"A written XMP packet must read back the same properties.\nExpected:\n{expected}\nActual:\n{actual}");
        }
    }

    private static string DescribeXmp(XmpProperty property) =>
        $"{property.NamespaceName}|{property.Name}|{property.Kind}|{property.Value}|{property.Language}"
        + $"[{string.Join(",", property.Items.Select(DescribeXmp))}]"
        + $"{{{string.Join(",", property.Fields.Where(XmpPacketWriter.IsProperty).Select(DescribeXmp))}}}"
        + $"({string.Join(",", property.Qualifiers.Where(XmpPacketWriter.IsProperty).Select(DescribeXmp))})";

    private static void WalkPacket(XmpPacket packet)
    {
        _ = (packet.About, packet.Title, packet.Description, packet.Creators, packet.Subjects, packet.Format, packet.CreateDate, packet.ModifyDate);
        _ = (packet.MetadataDate, packet.CreatorTool, packet.Producer, packet.Keywords, packet.PdfVersion, packet.Trapped, packet.PdfAPart);
        _ = (packet.PdfAConformance, packet.PdfUAPart, packet.DocumentId, packet.InstanceId);
        var pending = new Stack<XmpProperty>(packet.Properties);
        while (pending.TryPop(out XmpProperty? property))
        {
            if ((property.Kind == XmpPropertyKind.Simple) != (property.Value is not null))
            {
                throw new InvalidOperationException($"Only a simple XMP property has a value: {property.Name} is {property.Kind}.");
            }

            foreach (XmpProperty child in property.Items.Concat(property.Fields).Concat(property.Qualifiers))
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>
    /// Reads the input as a date (ISO 32000-2 §7.9.4 and ISO 16684-1 §8.2.1.2), as Latin-1 text; neither parser may throw, a parsed
    /// date keeps the text it was read from, and an offset beyond what <see cref="DateTimeOffset"/> holds keeps the instant in UTC.
    /// </summary>
    private static void PdfDateTarget(ReadOnlySpan<byte> data)
    {
        string text = System.Text.Encoding.Latin1.GetString(data);
        DateParseOutcome outcome = PdfDate.Parse(text, out PdfDate date);
        if ((outcome != DateParseOutcome.Unreadable) != PdfDate.TryParse(text, out _))
        {
            throw new InvalidOperationException("PdfDate.TryParse must agree with the outcome of parsing.");
        }

        if (outcome != DateParseOutcome.Unreadable
            && (date.Text != text || Math.Abs(date.Value.Offset.TotalHours) > 14 || date.UtcOffsetMinutes is < -(23 * 60) - 59 or > (23 * 60) + 59))
        {
            throw new InvalidOperationException($"Date {text} parsed inconsistently: {date.Value:O}, offset {date.UtcOffsetMinutes}.");
        }

        if (XmpDate.TryParse(text, out XmpDate xmp) && xmp.Text != text)
        {
            throw new InvalidOperationException("An XMP date must keep its text.");
        }
    }

    /// <summary>A source over another that says it is not local, so the document reads it as it reads a remote file (issue #208).</summary>
    private sealed class RemoteLikeSource(PdfSource inner) : PdfSource
    {
        public override long Length => inner.Length;

        public override bool IsLocal => false;

        public override int Read(long offset, Span<byte> destination) => inner.Read(offset, destination);

        public override ReadOnlyMemory<byte> GetWindow(long offset, int minimumLength) => inner.GetWindow(offset, minimumLength);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

/// <summary>A processor for the content targets: asks for every event and throws when what it receives is inconsistent.</summary>
internal sealed class CheckingProcessor : ContentProcessor
{
    private int _saves;

    public override void BeginRun(ContentContext context) => _saves = 0;

    public override void SaveState(ContentContext context) => _saves++;

    public override void RestoreState(ContentContext context) => _saves--;

    public override void EndRun(ContentContext context)
    {
        if (_saves != 0 || context.StateDepth != 0)
        {
            throw new InvalidOperationException($"The state stack is unbalanced at the end of the run: {_saves} saves, depth {context.StateDepth}.");
        }
    }

    public override void PaintPath(in PathEvent path, ContentContext context)
    {
        Check(path.Path);

        // Pattern fills (issue #79): resolve the pattern and run tiling cells a few levels deep (deeper nesting is exponential work).
        PdfColor color = context.State.FillColor;
        if (context.GetPattern(color) is PdfTilingPattern && context.Depth < 3)
        {
            int depth = context.StateDepth;
            context.RunPatternCell(color, this);
            Check(path.Path);
            if (context.StateDepth != depth)
            {
                throw new InvalidOperationException("A pattern cell changed the state depth of the paint that ran it.");
            }
        }
    }

    public override void PaintShading(in ShadingEvent shading, ContentContext context)
    {
        // Mesh shadings decode on first access (issue #79): every triangle names a vertex.
        if (shading.Model is PdfTriangleMeshShading mesh)
        {
            foreach (int vertex in mesh.Triangles)
            {
                if ((uint)vertex >= (uint)mesh.VertexCount)
                {
                    throw new InvalidOperationException("A mesh triangle names a vertex that was not decoded.");
                }
            }
        }
        else if (shading.Model is PdfPatchMeshShading patches && patches.ControlPoints.Length != patches.PatchCount * 16)
        {
            throw new InvalidOperationException("A patch mesh does not have 16 control points per patch.");
        }
    }

    public override void IntersectClip(in ClipEvent clip, ContentContext context)
    {
        Check(clip.Path);
        if (context.State.ClipHandle != clip.Handle || clip.ParentHandle >= clip.Handle)
        {
            throw new InvalidOperationException($"Clip {clip.Handle} (parent {clip.ParentHandle}) is not the state's clip {context.State.ClipHandle}.");
        }

        int steps = 0;
        for (int handle = clip.Handle; handle != 0; handle = context.GetClip(handle).ParentHandle)
        {
            if (++steps > clip.Handle)
            {
                throw new InvalidOperationException($"Clip {clip.Handle} does not chain back to the initial clip.");
            }
        }
    }

    private static void Check(PathView path)
    {
        int points = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            points += verb switch
            {
                PathVerb.MoveTo or PathVerb.LineTo => 1,
                PathVerb.QuadTo => 2,
                PathVerb.CubicTo => 3,
                _ => 0,
            };
        }

        if (points != path.Points.Length || (path.Verbs.Length > 0 && path.Verbs[0] != PathVerb.MoveTo))
        {
            throw new InvalidOperationException($"A path with {path.Verbs.Length} verbs has {path.Points.Length} points, expected {points}, or does not start with a moveto.");
        }
    }
}
