using System.Text;
using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Fonts.TrueType;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.TestSupport;

namespace Broadside.Tests.Writing;

/// <summary>
/// A full save that merges font subsets (<see cref="PdfSaveOptions.MergeFontSubsets"/>, issue #731): Type 0 fonts over subsets of
/// one TrueType program are written as one font whose program holds every glyph they show, and fonts that cannot merge are left alone
/// with a diagnostic. ISO 32000-2 §9.9.2, §9.7.4 and §9.10.3.
/// </summary>
public sealed class FontSubsetMergeTests
{
    private static readonly CosName Resources = new("Resources");
    private static readonly CosName Font = new("Font");

    [Fact]
    public void Subsets_from_merged_documents_become_one_font_that_draws_and_extracts_every_page_as_before()
    {
        byte[] program = Program();
        using PdfDocument first = PdfDocument.Open(Show(program, "ABC"));
        using PdfDocument second = PdfDocument.Open(Show(program, "CDE"));
        using PdfDocument combined = PdfDocument.Merge(first, second);

        byte[] plain = Save(combined, new PdfSaveOptions());
        byte[] merged = Save(combined, Merging());

        Assert.True(merged.Length < plain.Length, $"Merged {merged.Length} bytes, not merged {plain.Length}.");
        AssertQpdfCheck(merged);
        using PdfDocument reopened = PdfDocument.Open(merged);
        Assert.Equal(FontReference(reopened, 0), FontReference(reopened, 1));
        Assert.Equal("ABC", reopened.Pages[0].ExtractText().Text);
        Assert.Equal("CDE", reopened.Pages[1].ExtractText().Text);

        // Every glyph either page shows draws its original outline from the merged program; a CID is the original glyph id.
        FontProgram original = new TrueTypeFontProgramParser().Parse(program, new FontProgramContext())!;
        PdfCidFont descendant = Assert.IsType<PdfType0Font>(reopened.Pages[1].ExtractText().Glyphs[0].Font).DescendantFont!;
        foreach (int cid in (int[])[1, 2, 3, 4, 5])
        {
            Assert.Equal(Outline(original, cid), Outline(descendant.Program!, descendant.GetGlyphId(cid)));
        }

        // Every glyph advances as before: the merged W array gives each CID the width its own font gave it.
        for (int index = 0; index < 2; index++)
        {
            Assert.Equal(Geometry(combined, index), Geometry(reopened, index));
        }

        // .notdef, A to E and the component C is built from.
        Assert.Equal(7, descendant.Program!.GlyphCount);
        Assert.DoesNotContain(reopened.Diagnostics, diagnostic => diagnostic.Severity != DiagnosticSeverity.Information);
        Diagnostic diagnostic = Assert.Single(combined.Diagnostics, item => item.Code == SavingDiagnostics.FontSubsetsMerged.Name);
        Assert.Contains("2 font subset(s) into 1 font(s)", diagnostic.Message, StringComparison.Ordinal);

        // The document itself is unchanged: each page keeps its own font.
        Assert.NotEqual(FontReference(combined, 0), FontReference(combined, 1));
    }

    [Theory]
    [InlineData(PdfCrossReferenceLayout.Table, PdfObjectNumbering.Automatic, false, false)]
    [InlineData(PdfCrossReferenceLayout.StreamWithObjectStreams, PdfObjectNumbering.Automatic, false, true)]
    [InlineData(PdfCrossReferenceLayout.Table, PdfObjectNumbering.Compact, false, false)]
    [InlineData(PdfCrossReferenceLayout.Table, PdfObjectNumbering.Automatic, true, true)]
    public void Three_subsets_merge_in_every_layout_and_with_duplicate_merging(PdfCrossReferenceLayout layout, PdfObjectNumbering numbering, bool linearize, bool duplicates)
    {
        byte[] program = Program();
        using PdfDocument first = PdfDocument.Open(Show(program, "AB"));
        using PdfDocument second = PdfDocument.Open(Show(program, "DE"));
        using PdfDocument third = PdfDocument.Open(Show(program, "EA"));
        using PdfDocument combined = PdfDocument.Merge(first, second, third);
        PdfSaveOptions Options() => new PdfSaveOptions().WithCrossReferenceLayout(layout).WithObjectNumbering(numbering).WithLinearize(linearize).WithMergeDuplicateObjects(duplicates);

        byte[] plain = Save(combined, Options());
        byte[] merged = Save(combined, Options().WithMergeFontSubsets(true));

        Assert.True(merged.Length < plain.Length, $"Merged {merged.Length} bytes, not merged {plain.Length}.");
        AssertQpdfCheck(merged);
        using PdfDocument reopened = PdfDocument.Open(merged);
        Assert.Single(Enumerable.Range(0, 3).Select(index => FontReference(reopened, index)).Distinct());
        Assert.Equal(["AB", "DE", "EA"], reopened.Pages.Select(page => page.ExtractText().Text));
        Assert.Empty(reopened.Diagnostics);
        if (linearize)
        {
            (int exitCode, string output) = ExternalTool.Run("qpdf", merged, "--check-linearization");
            Assert.True(exitCode == 0, output);
        }
    }

    [Fact]
    public void Subsets_with_an_Identity_map_merge_into_a_program_whose_glyph_ids_are_the_CIDs()
    {
        // Two sparse subsets that keep the original glyph ids, blank where a glyph was left out: A and C (with C's components B
        // and glyph 6), then C and E.
        byte[] program = Program();
        using PdfDocument document = PdfDocument.Create();
        document.Pages.Add(document.Pages[0].MediaBox);
        CosReference left = AddType0(document, "AAAAAA+BroadsideTest", Program(blank: [4, 5]), map: null, [1, 3], "AC");
        CosReference right = AddType0(document, "BBBBBB+BroadsideTest", Program(blank: [1, 4]), map: null, [3, 5], "CE");
        ShowCids(document, 0, left, [1, 3]);
        ShowCids(document, 1, right, [3, 5]);

        byte[] merged = Save(document, Merging());

        using PdfDocument reopened = PdfDocument.Open(merged);
        Assert.Equal(left, FontReference(reopened, 0));
        Assert.Equal(left, FontReference(reopened, 1));
        Assert.Equal("AC", reopened.Pages[0].ExtractText().Text);
        Assert.Equal("CE", reopened.Pages[1].ExtractText().Text);
        PdfCidFont descendant = Assert.IsType<PdfType0Font>(reopened.Pages[1].ExtractText().Glyphs[0].Font).DescendantFont!;
        var cidFont = descendant.Dictionary;
        Assert.Equal(new CosName("Identity"), cidFont[new CosName("CIDToGIDMap")]);
        FontProgram original = new TrueTypeFontProgramParser().Parse(program, new FontProgramContext())!;
        foreach (int cid in (int[])[1, 3, 5])
        {
            Assert.Equal(cid, descendant.GetGlyphId(cid));
            Assert.Equal(Outline(original, cid), Outline(descendant.Program!, cid));
        }

        AssertQpdfCheck(merged);
    }

    [Fact]
    public void A_subset_whose_glyph_for_a_shared_CID_differs_is_left_alone_with_a_diagnostic()
    {
        using PdfDocument first = PdfDocument.Open(Show(Program(), "AC"));
        using PdfDocument second = PdfDocument.Open(Show(Program(differentC: true), "CE"));
        using PdfDocument combined = PdfDocument.Merge(first, second);

        using PdfDocument reopened = PdfDocument.Open(Save(combined, Merging()));

        Assert.NotEqual(FontReference(reopened, 0), FontReference(reopened, 1));
        Diagnostic diagnostic = Assert.Single(combined.Diagnostics, item => item.Code == SavingDiagnostics.FontSubsetNotMerged.Name);
        Assert.Contains("CID 3 has another outline", diagnostic.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(combined.Diagnostics, item => item.Code == SavingDiagnostics.FontSubsetsMerged.Name);
    }

    [Fact]
    public void A_subset_whose_width_for_a_shared_CID_differs_is_left_alone()
    {
        using PdfDocument document = PdfDocument.Create();
        document.Pages.Add(document.Pages[0].MediaBox);
        CosReference left = AddType0(document, "AAAAAA+BroadsideTest", Program(blank: [4, 5]), map: null, [1, 3], "AC");
        CosReference right = AddType0(document, "BBBBBB+BroadsideTest", Program(blank: [1, 4]), map: null, [3, 5], "CE", width: 640);
        ShowCids(document, 0, left, [1, 3]);
        ShowCids(document, 1, right, [3, 5]);

        using PdfDocument reopened = PdfDocument.Open(Save(document, Merging()));

        Assert.Equal(right, FontReference(reopened, 1));
        Diagnostic diagnostic = Assert.Single(document.Diagnostics, item => item.Code == SavingDiagnostics.FontSubsetNotMerged.Name);
        Assert.Contains("CID 3 has the width 640", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_subset_whose_text_for_a_shared_CID_differs_is_left_alone()
    {
        using PdfDocument document = PdfDocument.Create();
        document.Pages.Add(document.Pages[0].MediaBox);
        CosReference left = AddType0(document, "AAAAAA+BroadsideTest", Program(blank: [4, 5]), map: null, [1, 3], "AC");
        CosReference right = AddType0(document, "BBBBBB+BroadsideTest", Program(blank: [1, 4]), map: null, [3, 5], "XE");
        ShowCids(document, 0, left, [1, 3]);
        ShowCids(document, 1, right, [3, 5]);

        using PdfDocument reopened = PdfDocument.Open(Save(document, Merging()));

        Assert.Equal(right, FontReference(reopened, 1));
        Diagnostic diagnostic = Assert.Single(document.Diagnostics, item => item.Code == SavingDiagnostics.FontSubsetNotMerged.Name);
        Assert.Contains("CID 3 maps to other text", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Simple_and_Type_3_fonts_that_share_a_name_are_left_alone_naming_why()
    {
        using PdfDocument document = PdfDocument.Create();
        CosReference simple = document.AddObject(new CosDictionary
        {
            [KnownNames.Type] = Font,
            [new CosName("Subtype")] = new CosName("TrueType"),
            [new CosName("BaseFont")] = new CosName("AAAAAA+Shared"),
        });
        CosReference type3 = document.AddObject(new CosDictionary
        {
            [KnownNames.Type] = Font,
            [new CosName("Subtype")] = new CosName("Type3"),
            [new CosName("BaseFont")] = new CosName("BBBBBB+Shared"),
        });
        document.Pages[0].Dictionary[Resources] = new CosDictionary { [Font] = new CosDictionary { [new CosName("F1")] = simple, [new CosName("F2")] = type3 } };

        _ = Save(document, Merging());

        Diagnostic[] refusals = [.. document.Diagnostics.Where(item => item.Code == SavingDiagnostics.FontSubsetNotMerged.Name)];
        Assert.Equal(2, refusals.Length);
        Assert.Contains("simple font (/TrueType)", refusals[0].Message, StringComparison.Ordinal);
        Assert.Contains("Type 3 font", refusals[1].Message, StringComparison.Ordinal);
        Assert.All(refusals, refusal => Assert.Equal(DiagnosticSeverity.Information, refusal.Severity));
    }

    [Fact]
    public void Nothing_merges_without_the_option_and_an_incremental_save_refuses_it()
    {
        byte[] program = Program();
        using PdfDocument first = PdfDocument.Open(Show(program, "AB"));
        using PdfDocument second = PdfDocument.Open(Show(program, "DE"));
        using PdfDocument combined = PdfDocument.Merge(first, second);

        using (PdfDocument reopened = PdfDocument.Open(Save(combined, new PdfSaveOptions())))
        {
            Assert.NotEqual(FontReference(reopened, 0), FontReference(reopened, 1));
        }

        Assert.DoesNotContain(combined.Diagnostics, item => item.Code.StartsWith("FontSubset", StringComparison.Ordinal));
        using PdfDocument opened = PdfDocument.Open(Save(combined, new PdfSaveOptions()));
        using var output = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => opened.Save(output, Merging().WithIncrementalUpdate(true)));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void The_duplicate_font_subsets_corpus_file_merges_to_one_font_and_shrinks()
    {
        byte[] original = Corpus.Bytes("duplicate-font-subsets.pdf");
        using PdfDocument document = PdfDocument.Open(original);
        string[] texts = [.. document.Pages.Select(page => page.ExtractText().Text)];

        byte[] merged = Save(document, Merging().WithUpdateModificationDate(false));

        Assert.True(merged.Length < original.Length, $"Merged {merged.Length} bytes, the corpus file {original.Length}.");
        AssertQpdfCheck(merged);
        using PdfDocument reopened = PdfDocument.Open(merged);
        Assert.Single(Enumerable.Range(0, reopened.Pages.Count).Select(index => FontReference(reopened, index)).Distinct());
        Assert.Equal(texts, reopened.Pages.Select(page => page.ExtractText().Text));
        Assert.Empty(reopened.Diagnostics);
    }

    private static PdfSaveOptions Merging() => new PdfSaveOptions().WithMergeFontSubsets(true);

    /// <summary>The reference of the one font in a page's resources.</summary>
    private static CosObject FontReference(PdfDocument document, int page)
    {
        var resources = (CosDictionary)document.Resolve(document.Pages[page].Dictionary[Resources]);
        var fonts = (CosDictionary)document.Resolve(resources[Font]);
        return Assert.Single(fonts.Values);
    }

    /// <summary>Each glyph a page shows: its code, origin and advance.</summary>
    private static string Geometry(PdfDocument document, int page) => string.Join(
        ' ',
        document.Pages[page].ExtractText().Glyphs.Select(glyph => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{glyph.CharacterCode}@{glyph.Origin.X:F3},{glyph.Origin.Y:F3}+{glyph.Advance.X:F3}")));

    /// <summary>A one-page document that shows <paramref name="text"/> in a subset of <paramref name="program"/>, saved.</summary>
    private static byte[] Show(byte[] program, string text)
    {
        using PdfDocument document = PdfDocument.Create();
        PdfCanvasFont font = document.EmbedTrueTypeFont(program);
        using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            canvas.BeginText();
            canvas.SetFont(font, 20);
            canvas.MoveText(72, 700);
            canvas.ShowText(text);
            canvas.EndText();
        }

        return Save(document, new PdfSaveOptions().WithUpdateModificationDate(false));
    }

    /// <summary>
    /// Seven glyphs: 0 .notdef; 1 to 5 'A' to 'E' (3, 'C', a composite of 6 and 2); 6 a rectangle no character maps to. With
    /// <paramref name="differentC"/>, 'C' is a plain rectangle instead; the descriptions of <paramref name="blank"/> are left empty,
    /// as a subset that keeps the original glyph ids writes them.
    /// </summary>
    private static byte[] Program(bool differentC = false, params int[] blank)
    {
        var builder = new TrueTypeBuilder
        {
            Cmap = TrueTypeBuilder.CmapTable((3, 1, TrueTypeBuilder.Format4((65, 69, -64)))),
            Metrics = [(500, 50), (600, 50), (600, 100), (700, 100), (500, 60), (550, 60), (300, 0)],
        };
        builder.Glyphs.AddRange(
        [
            TrueTypeBuilder.Rectangle(50, 0, 450, 700),
            TrueTypeBuilder.Rectangle(50, 0, 550, 700),
            TrueTypeBuilder.Rectangle(100, 0, 500, 600),
            differentC
                ? TrueTypeBuilder.Rectangle(100, 0, 600, 300)
                : TrueTypeBuilder.Composite((100, 0, 650, 700), (0x0003, 6, 0, 0, []), (0x0003, 2, 50, 100, [])),
            TrueTypeBuilder.Rectangle(60, 0, 440, 700),
            TrueTypeBuilder.Rectangle(60, 0, 490, 500),
            TrueTypeBuilder.Rectangle(0, 0, 300, 300),
        ]);
        foreach (int glyph in blank)
        {
            builder.Glyphs[glyph] = [];
        }

        return builder.Build();
    }

    /// <summary>
    /// Adds a Type 0 font (Identity-H) over a CIDFontType2 with <paramref name="program"/>, an Identity or stream <c>CIDToGIDMap</c>,
    /// a <c>W</c> entry for each of <paramref name="cids"/> (<paramref name="width"/> for CID 3) and a ToUnicode CMap mapping each
    /// to the matching character of <paramref name="text"/>.
    /// </summary>
    private static CosReference AddType0(PdfDocument document, string name, byte[] program, byte[]? map, int[] cids, string text, int width = 700)
    {
        CosReference fontFile = document.AddObject(new CosStream(new CosDictionary { [new CosName("Length1")] = new CosInteger(program.Length) }, program));
        CosReference descriptor = document.AddObject(new CosDictionary
        {
            [KnownNames.Type] = new CosName("FontDescriptor"),
            [new CosName("FontName")] = new CosName(name),
            [new CosName("Flags")] = new CosInteger(32),
            [new CosName("FontBBox")] = new CosArray([new CosInteger(0), new CosInteger(0), new CosInteger(700), new CosInteger(700)]),
            [new CosName("ItalicAngle")] = new CosInteger(0),
            [new CosName("Ascent")] = new CosInteger(800),
            [new CosName("Descent")] = new CosInteger(-200),
            [new CosName("CapHeight")] = new CosInteger(700),
            [new CosName("StemV")] = new CosInteger(80),
            [new CosName("FontFile2")] = fontFile,
        });
        var widths = new CosArray();
        foreach (int cid in cids)
        {
            widths.Add(new CosInteger(cid));
            widths.Add(new CosArray([new CosInteger(cid == 3 ? width : 500 + (cid * 10))]));
        }

        var descendant = new CosDictionary
        {
            [KnownNames.Type] = Font,
            [new CosName("Subtype")] = new CosName("CIDFontType2"),
            [new CosName("BaseFont")] = new CosName(name),
            [new CosName("CIDSystemInfo")] = new CosDictionary
            {
                [new CosName("Registry")] = new CosString("Adobe"u8),
                [new CosName("Ordering")] = new CosString("Identity"u8),
                [new CosName("Supplement")] = new CosInteger(0),
            },
            [new CosName("FontDescriptor")] = descriptor,
            [new CosName("W")] = widths,
            [new CosName("CIDToGIDMap")] = map is null ? new CosName("Identity") : document.AddObject(new CosStream(new CosDictionary(), map)),
        };
        var cmap = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CMapName /Test-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        cmap.Append(System.Globalization.CultureInfo.InvariantCulture, $"{cids.Length} beginbfchar\n");
        for (int index = 0; index < cids.Length; index++)
        {
            cmap.Append(System.Globalization.CultureInfo.InvariantCulture, $"<{cids[index]:X4}> <{(int)text[index]:X4}>\n");
        }

        cmap.Append("endbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        CosReference toUnicode = document.AddObject(new CosStream(new CosDictionary(), Encoding.ASCII.GetBytes(cmap.ToString())));
        return document.AddObject(new CosDictionary
        {
            [KnownNames.Type] = Font,
            [new CosName("Subtype")] = new CosName("Type0"),
            [new CosName("BaseFont")] = new CosName(name),
            [new CosName("Encoding")] = new CosName("Identity-H"),
            [new CosName("DescendantFonts")] = new CosArray([document.AddObject(descendant)]),
            [new CosName("ToUnicode")] = toUnicode,
        });
    }

    /// <summary>Gives page <paramref name="page"/> the font as <c>F1</c> and a content stream showing <paramref name="cids"/>.</summary>
    private static void ShowCids(PdfDocument document, int page, CosReference font, int[] cids)
    {
        string codes = string.Concat(cids.Select(cid => cid.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
        CosReference content = document.AddObject(new CosStream(new CosDictionary(), Encoding.ASCII.GetBytes($"BT /F1 20 Tf 72 700 Td <{codes}> Tj ET")));
        PdfPage target = document.Pages[page];
        target.Dictionary[new CosName("Contents")] = content;
        target.Dictionary[Resources] = new CosDictionary { [Font] = new CosDictionary { [new CosName("F1")] = font } };
    }

    /// <summary>A glyph's outline as text: its status, every verb and every point.</summary>
    private static string Outline(FontProgram program, int glyph)
    {
        var outline = new GlyphOutline();
        var description = new StringBuilder().Append(program.GetOutline(glyph, outline)).Append(' ');
        foreach (PathVerb verb in outline.Path.Verbs)
        {
            description.Append(verb).Append(' ');
        }

        foreach (PathPoint point in outline.Path.Points)
        {
            description.Append(System.Globalization.CultureInfo.InvariantCulture, $"{point.X:R},{point.Y:R} ");
        }

        return description.ToString();
    }

    private static void AssertQpdfCheck(byte[] file)
    {
        (int exitCode, string output) = ExternalTool.Run("qpdf", file, "--check");
        Assert.True(exitCode == 0, output);
    }

    private static byte[] Save(PdfDocument document, PdfSaveOptions options)
    {
        using var output = new MemoryStream();
        document.Save(output, options);
        return output.ToArray();
    }
}
