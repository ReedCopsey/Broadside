using System.Globalization;
using Broadside.Diagnostics;
using Broadside.Fonts;
using Broadside.Objects;
using Broadside.Writing;

namespace Broadside;

/// <content>Embedding the fonts a document does not embed (issue #669).</content>
public sealed partial class PdfDocument
{
    /// <summary>Embeds every non-embedded Type 1 and TrueType font of the document; see <see cref="EmbedFonts(PdfFontEmbeddingOptions)"/>.</summary>
    /// <returns>The fonts embedded and those left unembedded, with the reason.</returns>
    /// <exception cref="DiagnosticException">In strict mode, when a font in scope cannot be embedded; the document is left as it was.</exception>
    /// <remarks>ISO 32000-2 §9.6.2.2, §9.7.5, §9.7.6, §9.9.1, §9.9.2 and §9.10.3.</remarks>
    public PdfFontEmbedding EmbedFonts() => EmbedFonts(new PdfFontEmbeddingOptions());

    /// <summary>
    /// Embeds the non-embedded Type 1, MMType1 and TrueType fonts the pages in scope use, as subsets of the programs the document's
    /// font resolvers draw them with, without converting the document to PDF/A.
    /// </summary>
    /// <param name="options">Which pages, and whether fonts named after a standard 14 font are embedded.</param>
    /// <returns>The fonts embedded and those left unembedded, with the reason.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfFontEmbeddingOptions.Pages"/> is outside the document's pages.</exception>
    /// <exception cref="DiagnosticException">In strict mode, when a font in scope cannot be embedded; the document is left as it was.</exception>
    /// <remarks>
    /// <para>
    /// ISO 32000-2 §9.9.1 and §9.9.2: each font is replaced, in every resource dictionary in scope that names it, by a Type 0 font
    /// (§9.7.6) whose embedded one-byte CMap (§9.7.5.4) maps each code of the original encoding to the glyph it rendered with, over a
    /// subset CIDFont shared by every font that uses the same program, with a ToUnicode CMap (§9.10.3) that keeps the text it
    /// extracts to. A font several resource dictionaries share is converted once. The program is the one
    /// <see cref="PdfSimpleFont.Substitute"/> gives: configure <c>UseStandard14Fonts</c> (package <c>Broadside.Fonts.Standard14</c>),
    /// <see cref="PdfOptions.UseSystemFontResolver"/> or <see cref="PdfOptions.UseFontResolver"/>. The embedded TrueType or CFF subset
    /// raises the version a save writes as embedding a program always does.
    /// </para>
    /// <para>
    /// The original font dictionaries stay in the file, unreferenced; a save with <see cref="PdfSaveOptions.RemoveUnreachableObjects"/>
    /// drops them. <see cref="PdfFont"/> views of them stay valid. Text drawn in render mode 3 (invisible) counts as shown, so
    /// extraction keeps working. A font the pages outside the scope share with those in it keeps every glyph both show.
    /// </para>
    /// <para>
    /// Left unembedded, and listed in <see cref="PdfFontEmbedding.NotEmbedded"/>: a font no resolver has a program for, one whose
    /// program is a Type 1 program, one whose program's <c>OS/2</c> <c>fsType</c> restricts embedding, one whose program lacks a
    /// glyph the text shows, and one whose widths differ from its program's where two of its codes select one glyph at different
    /// widths. A font whose <c>Widths</c> differ from its program's is embedded over a CIDFont of its own whose <c>W</c> (§9.7.4.3)
    /// holds the font's widths, so the text keeps its positions; its glyphs are drawn at their own shapes, not stretched to the widths
    /// as a substitute is. Type 0 fonts over a non-embedded CIDFont are out of scope and left as they are, as are the default
    /// resources of an interactive form (<c>AcroForm</c> <c>DR</c>). A mutation of this document: not thread-safe.
    /// </para>
    /// </remarks>
    public PdfFontEmbedding EmbedFonts(PdfFontEmbeddingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        (int first, int count) = (options.Pages ?? Range.All).GetOffsetAndLength(Pages.Count);
        var changes = new CosChangeLog();
        IReadOnlyList<FontEmbeddingOutcome> outcomes;
        using (changes.Record())
        {
            var embedder = new FontEmbedder(this, "Broadside");
            embedder.CollectPages(first, count);
            outcomes = embedder.Embed(options.IncludeStandard14 ? null : static font => !IsStandard14Name(font), keepWidths: true);
        }

        List<string> embedded = [], notEmbedded = [];
        foreach (FontEmbeddingOutcome outcome in outcomes)
        {
            if (outcome.Problem == FontEmbeddingProblem.None)
            {
                embedded.Add(string.Create(CultureInfo.InvariantCulture, $"{outcome.Name} ({Describe(outcome.Outlines)} subset of {outcome.Substitute}, {outcome.Glyphs} glyph{(outcome.Glyphs == 1 ? string.Empty : "s")})"));
            }
            else
            {
                notEmbedded.Add($"{outcome.Name}: {Reason(outcome)}");
            }
        }

        if (notEmbedded.Count > 0)
        {
            if (_diagnostics.IsStrict)
            {
                changes.Revert();
            }

            _diagnostics.Report(FontDiagnostics.FontNotEmbeddable, DiagnosticSeverity.Warning, $"Fonts left unembedded: {string.Join("; ", notEmbedded)}.");
        }

        return new PdfFontEmbedding(embedded, notEmbedded);
    }

    private static bool IsStandard14Name(PdfSimpleFont font) =>
        font.BaseFont is { } name && Standard14Data.TryMatch(name, out _, out bool isAlias) && !isAlias;

    private static string Describe(EmbeddedOutlines outlines) => outlines switch
    {
        EmbeddedOutlines.TrueType => "TrueType",
        EmbeddedOutlines.OpenTypeCff => "OpenType CFF",
        _ => "CFF",
    };

    private static string Reason(FontEmbeddingOutcome outcome) => outcome.Problem switch
    {
        FontEmbeddingProblem.NoProgram => "no font resolver supplied a program (configure UseStandard14Fonts, PdfOptions.UseSystemFontResolver or PdfOptions.UseFontResolver)",
        FontEmbeddingProblem.Type1Program => $"its program {outcome.Substitute} is a Type 1 program, which is not embedded",
        FontEmbeddingProblem.MissingGlyph => string.Create(CultureInfo.InvariantCulture, $"its program {outcome.Substitute} has no glyph for the code {outcome.Code} the text shows"),
        FontEmbeddingProblem.WidthConflict => string.Create(CultureInfo.InvariantCulture, $"its code {outcome.Code} selects a glyph of {outcome.Substitute} that another of its codes shows at a different width"),
        FontEmbeddingProblem.NoGlyphs => $"its program {outcome.Substitute} has no glyph for any of its codes",
        _ => $"its program {outcome.Substitute} cannot be embedded: {outcome.Detail}",
    };
}
