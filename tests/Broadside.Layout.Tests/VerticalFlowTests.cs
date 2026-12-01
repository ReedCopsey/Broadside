using System.Text;
using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.GoldenImages;
using Broadside.Layout.Flow;
using Broadside.Objects;
using Broadside.Rendering;
using Broadside.Structure;
using Broadside.TestSupport;
using Broadside.Text;

namespace Broadside.Layout.Tests;

/// <summary>
/// Vertical writing in flow sections (issue #688): a section whose template is <see cref="FlowWritingMode.VerticalRightToLeft"/> lays
/// each line out as a column down the page, columns from the right edge of the body leftward, breaking the page at its left edge. CJK
/// text is shown upright in the font's <c>Identity-V</c> variant with its vertical forms, Latin turned a quarter turn clockwise, and an
/// upright run across one em (tate-chu-yoko); extraction reads vertical lines in order and tagging writes <c>WritingMode</c>
/// <c>TbRl</c>. ISO 32000-2 §9.2.4, §9.7.4.3, §9.7.5.2, §14.8.5.4.2, §14.9.4.
/// </summary>
public sealed class VerticalFlowTests
{
    // 300 x 200 points with 20-point margins: columns 160 points long, ten 16-point characters each, 24 points apart.
    private static readonly PageSetup Small = new(300, 200, new PageMargins(20, 20, 20, 20));

    [Fact]
    public void Columns_run_right_to_left_and_pages_break_at_the_left_edge()
    {
        string text = string.Concat(Enumerable.Repeat(VerticalTestFont.Sentence, 8));
        using PdfDocument reopened = LayOut(font => [new Paragraph(text, Style(font))], tagged: false, out FlowLayoutResult result);

        Assert.True(result.Pages.Count >= 2, "The text fills more than one page of columns.");
        TextPage first = reopened.Pages[0].ExtractText();
        Assert.All(first.Lines, static line => Assert.True(line.IsVertical));
        Assert.All(first.Glyphs, static glyph => Assert.True(glyph.IsVertical));

        // Each column starts at the top of the body; each lies left of the one before it, and none crosses the left margin.
        double[] columns = [.. first.Lines.Select(line => first.Glyphs[line.GlyphStart].Origin.X)];
        Assert.True(columns.Length >= 9);
        Assert.Equal(columns.OrderByDescending(static x => x), columns);
        Assert.All(first.Glyphs, static glyph => Assert.InRange(glyph.Quad.Bounds.Left, 20 - 0.01, 280 + 0.01));
        // The first column is centred 12 points in from the right edge, its pen at the top of the body; a glyph's horizontal origin
        // is the pen less its position vector (500, 880) at 16 points (ISO 32000-2 §9.2.4, Figure 55).
        Assert.Equal(280 - 12 - 8, columns[0], 0.01);
        Assert.Equal(180 - 14.08, first.Glyphs[0].Origin.Y, 0.01);

        // Extraction reads the columns in order, page after page.
        string extracted = string.Concat(reopened.Pages.Select(page => Squeeze(page.ExtractText().Text)));
        Assert.Equal(text, extracted);
    }

    [Fact]
    public void A_tagged_vertical_section_writes_WritingMode_TbRl_and_validates_as_PDF_UA_1()
    {
        using PdfDocument document = PdfDocument.Create();
        document.Pages.RemoveAt(0);
        PdfCanvasFont font = document.EmbedFont(VerticalTestFont.Program);
        var flow = new FlowDocument(new PageTemplate(Small) { WritingMode = FlowWritingMode.VerticalRightToLeft })
        {
            Tagging = FlowTagging.Default.WithLanguage("ja").WithTitle("縦書き").WithNamespace(FlowStructureNamespace.Pdf17),
        };
        flow.Add(new Paragraph(VerticalTestFont.Sentence, Style(font)));
        flow.Render(document);
        using var stream = new MemoryStream();
        document.Save(stream, new PdfSaveOptions().WithPdfUAConformance(PdfUAConformance.PdfUA1));

        using PdfDocument reopened = PdfDocument.Open(stream.ToArray());
        PdfStructureElement paragraph = Descendants(reopened.StructureTree!.Children).Single(element => element.StructureType?.Value == "P");
        var layout = Assert.IsType<PdfLayoutAttributes>(Assert.Single(paragraph.Attributes));
        Assert.Equal("TbRl", layout.WritingMode);
        Assert.Empty(reopened.ValidatePdfUA().Violations);
        Assert.Equal(VerticalTestFont.Sentence, Squeeze(reopened.Pages[0].ExtractText().Text));
    }

    [Fact]
    public void The_builders_vertical_section_is_a_Sect_with_WritingMode_and_an_upright_number()
    {
        FontFamily noto = FontFamily.FromPrograms(VerticalTestFont.Program);
        using PdfDocument pdf = PdfDocument.Create(Builder.BuilderTestSupport.Options(), doc => doc
            .WithLanguage("ja")
            .WithTitle("縦書き")
            .Section(s => s.Size(300, 200).Margins(20).Content(c => c.Paragraph("前書き").Font(noto)))
            .Section(s => s.Size(300, 200).Margins(20).WritingMode(FlowWritingMode.VerticalRightToLeft).Content(c => c.Paragraph(p =>
            {
                p.Text("名前は");
                p.Text("20").Upright();
                p.Text("年。");
            }).Font(noto))));
        using PdfDocument reopened = PdfDocument.Open(Builder.BuilderTestSupport.Save(pdf));

        PdfStructureElement section = Descendants(reopened.StructureTree!.Children).Single(element => element.StructureType?.Value == "Sect");
        Assert.Equal("TbRl", Assert.IsType<PdfLayoutAttributes>(Assert.Single(section.Attributes)).WritingMode);
        Assert.Equal("名前は20年。", Squeeze(reopened.Pages[1].ExtractText().Text));
        Assert.Equal("前書き", Squeeze(reopened.Pages[0].ExtractText().Text));
    }

    [Fact]
    public void A_Standard_14_font_in_a_vertical_section_is_refused_at_validation()
    {
        using PdfDocument document = PdfDocument.Create();
        var flow = new FlowDocument(new PageTemplate(Small) { WritingMode = FlowWritingMode.VerticalRightToLeft });
        flow.Add(new Paragraph("Text", new ParagraphStyle(document.GetStandard14Font(Standard14Font.Helvetica), 12)));
        int pages = document.Pages.Count;

        ArgumentException refused = Assert.Throws<ArgumentException>(() => flow.Render(document));
        Assert.Contains("vertical", refused.Message, StringComparison.Ordinal);
        Assert.Equal(pages, document.Pages.Count);
    }

    [Fact]
    public void Floats_and_footnotes_in_a_vertical_section_are_refused_at_validation()
    {
        using PdfDocument document = PdfDocument.Create();
        PdfCanvasFont font = document.EmbedFont(VerticalTestFont.Program);
        int pages = document.Pages.Count;

        var floated = new FlowDocument(new PageTemplate(Small) { WritingMode = FlowWritingMode.VerticalRightToLeft });
        floated.Add(new FloatBlock(FloatSide.Right, 60, new Paragraph("猫", Style(font))));
        Assert.Contains("float", Assert.Throws<ArgumentException>(() => floated.Render(document)).Message, StringComparison.Ordinal);

        var noted = new FlowDocument(new PageTemplate(Small) { WritingMode = FlowWritingMode.VerticalRightToLeft });
        noted.Add(new Paragraph([new TextRun("吾輩は猫である。"), new Footnote("名前はまだ無い。", Style(font))], Style(font)));
        Assert.Contains("footnote", Assert.Throws<ArgumentException>(() => noted.Render(document)).Message, StringComparison.Ordinal);
        Assert.Equal(pages, document.Pages.Count);
    }

    [Fact]
    public void An_upright_run_holds_at_most_four_characters()
    {
        Assert.Throws<ArgumentException>(() => new TextRun("12345") { Upright = true });
        Assert.True(new TextRun("2026") { Upright = true }.Upright);
    }

    [Fact]
    public void A_table_in_a_vertical_section_is_turned_as_a_block_and_reported()
    {
        using PdfDocument reopened = LayOut(
            font =>
            {
                var table = new Table(ColumnWidth.Fixed(60), ColumnWidth.Fixed(60));
                table.AddRow(new TableCell(new Paragraph("名前", Style(font))), new TableCell(new Paragraph("猫", Style(font))));
                return [new Paragraph("吾輩は猫である。", Style(font)), table];
            },
            tagged: false,
            out FlowLayoutResult result);

        Diagnostic reported = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Code == LayoutDiagnostics.VerticalBlockRotated.Name);
        Assert.Equal(DiagnosticSeverity.Information, reported.Severity);

        // The table's text is horizontal in turned space: its glyphs are horizontal-font glyphs, not vertical ones.
        TextPage text = reopened.Pages[0].ExtractText();
        Assert.Contains(text.Glyphs, static glyph => !glyph.IsVertical);
        Assert.Contains(text.Glyphs, static glyph => glyph.IsVertical);
    }

    [Fact]
    public Task A_vertical_page_with_punctuation_turned_Latin_and_tate_chu_yoko_matches_its_snapshot()
    {
        using PdfDocument reopened = SamplePage(out _);
        string extracted = string.Join('\n', reopened.Pages[0].ExtractText().Lines.Select(static line => line.IsVertical ? "|" : "-"));
        return VerifyXunit.Verifier.Verify($"== text ==\n{reopened.Pages[0].ExtractText().Text}\n== lines ==\n{extracted}\n== content ==\n{PageContent(reopened)}");
    }

    [Fact]
    public void A_vertical_page_renders_like_its_golden_image()
    {
        using PdfDocument reopened = SamplePage(out _);
        using var rasterizer = new SoftwareRasterizer();
        using Bitmap bitmap = rasterizer.Render(reopened.Pages[0], new RenderOptions().WithScale(2));
        GoldenImage actual = GoldenImage.FromBitmap(bitmap);
        string path = Path.Combine(SourceDirectory(), "Golden", "vertical-flow.png");
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            actual.SavePng(path);
            Assert.Fail($"No golden image yet: wrote {path}; review it and run again.");
        }

        GoldenComparison comparison = GoldenComparison.Compare(GoldenImage.LoadPng(path), actual, GoldenThreshold.Text);
        Assert.True(comparison.Matches, $"{comparison.DifferingPixels} pixels differ from the golden image, first at {comparison.FirstDifference}.");
    }

    /// <summary>
    /// A page with brackets and full stops (vertical forms), a turned Latin run ("PDF 2.0"), and an upright two-digit number, laid out
    /// at 16 points in columns 24 points apart.
    /// </summary>
    private static PdfDocument SamplePage(out FlowLayoutResult result) => LayOut(
        font =>
        [
            new Paragraph(
                [
                    new TextRun("「縦書き」の文章。"),
                    new TextRun("PDF 2.0"),
                    new TextRun("は"),
                    new TextRun("20") { Upright = true },
                    new TextRun("年の日本語、東京都。"),
                ],
                Style(font)),
            new Paragraph(VerticalTestFont.Sentence, Style(font).WithAlignment(TextAlignment.Right)),
        ],
        tagged: true,
        out result);

    private static ParagraphStyle Style(PdfCanvasFont font) => new ParagraphStyle(font, 16).WithLineHeight(1.5);

    /// <summary>Lays the blocks out in a vertical section of <see cref="Small"/> pages in the Noto Sans JP subset, saves and reopens.</summary>
    private static PdfDocument LayOut(Func<PdfCanvasFont, FlowBlock[]> blocks, bool tagged, out FlowLayoutResult result)
    {
        using PdfDocument document = PdfDocument.Create(Builder.BuilderTestSupport.Options());
        document.Pages.RemoveAt(0);
        PdfCanvasFont font = document.EmbedFont(VerticalTestFont.Program);
        var flow = new FlowDocument(new PageTemplate(Small) { WritingMode = FlowWritingMode.VerticalRightToLeft });
        if (tagged)
        {
            flow.Tagging = FlowTagging.Default.WithLanguage("ja");
        }

        foreach (FlowBlock block in blocks(font))
        {
            flow.Add(block);
        }

        result = flow.Render(document);
        return PdfDocument.Open(Builder.BuilderTestSupport.Save(document));
    }

    private static string Squeeze(string text) => string.Concat(text.Where(static character => !char.IsWhiteSpace(character)));

    private static IEnumerable<PdfStructureElement> Descendants(IEnumerable<PdfStructureElement> elements) =>
        elements.SelectMany(element => (IEnumerable<PdfStructureElement>)[element, .. Descendants(element.Children.OfType<PdfStructureElement>())]);

    /// <summary>The page's content streams, decoded, with the hexadecimal glyph strings left as written.</summary>
    private static string PageContent(PdfDocument document)
    {
        CosObject contents = document.Resolve(document.Pages[0].Dictionary[new CosName("Contents")]);
        IEnumerable<CosObject> streams = contents is CosArray array ? array.Select(document.Resolve) : [contents];
        var text = new StringBuilder();
        foreach (CosStream stream in streams.OfType<CosStream>())
        {
            text.Append(Encoding.Latin1.GetString(document.DecodeStream(stream).Span));
        }

        return text.ToString().ReplaceLineEndings("\n");
    }

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
