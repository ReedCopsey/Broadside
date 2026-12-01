using Broadside.Fonts;
using Broadside.Layout.Flow;
using Broadside.Layout.Tests.Builder;
using Broadside.Structure;

namespace Broadside.Layout.Tests;

/// <summary>
/// Grid placement in flow layout (issue #684): cells placed at rows and columns, columns sized like a table's, rows as tall as their
/// tallest cell, breaking between rows across pages, and tagged as one <c>Div</c> per cell, never a table (ISO 32000-2 §14.8.4.4).
/// </summary>
public sealed class GridFlowTests
{
    [Fact]
    public void Cells_land_at_their_row_and_column_with_the_gaps_between_them()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new GridBlock(
            [ColumnWidth.Fixed(100), ColumnWidth.Proportional()],
            new GridCell(1, 1, new Paragraph("D", body)),
            new GridCell(0, 0, new Paragraph("A", body)),
            new GridCell(0, 1, new Paragraph("B", body)),
            new GridCell(1, 0, new Paragraph("C", body)))
        {
            RowGap = 20,
            ColumnGap = 10,
        });

        FlowLayoutResult result = flow.Render(document);

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(result.Pages));
        RecordedGlyph a = recorder.Glyphs.Single(glyph => glyph.Text == "A");
        RecordedGlyph b = recorder.Glyphs.Single(glyph => glyph.Text == "B");
        RecordedGlyph c = recorder.Glyphs.Single(glyph => glyph.Text == "C");
        RecordedGlyph d = recorder.Glyphs.Single(glyph => glyph.Text == "D");
        Assert.Equal(72, a.X, 4);
        Assert.Equal(72 + 100 + 10, b.X, 4);
        Assert.Equal(a.X, c.X, 4);
        Assert.Equal(b.X, d.X, 4);
        Assert.Equal(a.Y, b.Y, 4);
        Assert.Equal(a.Y - 12 - 20, c.Y, 4);
        Assert.Equal(c.Y, d.Y, 4);
    }

    [Fact]
    public void A_row_is_as_tall_as_its_tallest_cell_and_a_cell_spans_rows_and_columns()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new GridBlock(
            [ColumnWidth.Fixed(100), ColumnWidth.Fixed(100), ColumnWidth.Fixed(100)],
            new GridCell(0, 0, new Paragraph("Tall\nTall\nTall", body)),
            new GridCell(0, 1, new Paragraph("Short", body)),
            new GridCell(0, 2, new Paragraph("Side", body)) { RowSpan = 2 },
            new GridCell(1, 0, new Paragraph("Wide", body)) { ColumnSpan = 2 }));

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(flow.Render(document).Pages));

        RecordedGlyph first = recorder.Glyphs.First(glyph => glyph.Text == "T");
        RecordedGlyph wide = recorder.Glyphs.First(glyph => glyph.Text == "W");
        RecordedGlyph side = recorder.Glyphs.First(glyph => glyph.Text == "S" && glyph.X > 200);
        Assert.Equal(first.Y - (3 * 12), wide.Y, 4);
        Assert.Equal(72, wide.X, 4);
        Assert.Equal(first.Y, side.Y, 4);
    }

    [Fact]
    public void A_grid_breaks_between_rows_across_pages()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        for (int line = 0; line < 50; line++)
        {
            flow.Add(new Paragraph($"Line {line}", body));
        }

        flow.Add(new GridBlock(
            [ColumnWidth.Proportional(), ColumnWidth.Proportional()],
            new GridCell(0, 0, new Paragraph("Row one left", body)),
            new GridCell(0, 1, new Paragraph("Row one right", body)),
            new GridCell(1, 0, new Paragraph("Row two\nhas\nseveral\nlines\nhere", body)),
            new GridCell(1, 1, new Paragraph("Row two right", body))));

        FlowLayoutResult result = flow.Render(document);

        Assert.Equal(2, result.Pages.Count);
        Assert.Contains("Row one left", Text(result.Pages[0]), StringComparison.Ordinal);
        Assert.DoesNotContain("Row two", Text(result.Pages[0]), StringComparison.Ordinal);
        Assert.StartsWith("Row two", Text(result.Pages[1]), StringComparison.Ordinal);
    }

    [Fact]
    public void Tagged_output_is_one_div_per_cell_in_row_order_and_never_a_table()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default };
        flow.Add(new Paragraph("Before", body));
        flow.Add(new GridBlock(
            [ColumnWidth.Auto, ColumnWidth.Auto],
            new GridCell(0, 1, new Paragraph("B", body)),
            new GridCell(0, 0, new Paragraph("A", body)),
            new GridCell(1, 1, new Paragraph("D", body))));

        flow.Render(document);

        using PdfDocument reopened = PdfDocument.Open(FlowBuildingBlockTests.Saved(document));
        Assert.Equal("Document(P,Div(P),Div(P),Div(P))", FlowBuildingBlockTests.Shape(reopened.StructureTree!.Children));
        PdfStructureElement[] cells = [.. reopened.StructureTree.Children.OfType<PdfStructureElement>().Single().Children.OfType<PdfStructureElement>().Skip(1)];
        Assert.Equal(["A", "B", "D"], Flatten(reopened.ExtractLayout().Root).Where(node => node.Kind == LayoutNodeKind.Section).Select(node => node.Text.Trim()));
        Assert.All(cells, cell => Assert.Empty(cell.Attributes));
        Assert.Equal(0, FlowContentRecorder.Record(reopened.Pages[0]).Untagged);
    }

    [Fact]
    public void A_grid_saved_as_PDF_UA_2_validates_with_no_violations()
    {
        using PdfDocument document = PdfUAFlowTests.NewDocument();
        ParagraphStyle body = Embedded(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default.WithLanguage("en-US").WithTitle("Grid") };
        flow.Add(new Paragraph("Dashboard", body) { StructureType = "H1" });
        flow.Add(new GridBlock(
            [ColumnWidth.Proportional(), ColumnWidth.Proportional()],
            new GridCell(0, 0, new Paragraph("Revenue", body)),
            new GridCell(0, 1, new Paragraph("Costs", body)),
            new GridCell(1, 0, new Paragraph("Margin", body)) { ColumnSpan = 2 })
        {
            RowGap = 6,
            ColumnGap = 6,
        });
        flow.Render(document);

        byte[] saved = PdfUAFlowTests.Saved(document, new PdfSaveOptions().WithPdfUAConformance(PdfUAConformance.PdfUA2));

        Assert.DoesNotContain(document.Diagnostics, diagnostic => diagnostic.Severity != Diagnostics.DiagnosticSeverity.Information);
        using PdfDocument reopened = PdfDocument.Open(saved);
        Assert.Empty(reopened.ValidatePdfUA().Violations);
    }

    [Theory]
    [InlineData(0, 2, 1, 1, "spans past")]
    [InlineData(0, 0, 1, 2, "overlaps")]
    public void A_cell_past_the_columns_or_over_another_is_refused(int row, int column, int rowSpan, int columnSpan, string message)
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new GridBlock(
            [ColumnWidth.Auto, ColumnWidth.Auto],
            new GridCell(0, 1, new Paragraph("Taken", body)),
            new GridCell(row, column, new Paragraph("Bad", body)) { RowSpan = rowSpan, ColumnSpan = columnSpan }));

        ArgumentException error = Assert.Throws<ArgumentException>(() => flow.Render(document));

        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.Empty(document.Pages);
    }

    [Fact]
    public void The_builder_places_cells_and_matches_the_engine_grid()
    {
        using PdfDocument built = PdfDocument.Create(BuilderTestSupport.Options(), doc => doc.WithTagging(false).Content(c => c.Grid(g =>
        {
            g.Columns(Length.Points(120), ColumnWidth.Proportional());
            g.Gap(Length.Points(8), Length.Points(16));
            g.Cell(0, 0, cell => cell.Paragraph("Name"));
            g.Cell(0, 1, cell => cell.Paragraph("Value"));
            g.Cell(1, 0, cell => cell.Paragraph("Total"), columnSpan: 2);
        }).SpaceAfter(Length.Points(4))));

        FlowContentRecorder recorder = FlowContentRecorder.Record(built.Pages[0]);
        RecordedGlyph name = recorder.Glyphs.First(glyph => glyph.Text == "N");
        RecordedGlyph value = recorder.Glyphs.First(glyph => glyph.Text == "V");
        RecordedGlyph total = recorder.Glyphs.First(glyph => glyph.Text == "T");
        Assert.Equal(name.X + 120 + 16, value.X, 4);
        Assert.Equal(name.X, total.X, 4);
        Assert.True(total.Y < name.Y - 8);
    }

    [Fact]
    public Task One_page_of_a_grid_matches_its_snapshot()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default };
        flow.Add(new GridBlock(
            [ColumnWidth.Fixed(150), ColumnWidth.Proportional(), ColumnWidth.Percent(25)],
            new GridCell(0, 0, new Paragraph("Region", body)),
            new GridCell(0, 1, new Paragraph("Quarterly revenue grew in every region, led by the west.", body)),
            new GridCell(0, 2, new Paragraph("+12%", body)) { RowSpan = 2 },
            new GridCell(1, 0, new Paragraph("Notes", body)) { ColumnSpan = 2 })
        {
            RowGap = 6,
            ColumnGap = 12,
        });
        flow.Render(document);

        return VerifyXunit.Verifier.Verify(Snapshot(FlowBuildingBlockTests.Saved(document)));
    }

    /// <summary>The glyphs of each page of a saved flow with their positions and sizes, then its structure tree.</summary>
    internal static string Snapshot(byte[] saved)
    {
        using PdfDocument document = PdfDocument.Open(saved);
        var lines = new List<string>();
        int number = 0;
        foreach (PdfPage page in document.Pages)
        {
            lines.Add($"== page {++number} ==");
            foreach (RecordedGlyph glyph in FlowContentRecorder.Record(page).Glyphs)
            {
                lines.Add(FormattableString.Invariant($"{glyph.X:0.##} {glyph.Y:0.##} {glyph.Size:0.##} {glyph.Text}{(glyph.Artifact is null ? string.Empty : " [" + glyph.Artifact + "]")}"));
            }
        }

        lines.Add("== structure ==");
        lines.Add(FlowBuildingBlockTests.Shape(document.StructureTree?.Children ?? []));
        return string.Join('\n', lines);
    }

    internal static IEnumerable<LayoutNode> Flatten(LayoutNode node) => [node, .. node.Children.SelectMany(Flatten)];

    /// <summary>Body text in an embedded font, as PDF/UA requires.</summary>
    internal static ParagraphStyle Embedded(PdfDocument document) =>
        new(document.EmbedTrueTypeFont(Fonts.Standard14.Standard14FontResolver.GetProgram(Standard14Font.Helvetica)), 10);

    private static ParagraphStyle Body(PdfDocument document) => new(document.GetStandard14Font(Standard14Font.Helvetica), 10);

    private static string Text(PdfPage page) =>
        string.Join(' ', page.ExtractText().PlainText.Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries));
}
