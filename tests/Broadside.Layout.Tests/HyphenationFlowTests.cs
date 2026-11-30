using System.Text;
using Broadside.Fonts;
using Broadside.Layout.Flow;
using Broadside.Objects;
using Broadside.Text;
using static Broadside.Layout.Tests.Builder.BuilderTestSupport;

namespace Broadside.Layout.Tests;

/// <summary>
/// Automatic hyphenation in flow layout (<see cref="Hyphenation"/>): a word that does not fit breaks at a hyphenation point of its
/// language's hyphenator and shows a hyphen, exactly as at a soft hyphen; the broken word reads back whole through
/// <c>ActualText</c> (ISO 32000-2 §14.9.4); and text that is not hyphenated lays out byte for byte as without hyphenation. Courier
/// advances 600/1000 em: at 10 points, 20 characters fill the 120-point measure.
/// </summary>
public sealed class HyphenationFlowTests
{
    private const string English =
        "Hyphenation lets justified paragraphs in narrow columns avoid enormous gaps between representative words of international documents.";

    private const string German =
        "Die Donaudampfschifffahrtsgesellschaft veröffentlicht regelmäßig Fahrpläne für Schiffsreisen auf der Donau.";

    private static readonly PageSetup Narrow = new(264, 600, new PageMargins(72, 72, 72, 72));

    [Fact]
    public void A_justified_narrow_column_breaks_inside_words()
    {
        using PdfDocument document = LayOut(English, "en-US", HyphenationPatterns.Default, TextAlignment.Justify);
        string[] shown = ShownLines(document);

        Assert.Contains(shown, static line => line.EndsWith('-'));
        Assert.Contains("between representa-", shown);
        Assert.All(FlowContentRecorder.Record(document.Pages[0]).Glyphs, static glyph => Assert.InRange(glyph.X + glyph.Advance, 72, 192 + 0.001));
        Assert.True(shown.Length < Lines(English, "en-US", null).Length, "Hyphenation saves lines.");
    }

    [Fact]
    public void Text_that_is_not_hyphenated_lays_out_byte_for_byte_as_without_hyphenation()
    {
        byte[] plain = Bytes(English, "en-US", null);

        Assert.Equal(plain, Bytes(English, "en-US", Hyphenation.None));
        Assert.Equal(Bytes(English, "fr", null), Bytes(English, "fr", Hyphenation.None.WithHyphenator("de", HyphenationPatterns.For("de")!)));
        Assert.Equal(Bytes("Short words fit.", "en-US", null), Bytes("Short words fit.", "en-US", HyphenationPatterns.Default));
    }

    [Fact]
    public void Extraction_returns_the_hyphenated_words_unbroken()
    {
        using PdfDocument document = LayOut(English, "en-US", HyphenationPatterns.Default, TextAlignment.Justify);
        Assert.Contains(ShownLines(document), static line => line.EndsWith('-'));

        string extracted = Normalize(document.Pages[0].ExtractText().PlainText);

        Assert.Equal(Normalize(English), extracted);
    }

    [Fact]
    public void A_tagged_document_reads_back_whole_words_too()
    {
        using PdfDocument pdf = PdfDocument.Create(Options(), doc => doc
            .WithLanguage("en-US")
            .WithHyphenation(HyphenationPatterns.Default)
            .Section(s => s.Size(264, 600).Margins(72).Content(c =>
            {
                c.Paragraph(English).Justify();
                c.Paragraph(English).Justify().Hyphenate(false);
            })));
        using PdfDocument reopened = PdfDocument.Open(Save(pdf));
        string[] shown = ShownLines(reopened);

        Assert.Contains(shown, static line => line.EndsWith('-'));
        Assert.Equal(Normalize(English + " " + English), Normalize(reopened.Pages[0].ExtractText().PlainText));

        // The second paragraph, with hyphenation off, ends no line in a hyphen.
        int second = Array.FindLastIndex(shown, static line => line.StartsWith("Hyphenation", StringComparison.Ordinal));
        Assert.DoesNotContain(shown[second..], static line => line.EndsWith('-'));
    }

    [Fact]
    public void No_more_lines_in_a_row_than_the_limit_end_in_a_hyphen()
    {
        const string longText = "Internationalization representatives characteristically misunderstand responsibilities incomprehensibly.";

        foreach (int limit in new[] { 1, 2 })
        {
            string[] shown = Lines(longText, "en-US", HyphenationPatterns.Default.WithMaxConsecutiveLines(limit));
            int run = 0;
            foreach (string line in shown)
            {
                run = line.EndsWith('-') ? run + 1 : 0;
                Assert.True(run <= limit, $"{run} hyphenated lines in a row with a limit of {limit}: {string.Join(" | ", shown)}");
            }

            Assert.Contains(shown, static line => line.EndsWith('-'));
        }
    }

    [Fact]
    public void A_language_without_a_hyphenator_gets_no_points()
    {
        Assert.DoesNotContain(Lines(English, "ru", HyphenationPatterns.Default), static line => line.EndsWith('-'));
        Assert.DoesNotContain(Lines(English, null, HyphenationPatterns.Default), static line => line.EndsWith('-'));
    }

    [Fact]
    public void A_run_language_wins_over_the_paragraph_language()
    {
        using PdfDocument document = PdfDocument.Create();
        document.Pages.RemoveAt(0);
        PdfCanvasFont courier = document.GetStandard14Font(Standard14Font.Courier);
        var flow = new FlowDocument(Narrow);
        flow.Add(new Paragraph(
            [new TextRun("Englisch: "), new TextRun("representative") { Language = "en-US" }],
            new ParagraphStyle(courier, 10).WithHyphenation(HyphenationPatterns.Default))
        { Language = "ru" });
        flow.Render(document);
        using PdfDocument reopened = PdfDocument.Open(Save(document));

        Assert.Contains("Englisch: represen-", ShownLines(reopened));
    }

    [Fact]
    public void Words_with_a_hyphen_soft_hyphen_or_digit_keep_only_their_own_points()
    {
        string[] shown = Lines("aaaaaaaaaaaa self-representation aaaaaaaaaaaa repre­sentation aaaaaaaaaaa representation2", "en-US", HyphenationPatterns.Default);

        Assert.Contains("aaaaaaaaaaaa self-", shown);
        Assert.Contains("aaaaaaaaaaaa repre-", shown);
        Assert.Contains("representation2", shown);
    }

    [Fact]
    public void A_table_cell_narrower_than_a_word_hyphenates_it()
    {
        using PdfDocument pdf = PdfDocument.Create(Options(), doc => doc
            .WithLanguage("de")
            .WithHyphenation(HyphenationPatterns.Default)
            .Content(c => c.Table(t =>
            {
                t.Columns(Length.Points(70), Length.Points(300));
                t.Row("Donaudampfschifffahrtsgesellschaft", "Reederei");
            })));
        using PdfDocument reopened = PdfDocument.Open(Save(pdf));

        Assert.Contains(ShownLines(reopened), static line => line.EndsWith('-'));
        Assert.Contains("Donaudampfschifffahrtsgesellschaft", reopened.Pages[0].ExtractText().PlainText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("English", "en-US")]
    [InlineData("German", "de-CH")]
    public Task A_hyphenated_paragraph_matches_its_snapshot(string name, string language)
    {
        using PdfDocument document = LayOut(name == "English" ? English : German, language, HyphenationPatterns.Default, TextAlignment.Justify);
        string shown = string.Join('\n', ShownLines(document));
        string extracted = document.Pages[0].ExtractText().PlainText.ReplaceLineEndings("\n");
        string content = PageContent(document);

        return VerifyXunit.Verifier.Verify($"== shown ==\n{shown}\n== extracted ==\n{extracted}\n== content ==\n{content}").UseParameters(name, language);
    }

    private static string[] Lines(string paragraph, string? language, Hyphenation? hyphenation)
    {
        using PdfDocument document = LayOut(paragraph, language, hyphenation, TextAlignment.Left);
        return ShownLines(document);
    }

    private static byte[] Bytes(string paragraph, string? language, Hyphenation? hyphenation)
    {
        using PdfDocument document = LayOut(paragraph, language, hyphenation, TextAlignment.Justify, reopen: false);
        return Save(document);
    }

    private static PdfDocument LayOut(string paragraph, string? language, Hyphenation? hyphenation, TextAlignment alignment, bool reopen = true)
    {
        PdfDocument document = PdfDocument.Create(Options());
        document.Pages.RemoveAt(0);
        PdfCanvasFont courier = document.GetStandard14Font(Standard14Font.Courier);
        var flow = new FlowDocument(Narrow);
        flow.Add(new Paragraph(paragraph, new ParagraphStyle(courier, 10).WithAlignment(alignment).WithHyphenation(hyphenation)) { Language = language });
        flow.Render(document);
        if (!reopen)
        {
            return document;
        }

        byte[] saved = Save(document);
        document.Dispose();
        return PdfDocument.Open(saved);
    }

    /// <summary>The glyphs each line shows, as painted (a hyphen at a break included), from top to bottom.</summary>
    private static string[] ShownLines(PdfDocument document) =>
        [.. FlowContentRecorder.Record(document.Pages[0]).Glyphs
            .Where(static glyph => glyph.Artifact is null)
            .GroupBy(static glyph => Math.Round(glyph.Y, 1))
            .OrderByDescending(static line => line.Key)
            .Select(static line => string.Concat(line.Select(static glyph => glyph.Text)).Trim())];

    /// <summary>The page's content stream, decoded.</summary>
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

    private static string Normalize(string text) => string.Join(' ', text.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));
}
