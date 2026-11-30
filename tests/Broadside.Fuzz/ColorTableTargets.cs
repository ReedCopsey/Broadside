using Broadside.Fonts;
using Broadside.Fonts.Color;
using Broadside.Fonts.TrueType;
using Broadside.Graphics;
using Broadside.TestSupport;

namespace Broadside.Fuzz;

/// <summary>
/// The color table targets (issue #685): <c>colr</c> (COLR and CPAL), <c>sbix</c> and <c>cbdt</c> (CBLC and CBDT). An input that is
/// an sfnt program is read through its own tables; any other input is a list of byte edits (<c>position</c>, <c>value</c> pairs)
/// applied to synthesized tables that use every structure (<see cref="ColorTableBuilder"/>), so mutated corpus files explore the
/// tables' structure rather than failing on the first header field. Every lookup must stay in the table and every decoded value be
/// finite; nothing may throw.
/// </summary>
/// <remarks>
/// ISO 32000-2 §9.6.4; OpenType specification, "COLR", "CPAL", "sbix", "CBLC" and "CBDT". Lenient mode: malformed data is reported
/// to the context and dropped, never thrown.
/// </remarks>
internal static class ColorTableTargets
{
    private const int MaxGlyphs = 1024;

    private static readonly byte[] ColrTemplate = ColorTableBuilder.ColrV1();
    private static readonly byte[] CpalTemplate = ColorTableBuilder.Cpal();
    private static readonly byte[] SbixTemplate = ColorTableBuilder.Sbix(ColorTableBuilder.GlyphCount);
    private static readonly (byte[] Cblc, byte[] Cbdt) CbdtTemplate = ColorTableBuilder.Cbdt(20);

    /// <summary>The <c>colr</c> target: decodes the paint graph of every base glyph and of glyphs 0 to 1,023, looks up every palette entry and clip box.</summary>
    public static void Colr(ReadOnlySpan<byte> data)
    {
        byte[] colr, cpal;
        if (Sfnt(data) is { } sfnt)
        {
            if (!sfnt.TryGetTable(SfntFile.Tag("COLR"), out ReadOnlyMemory<byte> table))
            {
                return;
            }

            colr = table.ToArray();
            cpal = sfnt.TryGetTable(SfntFile.Tag("CPAL"), out ReadOnlyMemory<byte> palette) ? palette.ToArray() : [];
        }
        else
        {
            colr = Edit(ColrTemplate, data);
            cpal = Edit(CpalTemplate, data);
        }

        var context = new FontProgramContext();
        if (CpalTable.Read(cpal, context) is { } palettes)
        {
            for (int palette = -1; palette <= Math.Min(palettes.PaletteCount, 16); palette++)
            {
                for (int entry = -1; entry <= Math.Min(palettes.EntryCount, 256); entry++)
                {
                    _ = palettes.TryGetColor(palette, entry, out _);
                }
            }
        }

        if (ColrTable.Read(colr, context) is not { } table2)
        {
            return;
        }

        foreach (int glyph in table2.BaseGlyphs().Take(MaxGlyphs).Concat(Enumerable.Range(0, MaxGlyphs)))
        {
            if (table2.GetPaint(glyph, out string? problem) is { } paint)
            {
                Check(paint, 0);
            }
            else if (problem is null && table2.HasColor(glyph))
            {
                throw new InvalidOperationException($"Glyph {glyph} is a color glyph without a paint or a problem.");
            }

            if (table2.TryGetClipBox(glyph, out PdfRectangle box) && !(double.IsFinite(box.Left) && double.IsFinite(box.Top)))
            {
                throw new InvalidOperationException("A clip box is not finite.");
            }
        }
    }

    /// <summary>The <c>sbix</c> target: every glyph in every strike, and the strike chosen for several sizes.</summary>
    public static void Sbix(ReadOnlySpan<byte> data)
    {
        byte[] sbix;
        int glyphs;
        if (Sfnt(data) is { } sfnt)
        {
            if (!sfnt.TryGetTable(SfntFile.Tag("sbix"), out ReadOnlyMemory<byte> table))
            {
                return;
            }

            sbix = table.ToArray();
            glyphs = sfnt.TryGetTable(SfntFile.Tag("maxp"), out ReadOnlyMemory<byte> maxp) && maxp.Length >= 6 ? (maxp.Span[4] << 8) | maxp.Span[5] : 0;
        }
        else
        {
            sbix = Edit(SbixTemplate, data);
            glyphs = ColorTableBuilder.GlyphCount;
        }

        if (SbixTable.Read(sbix, glyphs, new FontProgramContext()) is not { } strikes)
        {
            return;
        }

        for (int glyph = -1; glyph <= Math.Min(glyphs, MaxGlyphs); glyph++)
        {
            for (int strike = -1; strike <= strikes.StrikeSizes.Length; strike++)
            {
                if (strikes.TryGetBitmap(glyph, strike, out ColorBitmap bitmap))
                {
                    Check(bitmap, sbix.Length);
                }
            }

            _ = strikes.HasColor(glyph);
        }

        Strikes(strikes.StrikeSizes);
    }

    /// <summary>The <c>cbdt</c> target: every glyph in every strike of CBLC, read from CBDT.</summary>
    public static void Cbdt(ReadOnlySpan<byte> data)
    {
        byte[] cblc, cbdt;
        if (Sfnt(data) is { } sfnt)
        {
            if (!sfnt.TryGetTable(SfntFile.Tag("CBLC"), out ReadOnlyMemory<byte> locations) || !sfnt.TryGetTable(SfntFile.Tag("CBDT"), out ReadOnlyMemory<byte> images))
            {
                return;
            }

            (cblc, cbdt) = (locations.ToArray(), images.ToArray());
        }
        else
        {
            (cblc, cbdt) = (Edit(CbdtTemplate.Cblc, data), Edit(CbdtTemplate.Cbdt, data[(data.Length / 2)..]));
        }

        if (CbdtTable.Read(cblc, cbdt, new FontProgramContext()) is not { } strikes)
        {
            return;
        }

        for (int glyph = -1; glyph <= MaxGlyphs; glyph++)
        {
            for (int strike = -1; strike <= strikes.StrikeSizes.Length; strike++)
            {
                if (strikes.TryGetBitmap(glyph, strike, out ColorBitmap bitmap))
                {
                    Check(bitmap, cbdt.Length);
                }
            }
        }

        Strikes(strikes.StrikeSizes);
    }

    private static SfntFile? Sfnt(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && SfntFile.IsKnownVersion((uint)((data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3]))
            ? SfntFile.Open(data.ToArray(), new FontProgramContext())
            : null;

    /// <summary>A copy of <paramref name="template"/> with each (position, value) pair of <paramref name="edits"/> written into it.</summary>
    private static byte[] Edit(byte[] template, ReadOnlySpan<byte> edits)
    {
        byte[] copy = (byte[])template.Clone();
        for (int index = 0; index + 2 < edits.Length && index < 4096; index += 3)
        {
            copy[((edits[index] << 8) | edits[index + 1]) % copy.Length] = edits[index + 2];
        }

        return copy;
    }

    private static void Strikes(ReadOnlySpan<int> sizes)
    {
        foreach (double size in (ReadOnlySpan<double>)[0, 1, 12, 24, 100, 1000])
        {
            int strike = ColorBitmap.ChooseStrike(sizes, size);
            if (strike < -1 || strike >= sizes.Length || (sizes.Length > 0 && strike < 0))
            {
                throw new InvalidOperationException($"The strike chosen for {size} is {strike} of {sizes.Length}.");
            }
        }
    }

    private static void Check(ColorBitmap bitmap, int tableLength)
    {
        if (bitmap.Width <= 0 || bitmap.Height <= 0 || bitmap.PixelsPerEm <= 0 || bitmap.Data.Length > tableLength || !double.IsFinite(bitmap.Left) || !double.IsFinite(bitmap.Bottom))
        {
            throw new InvalidOperationException("A bitmap was found with no size, no strike size, or more data than its table.");
        }
    }

    private static void Check(ColrPaint paint, int depth)
    {
        if (depth > ColrTable.MaxDepth + 1)
        {
            throw new InvalidOperationException("A paint graph is deeper than the limit.");
        }

        switch (paint)
        {
            case ColrLayersPaint layers:
                foreach (ColrPaint layer in layers.Layers)
                {
                    Check(layer, depth + 1);
                }

                break;
            case ColrGlyphPaint glyph:
                Check(glyph.Paint, depth + 1);
                break;
            case ColrTransformPaint transform:
                if (!double.IsFinite(transform.Matrix.Determinant))
                {
                    throw new InvalidOperationException("A transform is not finite.");
                }

                Check(transform.Paint, depth + 1);
                break;
            case ColrCompositePaint composite:
                Check(composite.Source, depth + 1);
                Check(composite.Backdrop, depth + 1);
                break;
            case ColrSolidPaint solid when !double.IsFinite(solid.Alpha):
                throw new InvalidOperationException("A solid alpha is not finite.");
        }
    }
}
