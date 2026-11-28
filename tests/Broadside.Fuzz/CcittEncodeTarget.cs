using System.Buffers;
using Broadside.Filters;
using Broadside.Objects;

namespace Broadside.Fuzz;

/// <summary>
/// The <c>filter-ccitt-encode</c> target (issue #656): bytes 0 and 1 give the columns (1 to 4096), byte 2 the rows (1 to 64),
/// byte 3 the flags (bit 0 <c>BlackIs1</c>, bit 1 <c>EncodedByteAlign</c>, bit 2 <c>EndOfBlock</c> false); the rest is the packed
/// bitmap, repeated to fill the rows (all white-or-black zeros when there is none). The rows are Group 4 encoded and decoded
/// through <see cref="CcittFaxDecodeFilter"/> in strict mode with the same parameters, which must give no diagnostic and the same
/// rows, pad bits aside. Any input is a valid seed.
/// </summary>
/// <remarks>ISO 32000-2 §7.4.6, Table 11; ITU-T T.6 §2.2 and §2.4.</remarks>
internal static class CcittEncodeTarget
{
    public static void Target(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return;
        }

        int columns = 1 + (((data[0] << 8) | data[1]) % 4096);
        int rows = 1 + (data[2] % 64);
        bool blackIs1 = (data[3] & 1) != 0;
        bool byteAlign = (data[3] & 2) != 0;
        bool endOfBlock = (data[3] & 4) == 0;
        int rowBytes = (columns + 7) / 8;
        byte[] bitmap = new byte[rowBytes * rows];
        ReadOnlySpan<byte> body = data[4..];
        if (!body.IsEmpty)
        {
            for (int i = 0; i < bitmap.Length; i++)
            {
                bitmap[i] = body[i % body.Length];
            }
        }

        var parameters = new CosDictionary
        {
            [new CosName("K")] = new CosInteger(-1),
            [new CosName("Columns")] = new CosInteger(columns),
            [new CosName("Rows")] = new CosInteger(rows),
            [new CosName("BlackIs1")] = blackIs1 ? CosBoolean.True : CosBoolean.False,
            [new CosName("EncodedByteAlign")] = byteAlign ? CosBoolean.True : CosBoolean.False,
            [new CosName("EndOfBlock")] = endOfBlock ? CosBoolean.True : CosBoolean.False,
        };
        var encoded = new ArrayBufferWriter<byte>();
        new CcittFaxEncoder(columns, blackIs1).Encode(bitmap, encoded, new StreamEncoderContext { Parameters = parameters });

        var decoded = new ArrayBufferWriter<byte>(bitmap.Length);
        new CcittFaxDecodeFilter().Decode(encoded.WrittenMemory, decoded, new FilterContext { Parameters = parameters, ReadingMode = PdfReadingMode.Strict });
        if (decoded.WrittenCount != bitmap.Length)
        {
            throw new InvalidOperationException($"{rows} rows of {rowBytes} bytes decoded to {decoded.WrittenCount} bytes.");
        }

        // The decoder writes pad bits white; compare the columns only.
        int padBits = (rowBytes * 8) - columns;
        byte mask = (byte)(0xFF << padBits);
        ReadOnlySpan<byte> output = decoded.WrittenSpan;
        for (int i = 0; i < bitmap.Length; i++)
        {
            bool last = (i % rowBytes) == rowBytes - 1;
            if (((bitmap[i] ^ output[i]) & (last ? mask : 0xFF)) != 0)
            {
                throw new InvalidOperationException($"Row {i / rowBytes} decoded to other pixels than were encoded.");
            }
        }
    }
}
