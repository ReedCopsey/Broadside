using System.Buffers.Binary;
using System.Globalization;
using Broadside.Diagnostics;
using Broadside.Objects;
using Broadside.Tests.Document;
using Broadside.TestSupport;

namespace Broadside.Fonts.Standard14.Tests;

/// <summary>
/// Issue #669: <see cref="PdfDocument.EmbedFonts()"/> embeds the non-embedded simple fonts of an existing document as subsets of
/// the programs the font resolvers draw them with, without a PDF/A conversion. Only programs in the repository (the Standard 14
/// package's Liberation and Foxit fonts) are used, never the machine's fonts, so results match on every OS.
/// </summary>
public sealed class FontEmbeddingTests
{
    private static readonly CosName Font = new("Font");

    private static PdfOptions Standard14 => new PdfOptions().UseStandard14Fonts().UseSystemFontResolver(null);

    private static PdfOptions NoFonts => new PdfOptions().UseSystemFontResolver(null);

    [Theory]
    [InlineData("text-standard14.pdf")]
    [InlineData("text-standard14-symbol.pdf")]
    [InlineData("text-nonembedded-substitute.pdf")]
    public void Corpus_fonts_are_embedded_with_the_standard_14_package_and_extract_and_place_the_same_text_after_a_round_trip(string file)
    {
        byte[] source = File.ReadAllBytes(Path.Combine(Corpus.Directory, file));
        using PdfDocument document = PdfDocument.Open(source, Standard14);
        Text.TextPage before = document.Pages[0].ExtractText();

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.True(embedding.IsComplete, string.Join("; ", embedding.NotEmbedded));
        Assert.NotEmpty(embedding.Embedded);
        Assert.All(embedding.Embedded, entry => Assert.Matches(@"^\S+ \((TrueType|CFF) subset of \S+, \d+ glyphs?\)$", entry));
        byte[] saved = Save(document);
        using PdfDocument reopened = PdfDocument.Open(saved, NoFonts);
        AssertEveryFontEmbedded(reopened, 0);
        Text.TextPage after = reopened.Pages[0].ExtractText();
        Assert.Equal(before.Text, after.Text);
        Assert.Equal(before.Glyphs.Count, after.Glyphs.Count);
        for (int i = 0; i < before.Glyphs.Count; i++)
        {
            // The text keeps its positions: the replacement's widths are the font's, or its program's where they differ by less
            // than a thousandth of the text size.
            Assert.Equal(before.Glyphs[i].Origin.X, after.Glyphs[i].Origin.X, tolerance: 0.05);
            Assert.Equal(before.Glyphs[i].Origin.Y, after.Glyphs[i].Origin.Y, tolerance: 0.001);
        }
    }

    [Fact]
    public void Helvetica_is_reported_as_a_TrueType_subset_of_Liberation_Sans_with_its_glyph_count()
    {
        using PdfDocument document = PdfDocument.Open(Pages(["BT /F1 12 Tf 72 700 Td (Hello) Tj ET"], ["/F1 5 0 R"], [Helvetica]), Standard14);

        PdfFontEmbedding embedding = document.EmbedFonts();

        // H, e, l, o: four distinct glyphs.
        Assert.Equal(["Helvetica (TrueType subset of LiberationSans, 4 glyphs)"], embedding.Embedded);
        Assert.Empty(embedding.NotEmbedded);
        Assert.DoesNotContain(document.Diagnostics, diagnostic => diagnostic.Code == FontDiagnostics.FontNotEmbeddable.Name);
    }

    [Fact]
    public void A_font_a_resolver_supplies_a_TrueType_program_for_is_embedded()
    {
        ReadOnlyMemory<byte> serif = Standard14FontResolver.GetProgram(Standard14Font.TimesRoman);
        PdfOptions options = new PdfOptions().UseSystemFontResolver(new OneFontResolver("Georgia", serif));
        using PdfDocument document = PdfDocument.Open(Pages(["BT /F1 16 Tf 72 620 Td (Georgia stands in) Tj ET"], ["/F1 5 0 R"], [GeorgiaFont("Georgia stands in", 6), GeorgiaDescriptor]), options);
        string before = document.Pages[0].ExtractText().Text;

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.True(embedding.IsComplete, string.Join("; ", embedding.NotEmbedded));
        Assert.StartsWith("Georgia (TrueType subset of Georgia, ", embedding.Embedded.Single(), StringComparison.Ordinal);
        using PdfDocument reopened = PdfDocument.Open(Save(document), NoFonts);
        AssertEveryFontEmbedded(reopened, 0);
        Assert.Equal(before, reopened.Pages[0].ExtractText().Text);
    }

    [Fact]
    public void A_font_no_resolver_has_a_program_for_is_reported_with_the_options_to_configure()
    {
        using PdfDocument document = PdfDocument.Open(Pages(["BT /F1 12 Tf 72 700 Td (Hello) Tj ET"], ["/F1 5 0 R"], [Helvetica]), NoFonts);

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.False(embedding.IsComplete);
        Assert.Empty(embedding.Embedded);
        string reason = Assert.Single(embedding.NotEmbedded);
        Assert.StartsWith("Helvetica: no font resolver supplied a program", reason, StringComparison.Ordinal);
        Assert.Contains("UseStandard14Fonts", reason, StringComparison.Ordinal);
        Diagnostic diagnostic = Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == FontDiagnostics.FontNotEmbeddable.Name);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.False(document.GetFont(PageFonts(document, 0)[new CosName("F1")])!.IsEmbedded);
    }

    [Fact]
    public void A_program_whose_fsType_restricts_embedding_is_reported()
    {
        byte[] restricted = Standard14FontResolver.GetProgram(Standard14Font.TimesRoman).ToArray();
        SetFsType(restricted, 0x0002);
        string text = "Georgia stands in";
        PdfOptions options = new PdfOptions().UseSystemFontResolver(new OneFontResolver("Georgia", restricted));
        using PdfDocument document = PdfDocument.Open(Pages([$"BT /F1 16 Tf 72 620 Td ({text}) Tj ET"], ["/F1 5 0 R"], [GeorgiaFont(text, 6), GeorgiaDescriptor]), options);

        PdfFontEmbedding embedding = document.EmbedFonts();

        string reason = Assert.Single(embedding.NotEmbedded);
        Assert.StartsWith("Georgia: its program Georgia cannot be embedded: its OS/2 fsType is 2", reason, StringComparison.Ordinal);
        Assert.Empty(embedding.Embedded);
    }

    [Fact]
    public void A_Type_1_substitute_program_is_reported()
    {
        byte[] type1 = Type1TestFonts.FromCff(Standard14FontResolver.GetProgram(Standard14Font.Symbol));
        PdfOptions options = new PdfOptions().UseSystemFontResolver(new OneFontResolver("OldSymbol", type1));
        using PdfDocument document = PdfDocument.Open(
            Pages(
                ["BT /F1 12 Tf 72 700 Td (abc) Tj ET"],
                ["/F1 5 0 R"],
                [
                    "<< /Type /Font /Subtype /Type1 /BaseFont /OldSymbol /FirstChar 97 /LastChar 99 /Widths [631 549 549] /FontDescriptor 6 0 R >>",
                    "<< /Type /FontDescriptor /FontName /OldSymbol /Flags 4 /FontBBox [-180 -293 1090 1010] /ItalicAngle 0 /Ascent 1010 /Descent -293 /CapHeight 673 /StemV 85 >>",
                ]),
            options);

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.Contains("is a Type 1 program", Assert.Single(embedding.NotEmbedded), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_fonts_of_the_pages_in_scope_are_embedded()
    {
        using PdfDocument document = PdfDocument.Open(
            Pages(["BT /F1 12 Tf 72 700 Td (One) Tj ET", "BT /F2 12 Tf 72 700 Td (Two) Tj ET"], ["/F1 7 0 R", "/F2 8 0 R"], [Helvetica, Times]),
            Standard14);

        PdfFontEmbedding embedding = document.EmbedFonts(new PdfFontEmbeddingOptions().WithPages(1..));

        Assert.StartsWith("Times-Roman (TrueType subset of LiberationSerif, ", embedding.Embedded.Single(), StringComparison.Ordinal);
        Assert.False(document.GetFont(PageFonts(document, 0)[new CosName("F1")])!.IsEmbedded);
        Assert.IsType<PdfType0Font>(document.GetFont(PageFonts(document, 1)[new CosName("F2")]));
    }

    [Fact]
    public void A_font_two_pages_share_is_converted_once_with_the_glyphs_of_both()
    {
        using PdfDocument document = PdfDocument.Open(
            Pages(["BT /F1 12 Tf 72 700 Td (AB) Tj ET", "BT /F1 12 Tf 72 700 Td (CD) Tj ET"], ["/F1 7 0 R", "/F1 7 0 R"], [Helvetica]),
            Standard14);

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.Equal(["Helvetica (TrueType subset of LiberationSans, 4 glyphs)"], embedding.Embedded);
        CosObject first = PageFonts(document, 0)[new CosName("F1")], second = PageFonts(document, 1)[new CosName("F1")];
        Assert.Equal(first, second);
        using PdfDocument reopened = PdfDocument.Open(Save(document), NoFonts);
        Assert.Equal("AB", reopened.Pages[0].ExtractText().Text);
        Assert.Equal("CD", reopened.Pages[1].ExtractText().Text);
    }

    [Fact]
    public void A_shared_font_scoped_to_one_page_keeps_the_glyphs_the_other_page_shows_through_a_shared_resource_dictionary()
    {
        // Both pages draw with one resource dictionary: retargeting it for page 1 changes page 2's font too.
        using PdfDocument document = PdfDocument.Open(
            new TestPdf().Build(
            [
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources 7 0 R /Contents 5 0 R >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources 7 0 R /Contents 6 0 R >>",
                Content("BT /F1 12 Tf 72 700 Td (AB) Tj ET"),
                Content("BT /F1 12 Tf 72 700 Td (XY) Tj ET"),
                "<< /Font << /F1 8 0 R >> >>",
                Helvetica,
            ]),
            Standard14);

        PdfFontEmbedding embedding = document.EmbedFonts(new PdfFontEmbeddingOptions().WithPages(0..1));

        Assert.Equal(["Helvetica (TrueType subset of LiberationSans, 4 glyphs)"], embedding.Embedded);
        using PdfDocument reopened = PdfDocument.Open(Save(document), NoFonts);
        Assert.Equal("XY", reopened.Pages[1].ExtractText().Text);
    }

    [Fact]
    public void Fonts_named_after_a_standard_14_font_are_left_out_without_a_report_when_the_options_say_so()
    {
        ReadOnlyMemory<byte> serif = Standard14FontResolver.GetProgram(Standard14Font.TimesRoman);
        PdfOptions options = new PdfOptions().UseStandard14Fonts().UseSystemFontResolver(new OneFontResolver("Georgia", serif));
        using PdfDocument document = PdfDocument.Open(
            Pages(["BT /F1 12 Tf 72 700 Td (Hi) Tj /F2 16 Tf (Georgia stands in) Tj ET"], ["/F1 5 0 R /F2 6 0 R"], [Helvetica, GeorgiaFont("Georgia stands in", 7), GeorgiaDescriptor]),
            options);

        PdfFontEmbedding embedding = document.EmbedFonts(new PdfFontEmbeddingOptions().WithStandard14(false));

        Assert.True(embedding.IsComplete);
        Assert.StartsWith("Georgia ", embedding.Embedded.Single(), StringComparison.Ordinal);
        Assert.False(document.GetFont(PageFonts(document, 0)[new CosName("F1")])!.IsEmbedded);
    }

    [Fact]
    public void Fonts_of_annotation_appearances_forms_and_invisible_text_are_in_scope()
    {
        using PdfDocument document = PdfDocument.Open(
            new TestPdf().Build(
            [
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 7 0 R >> /XObject << /X1 6 0 R >> >> /Contents 4 0 R /Annots [5 0 R] >>",
                Content("BT 3 Tr /F1 12 Tf 72 700 Td (Hidden) Tj ET /X1 Do"),
                "<< /Type /Annot /Subtype /FreeText /Rect [72 400 272 420] /F 4 /DA (/F1 12 Tf) /AP << /N 9 0 R >> >>",
                "<< /Type /XObject /Subtype /Form /BBox [0 0 200 20] /Resources << /Font << /F2 8 0 R >> >> /Length 33 >>\nstream\nBT /F2 12 Tf 0 5 Td (Form) Tj ET\nendstream",
                Helvetica,
                Times,
                "<< /Type /XObject /Subtype /Form /BBox [0 0 200 20] /Resources << /Font << /F3 10 0 R >> >> /Length 33 >>\nstream\nBT /F3 12 Tf 0 5 Td (Note) Tj ET\nendstream",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>",
            ]),
            Standard14);

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.True(embedding.IsComplete, string.Join("; ", embedding.NotEmbedded));
        Assert.Equal(["Courier", "Helvetica", "Times-Roman"], embedding.Embedded.Select(entry => entry[..entry.IndexOf(' ', StringComparison.Ordinal)]).Order(StringComparer.Ordinal));
        using PdfDocument reopened = PdfDocument.Open(Save(document), NoFonts);
        Assert.Contains("Hidden", reopened.Pages[0].ExtractText().Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Strict_mode_throws_for_a_font_it_cannot_embed_and_leaves_the_document_as_it_was()
    {
        // Times is embeddable through the package; a symbolic font is never given a text font in its place, so it is not.
        byte[] source = Pages(["BT /F1 12 Tf 72 700 Td (Hi) Tj /F2 12 Tf (Yo) Tj ET"], ["/F1 5 0 R /F2 6 0 R"], [Times, "<< /Type /Font /Subtype /TrueType /BaseFont /MyPictograms /FirstChar 89 /LastChar 111 /Widths [600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600 600] /FontDescriptor 7 0 R >>", "<< /Type /FontDescriptor /FontName /MyPictograms /Flags 4 /FontBBox [0 0 1000 1000] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 >>"]);
        using PdfDocument document = PdfDocument.Open(source, new PdfOptions().UseStandard14Fonts().UseSystemFontResolver(null).UseStrict());
        CosObject before = PageFonts(document, 0)[new CosName("F1")];

        DiagnosticException exception = Assert.Throws<DiagnosticException>(() => document.EmbedFonts());

        Assert.Equal(FontDiagnostics.FontNotEmbeddable.Name, exception.Diagnostic.Code);
        Assert.Equal(before, PageFonts(document, 0)[new CosName("F1")]);
        Assert.False(document.GetFont(before)!.IsEmbedded);
    }

    [Fact]
    public void Pages_outside_the_document_are_refused()
    {
        using PdfDocument document = PdfDocument.Open(Pages(["BT /F1 12 Tf (A) Tj ET"], ["/F1 5 0 R"], [Helvetica]), Standard14);

        Assert.Throws<ArgumentOutOfRangeException>(() => document.EmbedFonts(new PdfFontEmbeddingOptions().WithPages(0..3)));
        Assert.Throws<ArgumentNullException>(() => document.EmbedFonts(null!));
    }

    private const string Helvetica = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";

    private const string Times = "<< /Type /Font /Subtype /Type1 /BaseFont /Times-Roman /Encoding /WinAnsiEncoding >>";

    private const string GeorgiaDescriptor = "<< /Type /FontDescriptor /FontName /Georgia /Flags 34 /FontBBox [-200 -250 1200 900] /ItalicAngle 0 /Ascent 900 /Descent -250 /CapHeight 700 /StemV 80 >>";

    private static string Content(string content) => $"<< /Length {content.Length} >>\nstream\n{content}\nendstream";

    /// <summary>
    /// Pages drawing <paramref name="contents"/> with the font resources <paramref name="fonts"/>: objects 3 and up are the pages, then
    /// their content streams, then <paramref name="extra"/>.
    /// </summary>
    private static byte[] Pages(string[] contents, string[] fonts, string[] extra)
    {
        int count = contents.Length;
        string kids = string.Join(' ', Enumerable.Range(3, count).Select(number => $"{number} 0 R"));
        return new TestPdf().Build(
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{kids}] /Count {count} >>",
            .. Enumerable.Range(0, count).Select(index => $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << {fonts[index]} >> >> /Contents {3 + count + index} 0 R >>"),
            .. contents.Select(Content),
            .. extra,
        ]);
    }

    private static CosDictionary PageFonts(PdfDocument document, int page) => (CosDictionary)document.Resolve(document.Pages[page].Resources![Font]);

    private static void AssertEveryFontEmbedded(PdfDocument document, int page)
    {
        foreach ((CosName name, CosObject value) in PageFonts(document, page))
        {
            PdfFont font = document.GetFont(value)!;
            Assert.True(font is PdfType0Font composite ? composite.DescendantFont!.IsEmbedded : font.IsEmbedded, $"{name.Value} ({font.BaseFont}) is not embedded");
        }
    }

    private static byte[] Save(PdfDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream, new PdfSaveOptions { RemoveUnreachableObjects = true });
        return stream.ToArray();
    }

    /// <summary>A TrueType font dictionary for "Georgia", whose widths are Liberation Serif's (the stand-in's) for the characters of <paramref name="text"/>.</summary>
    private static string GeorgiaFont(string text, int descriptor)
    {
        using PdfDocument measuring = PdfDocument.Create();
        PdfCanvasFont font = measuring.EmbedTrueTypeFont(Standard14FontResolver.GetProgram(Standard14Font.TimesRoman));
        char first = text.Min(), last = text.Max();
        IEnumerable<string> widths = Enumerable.Range(first, last - first + 1)
            .Select(code => text.Contains((char)code, StringComparison.Ordinal) ? font.MeasureWidth([(char)code], 1000).ToString("0.###", CultureInfo.InvariantCulture) : "0");
        return string.Create(CultureInfo.InvariantCulture, $"<< /Type /Font /Subtype /TrueType /BaseFont /Georgia /Encoding /WinAnsiEncoding /FirstChar {(int)first} /LastChar {(int)last} /Widths [{string.Join(' ', widths)}] /FontDescriptor {descriptor} 0 R >>");
    }

    /// <summary>Sets the <c>OS/2</c> <c>fsType</c> of a TrueType program in place (the table checksum is not checked).</summary>
    private static void SetFsType(byte[] program, ushort fsType)
    {
        int tables = BinaryPrimitives.ReadUInt16BigEndian(program.AsSpan(4));
        for (int i = 0; i < tables; i++)
        {
            int record = 12 + (16 * i);
            if (program.AsSpan(record, 4).SequenceEqual("OS/2"u8))
            {
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(record + 8));
                BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(offset + 8), fsType);
                return;
            }
        }

        throw new InvalidOperationException("The program has no OS/2 table.");
    }

    /// <summary>A font resolver standing in for the machine's fonts: one program, for one name.</summary>
    private sealed class OneFontResolver(string name, ReadOnlyMemory<byte> program) : IFontResolver
    {
        public FontResolution? ResolveFont(FontQuery query) =>
            query.PostScriptName == name ? new FontResolution(program, name, FontMatchKind.Exact) : null;
    }
}
