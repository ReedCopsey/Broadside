// Module matrices are square grids; a rectangular array reads as the symbol does.
#pragma warning disable CA1814

using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Layout.Flow;
using Broadside.Layout.Tests.Builder;
using Broadside.Rendering;
using ZXing;
using ZXing.Common;

namespace Broadside.Layout.Tests.Barcodes;

/// <summary>
/// Each symbology drawn by <see cref="BarcodeCanvasExtensions.DrawBarcode"/> into a saved PDF, rendered by <see cref="SoftwareRasterizer"/>,
/// sampled at the module centers and read back by <see cref="ReferenceDecoders"/> (issue #631): the painted rectangles reproduce the
/// module matrix exactly, quiet zone included, and the symbol decodes to its data. The same rendered page is also handed to ZXing.Net,
/// a decoder written independently of both the encoders and the reference decoders (issue #734).
/// </summary>
public sealed class BarcodeRoundTripTests
{
    /// <summary>Points per module on the page; rendered at 144 dpi that is four pixels.</summary>
    private const double Module = 2;
    private const double PixelsPerPoint = 2;

    /// <summary>White paper kept around a symbol cropped out for ZXing, in points.</summary>
    private const double Margin = 10;

    public static readonly string[] KindNames = ["Code128", "Gs1128", "Code39", "Ean13", "UpcA", "QrCode", "DataMatrix"];

    public static TheoryData<string> Kinds => [.. KindNames];

    /// <summary>The symbologies read back by ZXing: every one above, and PDF417 (issue #730), whose module-level reading is in <see cref="Pdf417EncoderTests"/>.</summary>
    public static TheoryData<string> ZXingKinds => [.. KindNames, "Pdf417"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_drawn_symbol_renders_to_its_module_matrix_and_decodes_to_its_data(string kind)
    {
        Barcode barcode = Sample(kind);
        bool[,] sampled = RenderAndSample(barcode, out int quiet);

        for (int row = 0; row < barcode.Rows; row++)
        {
            for (int column = 0; column < barcode.Columns; column++)
            {
                Assert.True(barcode.IsDark(column, row) == sampled[row + (barcode.IsLinear ? 0 : quiet), column + quiet], $"{kind} module ({column}, {row})");
            }
        }

        // The quiet zone is light all round.
        for (int column = 0; column < quiet; column++)
        {
            Assert.False(sampled[0, column]);
            Assert.False(sampled[0, sampled.GetLength(1) - 1 - column]);
        }

        bool[] row0 = [.. Enumerable.Range(0, barcode.Columns).Select(column => sampled[barcode.IsLinear ? 0 : quiet, column + quiet])];
        string decoded = kind switch
        {
            "Code128" or "Gs1128" => ReferenceDecoders.Code128(row0),
            "Code39" => ReferenceDecoders.Code39(row0, checkDigit: true),
            "Ean13" or "UpcA" => ReferenceDecoders.Ean13(row0),
            "QrCode" => ReferenceDecoders.QrCode(Inner(sampled, quiet)).Text,
            _ => DataMatrix(Inner(sampled, quiet)),
        };
        Assert.Equal(Expected(kind), decoded);
    }

    [Theory]
    [MemberData(nameof(ZXingKinds))]
    public void A_rendered_symbol_decodes_with_ZXing_to_its_data(string kind)
    {
        Barcode barcode = Sample(kind);
        using Bitmap bitmap = Render(barcode, out PdfRectangle box, out double pageTop);

        // The symbol's box and a margin of white paper, cropped out of the page: ZXing's Data Matrix detector searches outward from the
        // middle of the image, so a small symbol in a page corner is never found. Premultiplied BGRA is composited over white and its green
        // channel taken as luminance: the symbol is black on white.
        int left = (int)((box.Left - Margin) * PixelsPerPoint);
        int top = (int)((pageTop - box.Top - Margin) * PixelsPerPoint);
        int width = (int)((box.Width + (2 * Margin)) * PixelsPerPoint);
        int height = (int)((box.Height + (2 * Margin)) * PixelsPerPoint);
        byte[] gray = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = bitmap.GetRow(top + y);
            for (int x = 0; x < width; x++)
            {
                int offset = (left + x) * 4;
                gray[(y * width) + x] = (byte)Math.Min(255, row[offset + 1] + 255 - row[offset + 3]);
            }
        }

        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = false,
            Options = new DecodingOptions
            {
                PossibleFormats = [ZXingFormat(kind)],
                TryHarder = true,
                AssumeGS1 = kind == "Gs1128",
                AssumeCode39CheckDigit = kind == "Code39",
            },
        };
        Result? result = reader.Decode(new RGBLuminanceSource(gray, width, height, RGBLuminanceSource.BitmapFormat.Gray8));

        Assert.NotNull(result);
        Assert.Equal(ZXingFormat(kind), result.BarcodeFormat);
        Assert.Equal(ZXingExpected(kind), result.Text);
    }

    private static BarcodeFormat ZXingFormat(string kind) => kind switch
    {
        "Code128" or "Gs1128" => BarcodeFormat.CODE_128,
        "Code39" => BarcodeFormat.CODE_39,
        "Ean13" => BarcodeFormat.EAN_13,
        "UpcA" => BarcodeFormat.UPC_A,
        "QrCode" => BarcodeFormat.QR_CODE,
        "DataMatrix" => BarcodeFormat.DATA_MATRIX,
        "Pdf417" => BarcodeFormat.PDF_417,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No ZXing format mapped for this symbology."),
    };

    /// <summary>
    /// What ZXing reports: with <see cref="DecodingOptions.AssumeGS1"/> a leading FNC1 becomes the <c>]C1</c> symbology identifier,
    /// with <see cref="DecodingOptions.AssumeCode39CheckDigit"/> the check character is verified and dropped, and UPC-A reads as twelve
    /// digits rather than the EAN-13 form with a leading zero.
    /// </summary>
    private static string ZXingExpected(string kind) => kind switch
    {
        "Gs1128" => "]C101095011015300031725010110ABC123",
        "Code39" => "BROADSIDE 631",
        "UpcA" => "036000291452",
        _ => Expected(kind),
    };

    internal static Barcode Sample(string kind) => kind switch
    {
        "Code128" => Barcode.Code128("Broadside-631"),
        "Gs1128" => Barcode.Gs1128("(01)09501101530003(17)250101(10)ABC123"),
        "Code39" => Barcode.Code39("BROADSIDE 631", checkDigit: true),
        "Ean13" => Barcode.Ean13("590123412345"),
        "UpcA" => Barcode.UpcA("03600029145"),
        "QrCode" => Barcode.QrCode("https://github.com/michaelstonis/Broadside/issues/631", QrErrorCorrection.Quartile),
        "Pdf417" => Barcode.Pdf417("Broadside 730: PDF417 drawn as vector modules", errorCorrectionLevel: 4),
        _ => Barcode.DataMatrix("Broadside 631: vector Data Matrix"),
    };

    private static string Expected(string kind) => kind switch
    {
        "Code128" => "Broadside-631",
        "Gs1128" => "\u001D01095011015300031725010110ABC123",
        "Code39" => Barcode.Code39("BROADSIDE 631", checkDigit: true).HumanReadableText!,
        "Ean13" => "5901234123457",
        "UpcA" => "0036000291452",
        "QrCode" => "https://github.com/michaelstonis/Broadside/issues/631",
        "Pdf417" => "Broadside 730: PDF417 drawn as vector modules",
        _ => "Broadside 631: vector Data Matrix",
    };

    private static string DataMatrix(bool[,] matrix)
    {
        (_, int region, int regions, int data, int ecc, int blocks) = BarcodeDataMatrix.Symbols.Single(symbol => symbol.Size == matrix.GetLength(0));
        return ReferenceDecoders.DataMatrix(matrix, region, regions, data, ecc, blocks);
    }

    /// <summary>Draws the symbol on a page with its text and quiet zone, renders it at 144 dpi, and reads each module's center pixel.</summary>
    private static bool[,] RenderAndSample(Barcode barcode, out int quiet)
    {
        quiet = barcode.QuietZone;
        int columns = barcode.Columns + (2 * quiet);
        int rows = barcode.IsLinear ? 1 : barcode.Rows + (2 * quiet);
        using Bitmap bitmap = Render(barcode, out PdfRectangle box, out double pageTop);

        bool[,] sampled = new bool[rows, columns];
        for (int row = 0; row < rows; row++)
        {
            // A linear symbol is read across the middle of its bars, above the text.
            double y = barcode.IsLinear ? box.Top - 10 : box.Top - ((row + 0.5) * Module);
            for (int column = 0; column < columns; column++)
            {
                double x = box.Left + ((column + 0.5) * Module);
                int px = (int)(x * PixelsPerPoint);
                int py = (int)((pageTop - y) * PixelsPerPoint);
                Span<byte> pixel = bitmap.GetRow(py).Slice(px * 4, 4);
                sampled[row, column] = pixel[3] > 128 && pixel[1] < 128;
            }
        }

        return sampled;
    }

    /// <summary>Draws the symbol on a page with its text and quiet zone, saves and reopens the document, and renders the page at 144 dpi.</summary>
    private static Bitmap Render(Barcode barcode, out PdfRectangle box, out double pageTop)
    {
        int quiet = barcode.QuietZone;
        int columns = barcode.Columns + (2 * quiet);
        int rows = barcode.IsLinear ? 1 : barcode.Rows + (2 * quiet);
        double width = columns * Module;
        double height = barcode.IsLinear ? 60 : rows * Module;
        using PdfDocument document = PdfDocument.Create(BuilderTestSupport.Options());
        PdfCanvasFont font = BuilderTestSupport.Embed(document, Standard14Font.Helvetica);
        box = new PdfRectangle(20, 20, 20 + width, 20 + height);
        using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            canvas.DrawBarcode(barcode, box, new BarcodeOptions().WithFont(font, 8).WithBackground(PdfColor.FromGray(1)));
        }

        using PdfDocument reopened = PdfDocument.Open(BuilderTestSupport.Save(document));
        using var rasterizer = new SoftwareRasterizer();
        pageTop = reopened.Pages[0].MediaBox.Top;
        return rasterizer.Render(reopened.Pages[0], new RenderOptions().WithScale(PixelsPerPoint));
    }

    private static bool[,] Inner(bool[,] sampled, int quiet)
    {
        int size = sampled.GetLength(0) - (2 * quiet);
        bool[,] inner = new bool[size, size];
        for (int row = 0; row < size; row++)
        {
            for (int column = 0; column < size; column++)
            {
                inner[row, column] = sampled[row + quiet, column + quiet];
            }
        }

        return inner;
    }
}
