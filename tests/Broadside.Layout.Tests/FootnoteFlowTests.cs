using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Layout.Flow;
using Broadside.Layout.Tests.Builder;
using Broadside.Objects;
using Broadside.Structure;

namespace Broadside.Layout.Tests;

/// <summary>
/// Footnotes in flow layout (issue #684): a raised number linked to a note at the foot of the page that cites it, room reserved before the
/// citing line is placed, long notes continued on the next page, numbering through the flow or per page, and tagged output with an
/// <c>FENote</c> referenced both ways (ISO 32000-2 §14.8.4.5, §14.7.2 <c>Ref</c>; ISO 14289-2 §8.2.5.14).
/// </summary>
public sealed class FootnoteFlowTests
{
    private const string Words = "The quick brown fox jumps over the lazy dog and keeps running across the field until the sun goes down. ";

    [Fact]
    public void The_marker_is_a_raised_smaller_number_and_the_note_sits_at_the_foot_of_the_page()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new Paragraph([new TextRun("Cited"), new Footnote("The note.", body), new TextRun(" here.")], body));
        flow.Add(new Paragraph("After", body));

        FlowLayoutResult result = flow.Render(document);

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(result.Pages));
        RecordedGlyph marker = recorder.Glyphs.First(glyph => glyph.Text == "1");
        RecordedGlyph cited = recorder.Glyphs.First(glyph => glyph.Text == "C");
        Assert.Equal(7, marker.Size, 4);
        Assert.Equal(cited.Y + (10.0 / 3), marker.Y, 4);
        RecordedGlyph label = recorder.Glyphs.Last(glyph => glyph.Text == "1");
        RecordedGlyph note = recorder.Glyphs.Last(glyph => glyph.Text == "T");
        Assert.Equal(10, label.Size, 4);
        Assert.Equal(label.Y, note.Y, 4);
        Assert.True(note.Y < 90, $"The note is at the foot of the page, not at {note.Y}.");
        Assert.True(note.X > label.X);
        Assert.Single(recorder.Strokes);
        Assert.Equal(72, recorder.Strokes[0].Bounds.Width, 4);
        Assert.Equal("footnote-1", result.Anchors["footnote-1"].Id);
        Assert.Equal(1, result.Anchors["footnote-1-ref"].PageNumber);
        Assert.True(result.Anchors["footnote-1"].Top < 100);
    }

    [Fact]
    public void Notes_are_numbered_through_the_flow_or_from_one_on_each_page()
    {
        static FlowLayoutResult Render(PdfDocument document, FootnoteStyle style)
        {
            ParagraphStyle body = Body(document);
            var flow = new FlowDocument(PageSetup.Letter) { Footnotes = style };
            flow.Add(new Paragraph([new TextRun("One"), new Footnote("First.", body)], body));
            flow.Add(new PageBreak());
            flow.Add(new Paragraph([new TextRun("Two"), new Footnote("Second.", body), new TextRun(" three"), new Footnote("Third.", body)], body));
            return flow.Render(document);
        }

        using PdfDocument through = FlowBuildingBlockTests.NewDocument();
        using PdfDocument restarted = FlowBuildingBlockTests.NewDocument();
        FlowLayoutResult throughResult = Render(through, FootnoteStyle.Default);
        FlowLayoutResult restartResult = Render(restarted, FootnoteStyle.Default.WithRestartEachPage(true).WithNumbering(ListNumbering.LowerAlpha));

        Assert.Equal("Two2 three3", Body(FlowContentRecorder.Record(throughResult.Pages[1])));
        Assert.Equal("Twoa threeb", Body(FlowContentRecorder.Record(restartResult.Pages[1])));
        Assert.Contains("aSecond.", FlowContentRecorder.Record(restartResult.Pages[1]).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(restartResult.Diagnostics, diagnostic => diagnostic.Code == nameof(LayoutDiagnostics.ForwardReferencesNotConverged));
    }

    [Fact]
    public void A_line_whose_note_does_not_fit_moves_to_the_next_page_with_it()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        for (int line = 0; line < 52; line++)
        {
            flow.Add(new Paragraph($"Line {line}", body));
        }

        flow.Add(new Paragraph([new TextRun("Cites"), new Footnote("A note of one line.", body)], body));

        FlowLayoutResult result = flow.Render(document);

        Assert.Equal(2, result.Pages.Count);
        Assert.DoesNotContain("Cites", FlowContentRecorder.Record(result.Pages[0]).Text, StringComparison.Ordinal);
        string second = FlowContentRecorder.Record(result.Pages[1]).Text;
        Assert.StartsWith("Cites1", second, StringComparison.Ordinal);
        Assert.Contains("A note of one line.", second, StringComparison.Ordinal);
        Assert.Equal(2, result.Anchors["footnote-1"].PageNumber);
    }

    [Fact]
    public void A_note_longer_than_half_the_page_continues_at_the_foot_of_the_next_page()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new Paragraph("Opening", body));
        Paragraph[] lines = [.. Enumerable.Range(1, 40).Select(number => new Paragraph($"Note line {number}", body))];
        flow.Add(new Paragraph([new TextRun("Cites"), new Footnote(lines)], body));
        for (int line = 0; line < 60; line++)
        {
            flow.Add(new Paragraph($"Body {line}", body));
        }

        FlowLayoutResult result = flow.Render(document);

        string first = FlowContentRecorder.Record(result.Pages[0]).Text;
        string second = FlowContentRecorder.Record(result.Pages[1]).Text;
        Assert.Contains("Note line 1N", first, StringComparison.Ordinal);
        Assert.DoesNotContain("Note line 40", first, StringComparison.Ordinal);
        Assert.Contains("Note line 40", second, StringComparison.Ordinal);
        Assert.Single(FlowContentRecorder.Record(result.Pages[1]).Strokes);
        Diagnostic split = Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == nameof(LayoutDiagnostics.FootnoteSplit));
        Assert.Equal(DiagnosticSeverity.Information, split.Severity);
        int lastNote = Enumerable.Range(1, 40).Last(number => first.Contains($"Note line {number}N", StringComparison.Ordinal) || first.EndsWith($"Note line {number}", StringComparison.Ordinal));
        Assert.Contains($"Note line {lastNote + 1}N", second, StringComparison.Ordinal);
    }

    [Fact]
    public void A_footnote_in_a_table_cell_goes_to_the_foot_of_the_page()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        var table = new Table(ColumnWidth.Fixed(200));
        table.AddRow(new TableCell(new Paragraph([new TextRun("In a cell"), new Footnote("Cell note.", body)], body)));
        flow.Add(table);

        FlowContentRecorder recorder = FlowContentRecorder.Record(Assert.Single(flow.Render(document).Pages));

        RecordedGlyph note = recorder.Glyphs.Last(glyph => glyph.Text == "C");
        Assert.True(note.Y < 90);
    }

    [Fact]
    public void A_footnote_inside_a_note_is_refused()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        flow.Add(new Paragraph([new TextRun("Outer"), new Footnote(new Paragraph([new TextRun("Inner"), new Footnote("Nested.", body)], body))], body));

        ArgumentException error = Assert.Throws<ArgumentException>(() => flow.Render(document));

        Assert.Contains("footnotes do not nest", error.Message, StringComparison.Ordinal);
        Assert.Empty(document.Pages);
    }

    [Fact]
    public void Tagged_output_has_an_FENote_after_the_paragraph_referenced_both_ways_from_the_marker_link()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default };
        flow.Add(new Paragraph([new TextRun(string.Concat(Enumerable.Repeat(Words, 2))), new Footnote("The note.", body), new TextRun(" " + Words)], body));
        flow.Add(new Paragraph("After", body));

        flow.Render(document);

        using PdfDocument reopened = PdfDocument.Open(FlowBuildingBlockTests.Saved(document));
        Assert.Equal("Document(P(Link),FENote(Lbl,P),P)", FlowBuildingBlockTests.Shape(reopened.StructureTree!.Children));
        PdfStructureElement root = reopened.StructureTree.Children.OfType<PdfStructureElement>().Single();
        PdfStructureElement note = root.Children.OfType<PdfStructureElement>().ElementAt(1);
        PdfStructureElement link = root.Children.OfType<PdfStructureElement>().First().Children.OfType<PdfStructureElement>().Single();
        Assert.Equal(note, Assert.Single(link.References));
        Assert.Equal(link, Assert.Single(note.References));
        Assert.Equal("footnote-1", System.Text.Encoding.ASCII.GetString(note.Id!.Bytes));
        Assert.Equal(new CosName("Footnote"), note.GetAttributeValue(new CosName("FENote"), new CosName("NoteType")));
        Assert.Equal(0, FlowContentRecorder.Record(reopened.Pages[0]).Untagged);
        Assert.Contains(GridFlowTests.Flatten(reopened.ExtractLayout().Root), node => node.Kind == LayoutNodeKind.Note && node.Text.Contains("The note.", StringComparison.Ordinal));
    }

    [Fact]
    public void In_the_PDF_1_7_namespace_the_note_is_role_mapped_to_Note_with_an_ID()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default.WithNamespace(FlowStructureNamespace.Pdf17) };
        flow.Add(new Paragraph([new TextRun("Cited"), new Footnote("The note.", body)], body));

        flow.Render(document);

        using PdfDocument reopened = PdfDocument.Open(FlowBuildingBlockTests.Saved(document));
        PdfStructureElement note = reopened.StructureTree!.Children.OfType<PdfStructureElement>().Single().Children.OfType<PdfStructureElement>().ElementAt(1);
        Assert.Equal("FENote", note.StructureType!.Value);
        Assert.Equal("Note", note.StandardType!.Name);
        Assert.NotNull(note.Id);
    }

    [Fact]
    public void A_document_with_footnotes_saved_as_PDF_UA_2_validates_with_no_violations()
    {
        using PdfDocument document = PdfUAFlowTests.NewDocument();
        ParagraphStyle body = GridFlowTests.Embedded(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default.WithLanguage("en-US").WithTitle("Notes") };
        flow.Add(new Paragraph("Report", body) { StructureType = "H1" });
        flow.Add(new Paragraph([new TextRun("A claim"), new Footnote("Its source.", body), new TextRun(" and another"), new Footnote("Another source.", body)], body));
        flow.Render(document);

        byte[] saved = PdfUAFlowTests.Saved(document, new PdfSaveOptions().WithPdfUAConformance(PdfUAConformance.PdfUA2));

        Assert.DoesNotContain(document.Diagnostics, diagnostic => diagnostic.Severity != DiagnosticSeverity.Information);
        using PdfDocument reopened = PdfDocument.Open(saved);
        Assert.Empty(reopened.ValidatePdfUA().Violations);
    }

    [Fact]
    public void A_document_with_footnotes_saved_as_PDF_UA_1_validates_with_no_violations()
    {
        using PdfDocument document = PdfUAFlowTests.NewDocument();
        ParagraphStyle body = GridFlowTests.Embedded(document);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default.WithLanguage("en-US").WithTitle("Notes").WithNamespace(FlowStructureNamespace.Pdf17) };
        flow.Add(new Paragraph([new TextRun("A claim"), new Footnote("Its source.", body)], body));
        flow.Render(document);

        byte[] saved = PdfUAFlowTests.Saved(document, new PdfSaveOptions().WithPdfUAConformance(PdfUAConformance.PdfUA1));

        Assert.Empty(document.Diagnostics.Where(diagnostic => diagnostic.Severity != DiagnosticSeverity.Information).Select(diagnostic => diagnostic.Message));
        using PdfDocument reopened = PdfDocument.Open(saved);
        Assert.Empty(reopened.ValidatePdfUA().Violations);
    }

    [Fact]
    public void The_builder_adds_footnotes_in_a_smaller_size_with_the_chosen_numbering()
    {
        using PdfDocument built = PdfDocument.Create(BuilderTestSupport.Options(), doc => doc
            .WithFootnotes(FootnoteStyle.Default.WithNumbering(ListNumbering.UpperRoman).WithSeparator(Length.Zero))
            .Content(c =>
            {
                c.Paragraph(t =>
                {
                    t.Text("Claim");
                    t.Footnote("Source one.");
                    t.Text(" and more");
                    t.Footnote(note => note.Paragraph("Source two."));
                });
            }));

        FlowContentRecorder recorder = FlowContentRecorder.Record(built.Pages[0]);
        Assert.StartsWith("ClaimI and moreII", recorder.BodyText, StringComparison.Ordinal);
        Assert.Contains("ISource one.IISource two.", recorder.BodyText, StringComparison.Ordinal);
        Assert.Empty(recorder.Strokes);
        double bodySize = recorder.Glyphs.First(glyph => glyph.Text == "C").Size;
        Assert.Equal(bodySize * 0.8, recorder.Glyphs.First(glyph => glyph.Text == "S").Size, 4);
        Assert.Equal("Document(P(Link,Link),FENote(Lbl,P),FENote(Lbl,P))", FlowBuildingBlockTests.Shape(built.StructureTree!.Children));
    }

    [Fact]
    public void A_flow_without_footnotes_floats_or_grids_lays_out_as_before()
    {
        // The paginator's footnote and float paths stay idle: the same content stream as without them in the build.
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var flow = new FlowDocument(PageSetup.Letter);
        for (int line = 0; line < 70; line++)
        {
            flow.Add(new Paragraph($"Line {line} " + Words, body));
        }

        FlowLayoutResult result = flow.Render(document);

        Assert.True(result.Pages.Count > 1);
        Assert.Empty(result.Anchors);
        Assert.All(result.Pages, page => Assert.Empty(FlowContentRecorder.Record(page).Strokes));
    }

    [Fact]
    public Task One_page_with_footnotes_matches_its_snapshot()
    {
        using PdfDocument document = FlowBuildingBlockTests.NewDocument();
        ParagraphStyle body = Body(document);
        var small = new ParagraphStyle(body.Font, 8);
        var flow = new FlowDocument(PageSetup.Letter) { Tagging = FlowTagging.Default };
        flow.Add(new Paragraph([new TextRun("Footnotes cite sources"), new Footnote("First source, page 12.", small), new TextRun(" without breaking the text."), new Footnote("Second source.", small)], body));
        flow.Add(new Paragraph(Words, body));
        flow.Render(document);

        return VerifyXunit.Verifier.Verify(GridFlowTests.Snapshot(FlowBuildingBlockTests.Saved(document)));
    }

    private static string Body(FlowContentRecorder recorder) =>
        string.Concat(recorder.Glyphs.Where(glyph => glyph.Y > 100).Select(glyph => glyph.Text));

    private static ParagraphStyle Body(PdfDocument document) => new(document.GetStandard14Font(Standard14Font.Helvetica), 10);
}
