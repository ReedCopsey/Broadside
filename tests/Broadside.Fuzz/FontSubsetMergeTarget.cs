namespace Broadside.Fuzz;

/// <summary>
/// The <c>font-subset-merge</c> target (issue #731): the input is a whole file, saved once as it is and once with
/// <see cref="PdfSaveOptions.MergeFontSubsets"/>. Invariants: neither save throws; both saved files reopen with the same number of
/// pages; and every glyph a page shows in a font that shows its code (a glyph other than 0) extracts the same text and advances the
/// same from both, so no merge changes what a code means (the corpus files <c>duplicate-font-subsets.pdf</c> and <c>duplicate-simple-font-subsets.pdf</c> seed merges of every kind).
/// </summary>
/// <remarks>ISO 32000-2 §9.9.2, §9.6.5, §9.7.4 and §9.10.</remarks>
internal static class FontSubsetMergeTarget
{
    public static void Target(ReadOnlySpan<byte> data)
    {
        using PdfDocument? document = FuzzTargets.OpenOrNull(data);
        if (document is null)
        {
            return;
        }

        byte[] plain;
        try
        {
            plain = Save(document, new PdfSaveOptions());
        }
        catch (NotSupportedException)
        {
            // The documented outcome for what a save cannot write (data its credentials do not decrypt, an integrity MAC it cannot keep).
            return;
        }

        // The save that could write the document as it is writes it with its fonts merged.
        byte[] merged = Save(document, new PdfSaveOptions().WithMergeFontSubsets(true));
        using PdfDocument? left = FuzzTargets.OpenOrNull(plain);
        using PdfDocument? right = FuzzTargets.OpenOrNull(merged);
        if (left is null || right is null || left.Pages.Count != right.Pages.Count)
        {
            throw new InvalidOperationException("The merged save does not reopen with the pages of the plain save.");
        }

        for (int index = 0; index < Math.Min(left.Pages.Count, 8); index++)
        {
            Text.TextPage before = left.Pages[index].ExtractText();
            Text.TextPage after = right.Pages[index].ExtractText();
            if (before.Glyphs.Count != after.Glyphs.Count)
            {
                throw new InvalidOperationException($"Page {index + 1} extracts {after.Glyphs.Count} glyphs after the fonts merged, {before.Glyphs.Count} before.");
            }

            for (int glyph = 0; glyph < before.Glyphs.Count; glyph++)
            {
                // A code its own font draws as glyph 0 is not one the font shows (FontSubsetMerge: "shown" comes from the font's own
                // objects), so the merged font may give it another font's glyph, width and text.
                Text.TextGlyph old = before.Glyphs[glyph];
                Text.TextGlyph now = after.Glyphs[glyph];
                if (!Shows(old))
                {
                    continue;
                }

                string oldText = before.Text.Substring(old.TextStart, old.TextLength);
                string newText = after.Text.Substring(now.TextStart, now.TextLength);
                if (!string.Equals(oldText, newText, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Glyph {glyph} of page {index + 1} extracts \"{newText}\" after the fonts merged, \"{oldText}\" before.");
                }

                if (Math.Abs(old.Advance.X - now.Advance.X) > 1e-6 || Math.Abs(old.Advance.Y - now.Advance.Y) > 1e-6)
                {
                    throw new InvalidOperationException($"Glyph {glyph} of page {index + 1} advances otherwise after the fonts merged.");
                }
            }
        }
    }

    /// <summary>Whether the glyph's own font selects a glyph other than 0 for its code (an embedded program's glyph, §9.6.5, §9.7.4.2).</summary>
    private static bool Shows(Text.TextGlyph glyph) => glyph.Font switch
    {
        Fonts.PdfTrueTypeFont font => font.Program is not null && font.GetGlyphId((byte)glyph.CharacterCode) > 0,
        Fonts.PdfType1Font font => font.Program is not null && font.GetGlyphId((byte)glyph.CharacterCode) > 0,
        Fonts.PdfType0Font { DescendantFont: { Program: not null } descendant } => descendant.GetGlyphId((int)glyph.CharacterCode) > 0,
        _ => true,
    };

    private static byte[] Save(PdfDocument document, PdfSaveOptions options)
    {
        using var output = new MemoryStream();
        document.Save(output, options.WithUpdateModificationDate(false));
        return output.ToArray();
    }
}
