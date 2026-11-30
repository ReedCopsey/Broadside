using Broadside.Objects;
using Broadside.Tests.Document;
using Broadside.TestSupport;

namespace Broadside.Fonts.Standard14.Tests;

/// <summary>
/// Issue #768: <see cref="PdfDocument.EmbedFonts()"/> embeds a Type 0 font whose CIDFont is not embedded, from the program its
/// substitute resolves to, keyed by the font's own CIDs and keeping its CMap and widths. The font here is Adobe-Identity under
/// <c>Identity-H</c> with a ToUnicode CMap, so its CIDs reach the substitute's glyphs through their text; the programs are the
/// Standard 14 package's Liberation Sans and a CFF program made from it. ISO 32000-2 §9.7.4, §9.7.6, §9.9.2 and §9.10.3.
/// </summary>
public sealed class CompositeFontEmbeddingTests
{
    private const string Shown = "Hi!";

    private static ReadOnlyMemory<byte> Sans => Standard14FontResolver.GetProgram(Standard14Font.Helvetica);

    [Fact]
    public void A_TrueType_substitute_becomes_a_CIDFontType2_whose_CIDToGIDMap_keeps_the_fonts_CIDs_widths_and_text()
    {
        using PdfDocument document = PdfDocument.Open(Document(Shown), Options(Sans));
        Text.TextPage before = document.Pages[0].ExtractText();

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.True(embedding.IsComplete, string.Join("; ", embedding.NotEmbedded));
        Assert.Equal(["Arial-Identity (TrueType subset of LiberationSans, 3 glyphs)"], embedding.Embedded);
        using PdfDocument reopened = PdfDocument.Open(Save(document), new PdfOptions().UseSystemFontResolver(null));
        PdfType0Font font = Assert.IsType<PdfType0Font>(reopened.Pages[0].GetFont("F1"));
        Assert.Equal("Identity-H", font.Encoding.Name);
        PdfCidFontType2 cidFont = Assert.IsType<PdfCidFontType2>(font.DescendantFont);
        Assert.True(cidFont.IsEmbedded);
        Assert.Matches(@"^[A-Z]{6}\+ArialMT$", cidFont.BaseFont);
        Assert.Equal([600, 500, 700], new[] { 1, 2, 3 }.Select(cid => cidFont.GetWidth(cid)));
        int[] glyphs = [.. new[] { 1, 2, 3 }.Select(cid => cidFont.GetGlyphId(cid))];
        Assert.Equal(3, glyphs.Where(glyph => glyph > 0).Distinct().Count());
        Text.TextPage after = reopened.Pages[0].ExtractText();
        Assert.Equal(before.Text, after.Text);
        Assert.Equal(Shown, after.Text.Trim());
        Assert.Equal(before.Glyphs.Select(glyph => glyph.Origin.X), after.Glyphs.Select(glyph => glyph.Origin.X));
    }

    [Fact]
    public void A_CFF_substitute_becomes_a_CIDFontType0_whose_charset_keys_its_glyphs_by_the_fonts_CIDs()
    {
        byte[] program = CffTestFonts.OpenType(Sans);
        using PdfDocument document = PdfDocument.Open(Document(Shown), Options(program));

        PdfFontEmbedding embedding = document.EmbedFonts();

        Assert.True(embedding.IsComplete, string.Join("; ", embedding.NotEmbedded));
        Assert.Equal(["Arial-Identity (OpenType CFF subset of LiberationSans, 3 glyphs)"], embedding.Embedded);
        using PdfDocument reopened = PdfDocument.Open(Save(document), new PdfOptions().UseSystemFontResolver(null));
        PdfType0Font font = Assert.IsType<PdfType0Font>(reopened.Pages[0].GetFont("F1"));
        PdfCidFontType0 cidFont = Assert.IsType<PdfCidFontType0>(font.DescendantFont);
        Assert.True(cidFont.IsEmbedded);
        CosDictionary descriptor = (CosDictionary)reopened.Resolve(cidFont.Dictionary[new CosName("FontDescriptor")]);
        var fontFile = (CosStream)reopened.Resolve(descriptor[new CosName("FontFile3")]);
        Assert.Equal(new CosName("CIDFontType0C"), fontFile.Dictionary[new CosName("Subtype")]);
        Assert.False(cidFont.Dictionary.ContainsKey(new CosName("CIDToGIDMap")));
        int[] glyphs = [.. new[] { 1, 2, 3 }.Select(cid => cidFont.GetGlyphId(cid))];
        Assert.Equal(3, glyphs.Where(glyph => glyph > 0).Distinct().Count());
        Assert.Equal(Shown, reopened.Pages[0].ExtractText().Text.Trim());
    }

    [Fact]
    public void A_font_without_a_program_or_whose_program_lacks_a_shown_glyph_is_left_and_reported()
    {
        using PdfDocument none = PdfDocument.Open(Document(Shown), new PdfOptions().UseSystemFontResolver(null));
        Assert.StartsWith("Arial-Identity: no font resolver supplied a program", Assert.Single(none.EmbedFonts().NotEmbedded), StringComparison.Ordinal);

        // CID 3 shows U+4E00, which Liberation Sans has no glyph for.
        using PdfDocument missing = PdfDocument.Open(Document("Hi一"), Options(Sans));
        PdfFontEmbedding embedding = missing.EmbedFonts();
        Assert.Equal(["Arial-Identity: its program LiberationSans has no glyph for the code <0003> the text shows"], embedding.NotEmbedded);
        Assert.False(Assert.IsType<PdfType0Font>(missing.Pages[0].GetFont("F1")).DescendantFont!.IsEmbedded);
    }

    private static PdfOptions Options(ReadOnlyMemory<byte> program) => new PdfOptions().UseSystemFontResolver(new FamilyResolver(program));

    /// <summary>A page showing CIDs 1 to 3 in an Adobe-Identity CIDFontType2 that is not embedded, whose ToUnicode maps them to <paramref name="text"/>.</summary>
    private static byte[] Document(string text)
    {
        string mappings = string.Concat(text.Select((ch, index) => $"<{index + 1:X4}> <{(int)ch:X4}>\n"));
        string toUnicode = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n"
            + $"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n{text.Length} beginbfchar\n{mappings}endbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend";
        const string content = "BT /F1 24 Tf 72 700 Td <000100020003> Tj ET";
        return new TestPdf().Build(
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type0 /BaseFont /Arial-Identity /Encoding /Identity-H /DescendantFonts [6 0 R] /ToUnicode 8 0 R >>",
            "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /ArialMT /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor 7 0 R /DW 1000 /W [1 [600 500 700]] >>",
            "<< /Type /FontDescriptor /FontName /ArialMT /Flags 32 /FontBBox [0 -200 1000 900] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 >>",
            $"<< /Length {toUnicode.Length} >>\nstream\n{toUnicode}\nendstream",
        ]);
    }

    private static byte[] Save(PdfDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream, new PdfSaveOptions { RemoveUnreachableObjects = true });
        return stream.ToArray();
    }

    /// <summary>Supplies one program for ArialMT as a family match, so its CIDs reach the program's glyphs through their text.</summary>
    private sealed class FamilyResolver(ReadOnlyMemory<byte> program) : IFontResolver
    {
        public FontResolution? ResolveFont(FontQuery query) =>
            query.PostScriptName == "ArialMT" ? new FontResolution(program, "LiberationSans", FontMatchKind.Family) : null;
    }
}
