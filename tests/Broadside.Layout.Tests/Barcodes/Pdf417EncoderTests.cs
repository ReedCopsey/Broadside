using System.Text;
using Broadside.Graphics;
using Broadside.Layout.Flow;
using Broadside.Layout.Tests.Builder;
using Broadside.Rendering;
using ZXing;
using ZXing.Common;

namespace Broadside.Layout.Tests.Barcodes;

/// <summary>
/// PDF417 (ISO/IEC 15438) (issue #730): the codeword pattern tables checked from first principles, the Reed-Solomon field, the
/// compaction modes, the row layout, and round trips through ZXing.Net (a test-only, independent decoder) for every compaction mode at
/// every error correction level.
/// </summary>
public sealed class Pdf417EncoderTests
{
    /// <summary>The image pixels per module the ZXing round trips use.</summary>
    private const int Scale = 2;

    /// <summary>The white margin around the symbol in the ZXing images, in modules.</summary>
    private const int Margin = 10;

    public static TheoryData<string, int> ModesAndLevels
    {
        get
        {
            TheoryData<string, int> data = [];
            foreach (string mode in Samples.Keys)
            {
                for (int level = 0; level <= 8; level++)
                {
                    data.Add(mode, level);
                }
            }

            return data;
        }
    }

    private static Dictionary<string, string> Samples { get; } = new()
    {
        ["Text"] = "PDF417 Shipping Label: Rm. 12-B #4 (dock); ok? [yes] ~ {done}!",
        ["Byte"] = new string([.. Enumerable.Range(0, 256).Select(static value => (char)value)]),
        ["Numeric"] = "0123456789012345678901234567890123456789012345678901234567890123456789",
        ["Mixed"] = "Order 7: été \u0001\u0002 serial 4006381333931 then text\r\nend",
    };

    [Fact]
    public void Each_cluster_has_929_distinct_patterns_of_four_bars_and_four_spaces_in_17_modules()
    {
        for (int cluster = 0; cluster < 3; cluster++)
        {
            HashSet<int> seen = [];
            for (int codeword = 0; codeword < BarcodePdf417Tables.CodewordCount; codeword++)
            {
                int pattern = BarcodePdf417Tables.Pattern(cluster, codeword);
                Assert.True(seen.Add(pattern), $"cluster {cluster * 3} repeats a pattern at codeword {codeword}");
                int[] widths = Runs(pattern, 17);
                Assert.Equal(8, widths.Length);
                Assert.Equal(17, widths.Sum());
                Assert.All(widths, static width => Assert.InRange(width, 1, 6));

                // A bar first (the most significant bit is dark) and a space last, so 8 runs alternate bar, space, ...
                Assert.Equal(1, pattern >> 16);
                Assert.Equal(0, pattern & 1);

                // The cluster number from the bar widths: (b1 - b2 + b3 - b4 + 9) mod 9.
                Assert.Equal(cluster * 3, (widths[0] - widths[2] + widths[4] - widths[6] + 9) % 9);
            }

            Assert.Equal(929, seen.Count);
        }
    }

    [Fact]
    public void The_three_clusters_share_no_pattern()
    {
        HashSet<int> all = [];
        for (int cluster = 0; cluster < 3; cluster++)
        {
            for (int codeword = 0; codeword < BarcodePdf417Tables.CodewordCount; codeword++)
            {
                Assert.True(all.Add(BarcodePdf417Tables.Pattern(cluster, codeword)));
            }
        }
    }

    [Fact]
    public void The_start_and_stop_patterns_have_their_bar_and_space_widths()
    {
        Assert.Equal([8, 1, 1, 1, 1, 1, 1, 3], Runs(BarcodePdf417.StartPattern, 17));
        Assert.Equal([7, 1, 1, 3, 1, 1, 1, 2, 1], Runs(BarcodePdf417.StopPattern, 18));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(512)]
    public void The_generator_vanishes_at_3_to_the_1_through_the_count(int count)
    {
        int[] generator = BarcodePdf417.Generator(count);
        Assert.Equal(1, generator[0]);
        for (int power = 1; power <= count; power++)
        {
            Assert.Equal(0, Evaluate(generator, Power3(power)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(8)]
    public void Data_and_error_correction_form_a_codeword_of_zero_syndromes(int level)
    {
        int ecc = 2 << level;
        List<int> data = [];
        BarcodePdf417.Compact(Encoding.Latin1.GetBytes("Syndromes of a Reed-Solomon codeword over GF(929)"), data);
        int[] full = BarcodePdf417.Codewords(data, data.Count + 1 + ecc + 3, ecc);

        Assert.Equal(full.Length - ecc, full[0]);
        Assert.Equal([900, 900, 900], full[(data.Count + 1)..(data.Count + 4)]);
        for (int power = 1; power <= ecc; power++)
        {
            Assert.Equal(0, Evaluate(full, Power3(power)));
        }
    }

    [Fact]
    public void Text_compaction_pairs_submode_values_and_pads_with_29()
    {
        // P D F, ml, 4 1 7, then the pad: (15, 3) (5, 28) (4, 1) (7, 29).
        Assert.Equal([453, 178, 121, 239], Compact("PDF417"));

        // "aB": ll, a, as (one Alpha character), B: (27, 0) (27, 1).
        Assert.Equal([810, 811], Compact("aB"));
    }

    [Fact]
    public void Thirteen_digits_are_compacted_numerically_and_twelve_stay_in_text()
    {
        // 1 followed by the 13 digits, 10000000000000 + 1234567890123 = 11234567890123, in base 900: 17, 110, 836, 811, 223.
        Assert.Equal([902, 17, 110, 836, 811, 223], Compact("1234567890123"));
        Assert.Equal(1 + 6, Compact("123456789012").Length);
    }

    [Fact]
    public void Byte_compaction_writes_6_bytes_as_5_codewords_and_the_rest_one_each()
    {
        int[] six = Compact("\u0001\u0002\u0003\u0004\u0005\u0006");
        Assert.Equal(924, six[0]);
        Assert.Equal(6, six.Length);
        long value = 0;
        foreach (int codeword in six[1..])
        {
            value = (value * 900) + codeword;
        }

        Assert.Equal(0x010203040506L, value);

        int[] seven = Compact("\u0001\u0002\u0003\u0004\u0005\u0006\u0007");
        Assert.Equal(901, seven[0]);
        Assert.Equal([.. six[1..], 7], seven[1..]);
    }

    [Fact]
    public void Every_row_has_the_start_pattern_its_row_indicators_and_the_stop_pattern()
    {
        Barcode barcode = Barcode.Pdf417("Row indicators carry the rows, columns and error correction level.", 3);
        Assert.Equal(BarcodeKind.Pdf417, barcode.Kind);
        Assert.Equal(2, barcode.QuietZone);
        Assert.False(barcode.IsLinear);
        Assert.Equal(0, barcode.Rows % BarcodePdf417.RowHeight);
        int rows = barcode.Rows / BarcodePdf417.RowHeight;
        int columns = ((barcode.Columns - 18) / 17) - 3;
        Assert.Equal(barcode.Columns, BarcodePdf417.Width(columns));
        Assert.InRange(rows, 3, 90);
        Assert.InRange(columns, 1, 30);

        for (int row = 0; row < rows; row++)
        {
            int top = row * BarcodePdf417.RowHeight;
            for (int copy = 1; copy < BarcodePdf417.RowHeight; copy++)
            {
                for (int column = 0; column < barcode.Columns; column++)
                {
                    Assert.Equal(barcode.IsDark(column, top), barcode.IsDark(column, top + copy));
                }
            }

            Assert.Equal(BarcodePdf417.StartPattern, Read(barcode, top, 0, 17));
            Assert.Equal(BarcodePdf417.StopPattern, Read(barcode, top, barcode.Columns - 18, 18));
            (int left, int right) = BarcodePdf417.RowIndicators(row, rows, columns, 3);
            Assert.Equal(BarcodePdf417Tables.Pattern(row % 3, left), Read(barcode, top, 17, 17));
            Assert.Equal(BarcodePdf417Tables.Pattern(row % 3, right), Read(barcode, top, barcode.Columns - 35, 17));
        }
    }

    [Fact]
    public void The_symbol_is_about_three_times_as_wide_as_it_is_tall()
    {
        Barcode barcode = Barcode.Pdf417(new string('x', 300));
        double ratio = barcode.Columns / (double)barcode.Rows;
        Assert.InRange(ratio, 2, 4);
    }

    [Theory]
    [MemberData(nameof(ModesAndLevels))]
    public void Every_compaction_mode_at_every_level_decodes_with_ZXing(string mode, int level)
    {
        string data = Samples[mode];
        Barcode barcode = Barcode.Pdf417(data, level);
        Assert.Equal(data, Decode(barcode));
    }

    [Fact]
    public void Text_outside_Latin1_is_written_as_UTF8_after_an_ECI()
    {
        const string data = "PDF417 中文 Ж";
        Assert.Equal([927, 26], Codewords(data)[..2]);
        Assert.Equal(data, Decode(Barcode.Pdf417(data)));
    }

    [Fact]
    public void A_symbol_drawn_on_a_page_and_rendered_decodes_with_ZXing()
    {
        const string data = "Drawn on a PDF page: 0123456789012345 and text.";
        Barcode barcode = Barcode.Pdf417(data, 4);
        const double module = 1;
        const double pixelsPerPoint = 3;
        double width = (barcode.Columns + (2 * barcode.QuietZone)) * module;
        double height = (barcode.Rows + (2 * barcode.QuietZone)) * module;
        using PdfDocument document = PdfDocument.Create(BuilderTestSupport.Options());
        var box = new PdfRectangle(20, 20, 20 + width, 20 + height);
        using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            canvas.DrawBarcode(barcode, box, new BarcodeOptions().WithBackground(PdfColor.FromGray(1)));
        }

        using PdfDocument reopened = PdfDocument.Open(BuilderTestSupport.Save(document));
        using var rasterizer = new SoftwareRasterizer();
        double pageTop = reopened.Pages[0].MediaBox.Top;
        using Bitmap bitmap = rasterizer.Render(reopened.Pages[0], new RenderOptions().WithScale(pixelsPerPoint));

        // The symbol and 10 points of paper around it, composited over white, green channel as luminance.
        int left = (int)((box.Left - 10) * pixelsPerPoint);
        int top = (int)((pageTop - box.Top - 10) * pixelsPerPoint);
        int pixelsWide = (int)((box.Width + 20) * pixelsPerPoint);
        int pixelsHigh = (int)((box.Height + 20) * pixelsPerPoint);
        byte[] gray = new byte[pixelsWide * pixelsHigh];
        for (int y = 0; y < pixelsHigh; y++)
        {
            Span<byte> row = bitmap.GetRow(top + y);
            for (int x = 0; x < pixelsWide; x++)
            {
                int offset = (left + x) * 4;
                gray[(y * pixelsWide) + x] = (byte)Math.Min(255, row[offset + 1] + 255 - row[offset + 3]);
            }
        }

        Assert.Equal(data, Decode(gray, pixelsWide, pixelsHigh));
    }

    [Fact]
    public void Arguments_are_checked()
    {
        Assert.Throws<ArgumentNullException>(() => Barcode.Pdf417(null!));
        Assert.Throws<ArgumentException>(() => Barcode.Pdf417(string.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => Barcode.Pdf417("x", -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Barcode.Pdf417("x", 9));
        ArgumentException tooLong = Assert.Throws<ArgumentException>(() => Barcode.Pdf417(new string('\u0001', 1200), 8));
        Assert.Contains("928", tooLong.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_largest_symbol_at_level_0_still_fits_and_decodes()
    {
        // 2,600 digits: 59 groups of 44 digits at 15 codewords each and 4 more digits in 2, with the latch, the length descriptor and 2
        // error correction codewords 891 of the 928.
        string digits = string.Concat(Enumerable.Range(0, 2600).Select(static i => (char)('0' + (i * 7 % 10))));
        Barcode barcode = Barcode.Pdf417(digits, 0);
        Assert.Equal(digits, Decode(barcode));
    }

    private static int[] Compact(string text)
    {
        List<int> codewords = [];
        BarcodePdf417.Compact(Encoding.Latin1.GetBytes(text), codewords);
        return [.. codewords];
    }

    private static int[] Codewords(string text)
    {
        List<int> codewords = [];
        if (text.Any(static character => character > 0xFF))
        {
            codewords.AddRange([927, 26]);
            BarcodePdf417.Compact(Encoding.UTF8.GetBytes(text), codewords);
        }
        else
        {
            BarcodePdf417.Compact(Encoding.Latin1.GetBytes(text), codewords);
        }

        return [.. codewords];
    }

    /// <summary>The widths of the runs of equal bits of a pattern, most significant bit first.</summary>
    private static int[] Runs(int pattern, int length)
    {
        List<int> runs = [];
        int previous = -1;
        for (int bit = length - 1; bit >= 0; bit--)
        {
            int value = (pattern >> bit) & 1;
            if (value == previous)
            {
                runs[^1]++;
            }
            else
            {
                runs.Add(1);
                previous = value;
            }
        }

        return [.. runs];
    }

    private static int Read(Barcode barcode, int row, int column, int length)
    {
        int value = 0;
        for (int index = 0; index < length; index++)
        {
            value = (value << 1) | (barcode.IsDark(column + index, row) ? 1 : 0);
        }

        return value;
    }

    private static int Power3(int power)
    {
        int value = 1;
        for (int index = 0; index < power; index++)
        {
            value = value * 3 % 929;
        }

        return value;
    }

    /// <summary>Evaluates a polynomial, coefficients highest degree first, at <paramref name="x"/> in GF(929).</summary>
    private static int Evaluate(IReadOnlyList<int> coefficients, int x)
    {
        long value = 0;
        foreach (int coefficient in coefficients)
        {
            value = ((value * x) + coefficient) % 929;
        }

        return (int)value;
    }

    /// <summary>Draws the module matrix into a grayscale image, white margin included, and decodes it with ZXing.</summary>
    private static string? Decode(Barcode barcode)
    {
        int width = (barcode.Columns + (2 * Margin)) * Scale;
        int height = (barcode.Rows + (2 * Margin)) * Scale;
        byte[] gray = new byte[width * height];
        Array.Fill(gray, (byte)255);
        for (int row = 0; row < barcode.Rows; row++)
        {
            for (int column = 0; column < barcode.Columns; column++)
            {
                if (!barcode.IsDark(column, row))
                {
                    continue;
                }

                for (int y = 0; y < Scale; y++)
                {
                    int start = (((row + Margin) * Scale) + y) * width;
                    gray.AsSpan(start + ((column + Margin) * Scale), Scale).Clear();
                }
            }
        }

        return Decode(gray, width, height);
    }

    private static string? Decode(byte[] gray, int width, int height)
    {
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = false,
            Options = new DecodingOptions
            {
                PossibleFormats = [BarcodeFormat.PDF_417],
                TryHarder = true,
                PureBarcode = false,
            },
        };
        Result? result = reader.Decode(new RGBLuminanceSource(gray, width, height, RGBLuminanceSource.BitmapFormat.Gray8));
        Assert.NotNull(result);
        Assert.Equal(BarcodeFormat.PDF_417, result.BarcodeFormat);
        return result.Text;
    }
}
