using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Layout.Flow;
using Broadside.Layout.Tests.Builder;

namespace Broadside.Layout.Tests;

/// <summary>
/// Floats in flow layout (issue #684): content at one side that the following paragraphs flow beside until they pass its bottom, moved to
/// the next page when it does not fit (the text after it filling the gap), and tagged where it was declared (ISO 32000-2 §14.8.4.4).
/// </summary>
public sealed class FloatFlowTests
{
    private const string Words = "The quick brown fox jumps over the lazy dog and keeps running across the field until the sun goes down. ";

    [Fact]
    public void Text_after_a_left_float_flows_beside_it_then_returns_to_the_full_width()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new FloatBlock(FloatSide.Left, 100, Box(100, 60)) { Gap = 10 });
        flow.Add(new Paragraph(string.Concat(Enumerable.Repeat(Words, 6)), body));

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(flow.Render(document).Pages));

        double[] starts = LineStarts(recorder);
        Assert.All(starts.Take(5), start => Assert.Equal(72 + 100 + 10, start, 4));
        Assert.Equal(72, starts[5], 4);
        Assert.Equal(72, starts[^1], 4);
        Assert.Single(recorder.Fills);
    }

    [Fact]
    public void Text_beside_a_right_float_ends_before_it()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new FloatBlock(FloatSide.Right, 150, Box(150, 48)));
        flow.Add(new Paragraph(string.Concat(Enumerable.Repeat(Words, 6)), body));

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(flow.Render(document).Pages));

        // The float runs from the top margin down 48 points.
        const double floatBottom = 720 - 48;
        Assert.Single(recorder.Fills);
        Assert.All(recorder.Glyphs.Where(glyph => glyph.Y > floatBottom), glyph => Assert.True(glyph.X + glyph.Advance <= 540 - 150 - 12 + 1e-6));
        Assert.Contains(recorder.Glyphs, glyph => glyph.Y < floatBottom && glyph.X + glyph.Advance > 540 - 150);
    }

    [Fact]
    public void A_float_that_does_not_fit_moves_to_the_next_page_and_the_text_after_it_fills_the_gap()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default };
        for (int line = 0; line < 50; line++)
        {
            flow.Add(new Paragraph($"Line {line}", body));
        }

        flow.Add(new FloatBlock(FloatSide.Left, 120, Box(120, 100)));
        flow.Add(new Paragraph(string.Concat(Enumerable.Repeat(Words, 4)), body));

        FlowLayoutResult result = flow.Render(document);

        Assert.Equal(2, result.Pages.Count);
        FlowContentRecorder first = FlowContentRecorder.Record(result.Pages[0]);
        FlowContentRecorder second = FlowContentRecorder.Record(result.Pages[1]);
        Assert.Empty(first.Fills);
        Assert.Contains("The quick", first.Text, StringComparison.Ordinal);
        Assert.Single(second.Fills);
        Assert.All(LineStarts(second).Take(2), start => Assert.Equal(72 + 120 + 12, start, 4));
        Diagnostic moved = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == nameof(LayoutDiagnostics.FloatMovedToNextPage));
        Assert.Equal(DiagnosticSeverity.Information, moved.Severity);

        // Tagged in reading order where it was declared, before the paragraph that started above it.
        using PdfDocument reopened = PdfDocument.Open(FlowBuildingBlockTests.Saved(document));
        Assert.EndsWith("P,Div(Figure),P)", FlowBuildingBlockTests.Shape(reopened.StructureTree!.Children), StringComparison.Ordinal);
        Assert.Equal(0, FlowContentRecorder.Record(reopened.Pages[0]).Untagged + FlowContentRecorder.Record(reopened.Pages[1]).Untagged);
        LayoutNode[] nodes = [.. GridFlowTests.Flatten(reopened.ExtractLayout().Root).Where(node => node.Kind is LayoutNodeKind.Section or LayoutNodeKind.Paragraph)];
        Assert.Equal(LayoutNodeKind.Section, nodes[^2].Kind);
        Assert.StartsWith("The quick", nodes[^1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_float_wider_than_the_column_is_narrowed_to_it_and_laid_out_in_the_flow()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new FloatBlock(FloatSide.Right, 1000, new Paragraph("Inside", body)));
        flow.Add(new Paragraph("After", body));

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(flow.Render(document).Pages));

        Assert.Equal(72, recorder.Glyphs.First(glyph => glyph.Text == "I").X, 4);
        Assert.Equal(72, recorder.Glyphs.First(glyph => glyph.Text == "A").X, 4);
        Assert.True(recorder.Glyphs.First(glyph => glyph.Text == "A").Y < recorder.Glyphs.First(glyph => glyph.Text == "I").Y);
    }

    [Fact]
    public void A_float_inside_a_float_is_refused()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new FloatBlock(FloatSide.Left, 100, new FloatBlock(FloatSide.Right, 50, new Paragraph("Nested", body))));

        ArgumentException error = Assert.Throws<ArgumentException>(() => flow.Render(document));

        Assert.Contains("floats do not nest", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_float_in_a_table_cell_stays_in_the_cell_and_grows_its_row()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        var table = new Table(ColumnWidth.Fixed(200), ColumnWidth.Fixed(200));
        table.AddRow(new TableCell(new FloatBlock(FloatSide.Left, 50, Box(50, 80)), new Paragraph("Beside", body)), new TableCell(new Paragraph("Other", body)));
        flow.Add(table);
        flow.Add(new Paragraph("Below", body));

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(flow.Render(document).Pages));

        RecordedGlyph beside = recorder.Glyphs.First(glyph => glyph.Text == "B");
        RecordedGlyph below = recorder.Glyphs.Last(glyph => glyph.Text == "B");
        Assert.Equal(72 + 4 + 50 + 12, beside.X, 4);
        Assert.True(below.Y < 720 - 4 - 80);
    }

    [Fact]
    public void A_float_saved_as_PDF_UA_2_validates_with_no_violations()
    {
        using PdfDocument document = PdfUAFlowTests.NewDocument();
        ParagraphStyle body = GridFlowTests.Embedded(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default.WithLanguage("en-US").WithTitle("Float") };
        flow.Add(new Paragraph("Brochure", body) { StructureType = "H1" });
        flow.Add(new FloatBlock(FloatSide.Right, 160, new Paragraph("A call-out beside the text.", body)) { StructureType = "Aside" });
        flow.Add(new Paragraph(string.Concat(Enumerable.Repeat(Words, 3)), body));
        flow.Render(document);

        byte[] saved = PdfUAFlowTests.Saved(document, new PdfSaveOptions().WithPdfUAConformance(PdfUAConformance.PdfUA2));

        Assert.DoesNotContain(document.Diagnostics, diagnostic => diagnostic.Severity != DiagnosticSeverity.Information);
        using PdfDocument reopened = PdfDocument.Open(saved);
        Assert.Empty(reopened.ValidatePdfUA().Violations);
        Assert.Equal("Document(H1,Aside(P),P)", FlowBuildingBlockTests.Shape(reopened.StructureTree!.Children));
    }

    [Fact]
    public void The_builder_adds_a_float_with_its_gap()
    {
        using PdfDocument built = PdfDocument.Create(BuilderTestSupport.Options(), doc => doc.WithTagging(false).Content(c =>
        {
            c.Float(FloatSide.Left, Length.Points(100), f => f.Paragraph("Side")).Gap(Length.Points(20));
            c.Paragraph(string.Concat(Enumerable.Repeat(Words, 2)));
        }));

        FlowContentRecorder recorder = FlowContentRecorder.Record(built.Pages[0]);
        RecordedGlyph side = recorder.Glyphs.First(glyph => glyph.Text == "S");
        RecordedGlyph text = recorder.Glyphs.First(glyph => glyph.Text == "T");
        Assert.Equal(side.Y, text.Y, 1);
        Assert.Equal(side.X + 100 + 20, text.X, 4);
    }

    [Fact]
    public Task One_page_with_floats_matches_its_snapshot()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default };
        flow.Add(new FloatBlock(FloatSide.Left, 90, new Paragraph("Left float with two lines of text", body)));
        flow.Add(new FloatBlock(FloatSide.Right, 90, new Paragraph("Right float", body)));
        flow.Add(new Paragraph(string.Concat(Enumerable.Repeat(Words, 3)), body));
        flow.Render(document);

        return VerifyXunit.Verifier.Verify(GridFlowTests.Snapshot(FlowBuildingBlockTests.Saved(document)));
    }

    /// <summary>A gray box of <paramref name="width"/> by <paramref name="height"/> points, tagged as a figure.</summary>
    private static DrawingBlock Box(double width, double height) =>
        new(width, height, static (canvas, box) =>
        {
            canvas.SetFillColor(PdfColor.FromGray(0.5f));
            canvas.Rectangle(box.Left, box.Bottom, box.Width, box.Height);
            canvas.Fill();
        })
        { AlternateText = "A box" };

    /// <summary>The left edge of each line, top to bottom.</summary>
    private static double[] LineStarts(FlowContentRecorder recorder) =>
        [.. recorder.Glyphs.Where(glyph => glyph.Artifact is null).GroupBy(glyph => Math.Round(glyph.Y, 2)).OrderByDescending(group => group.Key).Select(group => group.Min(glyph => glyph.X))];

    private static ParagraphStyle Body(PdfDocument document) => new(document.GetStandard14Font(Standard14Font.Helvetica), 10);
}
