using System.Globalization;
using System.Text;

namespace Broadside.Layout.Flow;

/// <summary>
/// The PDF417 encoder (ISO/IEC 15438): text, byte and numeric compaction, Reed-Solomon error correction over GF(929), a row and column
/// count near a 3:1 symbol, and the rows of start pattern, row indicators, data codewords and stop pattern.
/// </summary>
internal static class BarcodePdf417
{
    /// <summary>The number of codeword values, and the prime of the error correction field.</summary>
    private const int Modulus = 929;

    private const int LatchText = 900;
    private const int LatchByte = 901;
    private const int LatchNumeric = 902;
    private const int LatchByteMultipleOfSix = 924;
    private const int Eci = 927;
    private const int Pad = 900;

    /// <summary>The most codewords a symbol holds, error correction included.</summary>
    private const int MaxCodewords = 928;

    /// <summary>A run of at least this many digits is numerically compacted; a shorter one stays in text compaction.</summary>
    private const int NumericRun = 13;

    /// <summary>The module rows each symbol row is drawn tall: the minimum row height of three module widths.</summary>
    internal const int RowHeight = 3;

    /// <summary>The start pattern, 17 modules, first module the most significant bit.</summary>
    internal const int StartPattern = 0x1FEA8;

    /// <summary>The stop pattern, 18 modules, first module the most significant bit.</summary>
    internal const int StopPattern = 0x3FA29;

    /// <summary>The text compaction values of the Mixed submode, index the value, 0 where the value is a submode change.</summary>
    private const string Mixed = "0123456789&\r\t,:#-.$/+%*=^\0 \0\0\0";

    /// <summary>The text compaction values of the Punctuation submode, index the value, 0 where the value is a submode change.</summary>
    private const string Punctuation = ";<>@[\\]_`~!\r\t,:\n-.$/\"|*()?{}'\0";

    /// <summary>The text submodes (ISO/IEC 15438 §5.4.1.2).</summary>
    private enum Submode
    {
        Alpha,
        Lower,
        Mixed,
        Punctuation,
    }

    /// <summary>
    /// Encodes text at an error correction level: Latin-1 as it is, other text as UTF-8 after ECI 000026. Returns the module matrix (each
    /// symbol row repeated <see cref="RowHeight"/> times), its width in modules and the number of symbol rows.
    /// </summary>
    public static (bool[] Modules, int Width, int SymbolRows) Encode(string data, int level)
    {
        bool latin1 = data.All(static character => character <= 0xFF);
        byte[] bytes = latin1 ? Encoding.Latin1.GetBytes(data) : Encoding.UTF8.GetBytes(data);
        List<int> codewords = [];
        if (!latin1)
        {
            codewords.Add(Eci);
            codewords.Add(26);
        }

        Compact(bytes, codewords);
        int ecc = 2 << level;
        int needed = 1 + codewords.Count + ecc;
        if (!TrySize(needed, out int columns, out int rows))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The data needs {needed} codewords at error correction level {level}; a PDF417 symbol holds {MaxCodewords} (lower the level to fit more)."),
                nameof(data));
        }

        int[] full = Codewords(codewords, columns * rows, ecc);
        return (Matrix(full, columns, rows, level), Width(columns), rows);
    }

    /// <summary>The width of a symbol of <paramref name="columns"/> data columns in modules: start, two row indicators, data, stop.</summary>
    internal static int Width(int columns) => (17 * (columns + 3)) + 18;

    /// <summary>
    /// Compacts the bytes: runs of 13 or more digits numerically (902), the text characters (printable ASCII, CR, LF and HT) in text
    /// compaction (900, the mode a symbol starts in), and all else in byte compaction (901, or 924 for a multiple of 6 bytes).
    /// </summary>
    internal static void Compact(ReadOnlySpan<byte> bytes, List<int> codewords)
    {
        bool text = true;
        int index = 0;
        while (index < bytes.Length)
        {
            int digits = Digits(bytes[index..]);
            if (digits >= NumericRun)
            {
                codewords.Add(LatchNumeric);
                Numeric(bytes.Slice(index, digits), codewords);
                index += digits;
                text = false;
                continue;
            }

            int textLength = TextRun(bytes[index..]);
            if (textLength > 0)
            {
                if (!text)
                {
                    codewords.Add(LatchText);
                }

                Text(bytes.Slice(index, textLength), codewords);
                index += textLength;
                text = true;
                continue;
            }

            int byteLength = 1;
            while (index + byteLength < bytes.Length && !IsText(bytes[index + byteLength]))
            {
                byteLength++;
            }

            Byte(bytes.Slice(index, byteLength), codewords);
            index += byteLength;
            text = false;
        }
    }

    /// <summary>The length of the run of text characters at the start, ending before a run of digits long enough for numeric compaction.</summary>
    private static int TextRun(ReadOnlySpan<byte> bytes)
    {
        int length = 0;
        while (length < bytes.Length && IsText(bytes[length]))
        {
            int digits = Digits(bytes[length..]);
            if (digits >= NumericRun)
            {
                break;
            }

            length += Math.Max(digits, 1);
        }

        return length;
    }

    private static int Digits(ReadOnlySpan<byte> bytes)
    {
        int count = bytes.IndexOfAnyExceptInRange((byte)'0', (byte)'9');
        return count < 0 ? bytes.Length : count;
    }

    private static bool IsText(byte value) => value is (>= 32 and <= 126) or (byte)'\r' or (byte)'\n' or (byte)'\t';

    /// <summary>
    /// Numeric compaction (ISO/IEC 15438 §5.4.4): each group of up to 44 digits, prefixed with a 1, is written in base 900, most significant
    /// codeword first.
    /// </summary>
    private static void Numeric(ReadOnlySpan<byte> digits, List<int> codewords)
    {
        Span<int> group = stackalloc int[15];
        for (int start = 0; start < digits.Length; start += 44)
        {
            ReadOnlySpan<byte> chunk = digits.Slice(start, Math.Min(44, digits.Length - start));
            System.Numerics.BigInteger value = 1;
            foreach (byte digit in chunk)
            {
                value = (value * 10) + (digit - '0');
            }

            int count = 0;
            while (!value.IsZero)
            {
                group[count++] = (int)(value % 900);
                value /= 900;
            }

            for (int index = count - 1; index >= 0; index--)
            {
                codewords.Add(group[index]);
            }
        }
    }

    /// <summary>
    /// Byte compaction (ISO/IEC 15438 §5.4.3): each group of 6 bytes as 5 codewords in base 900, and the bytes after the last full group one
    /// codeword each. 924 latches when the count is a multiple of 6, 901 otherwise.
    /// </summary>
    private static void Byte(ReadOnlySpan<byte> bytes, List<int> codewords)
    {
        codewords.Add(bytes.Length % 6 == 0 ? LatchByteMultipleOfSix : LatchByte);
        int index = 0;
        Span<int> group = stackalloc int[5];
        for (; index + 6 <= bytes.Length; index += 6)
        {
            long value = 0;
            for (int offset = 0; offset < 6; offset++)
            {
                value = (value << 8) | bytes[index + offset];
            }

            for (int digit = 4; digit >= 0; digit--)
            {
                group[digit] = (int)(value % 900);
                value /= 900;
            }

            foreach (int codeword in group)
            {
                codewords.Add(codeword);
            }
        }

        for (; index < bytes.Length; index++)
        {
            codewords.Add(bytes[index]);
        }
    }

    /// <summary>
    /// Text compaction (ISO/IEC 15438 §5.4.2), from the Alpha submode: the values (0 to 29), with latches and shifts between submodes, are
    /// paired into codewords 30 × high + low, an odd last value padded with 29.
    /// </summary>
    private static void Text(ReadOnlySpan<byte> text, List<int> codewords)
    {
        List<int> values = [];
        Submode mode = Submode.Alpha;
        for (int index = 0; index < text.Length; index++)
        {
            char character = (char)text[index];
            char next = index + 1 < text.Length ? (char)text[index + 1] : '\0';
            if (In(mode, character))
            {
                values.Add(Value(mode, character));
                continue;
            }

            // Out of Punctuation, back to Alpha first (al, 29); the other submodes reach any character from there.
            if (mode == Submode.Punctuation)
            {
                values.Add(29);
                mode = Submode.Alpha;
                if (In(mode, character))
                {
                    values.Add(Value(mode, character));
                    continue;
                }
            }

            if (IsUpper(character))
            {
                if (mode == Submode.Lower && !IsUpper(next))
                {
                    values.Add(27); // as: one Alpha character, then Lower again.
                    values.Add(Value(Submode.Alpha, character));
                    continue;
                }

                values.Add(28); // al from Mixed; from Lower, ml then al.
                if (mode == Submode.Lower)
                {
                    values.Add(28);
                }

                mode = Submode.Alpha;
            }
            else if (IsLower(character))
            {
                values.Add(27); // ll, from Alpha or Mixed.
                mode = Submode.Lower;
            }
            else if (In(Submode.Mixed, character))
            {
                values.Add(28); // ml, from Alpha or Lower.
                mode = Submode.Mixed;
            }
            else if (In(Submode.Punctuation, next))
            {
                // Two or more punctuation characters: latch, through Mixed (ml, then pl) unless already there.
                if (mode != Submode.Mixed)
                {
                    values.Add(28);
                }

                values.Add(25);
                mode = Submode.Punctuation;
            }
            else
            {
                values.Add(29); // ps: one Punctuation character.
                values.Add(Value(Submode.Punctuation, character));
                continue;
            }

            values.Add(Value(mode, character));
        }

        if (values.Count % 2 == 1)
        {
            values.Add(29);
        }

        for (int index = 0; index < values.Count; index += 2)
        {
            codewords.Add((30 * values[index]) + values[index + 1]);
        }
    }

    private static bool IsUpper(char character) => character is >= 'A' and <= 'Z';

    private static bool IsLower(char character) => character is >= 'a' and <= 'z';

    private static bool In(Submode mode, char character) => character != '\0' && mode switch
    {
        Submode.Alpha => IsUpper(character) || character == ' ',
        Submode.Lower => IsLower(character) || character == ' ',
        Submode.Mixed => Mixed.Contains(character, StringComparison.Ordinal),
        _ => Punctuation.Contains(character, StringComparison.Ordinal),
    };

    private static int Value(Submode mode, char character) => mode switch
    {
        Submode.Alpha => character == ' ' ? 26 : character - 'A',
        Submode.Lower => character == ' ' ? 26 : character - 'a',
        Submode.Mixed => Mixed.IndexOf(character, StringComparison.Ordinal),
        _ => Punctuation.IndexOf(character, StringComparison.Ordinal),
    };

    /// <summary>
    /// Chooses the data columns (1 to 30) and rows (3 to 90) that hold <paramref name="needed"/> codewords in at most 928, the symbol
    /// closest to three times as wide as it is tall; among equals, the one with the fewest pad codewords.
    /// </summary>
    internal static bool TrySize(int needed, out int columns, out int rows)
    {
        columns = 0;
        rows = 0;
        double best = double.MaxValue;
        int bestSpare = int.MaxValue;
        for (int c = 1; c <= 30; c++)
        {
            int r = Math.Max(3, (needed + c - 1) / c);
            if (r > 90 || r * c > MaxCodewords)
            {
                continue;
            }

            double ratio = Width(c) / (double)(r * RowHeight);
            double distance = Math.Abs(ratio - 3);
            int spare = (r * c) - needed;
            if (distance < best - 1e-9 || (Math.Abs(distance - best) <= 1e-9 && spare < bestSpare))
            {
                best = distance;
                bestSpare = spare;
                columns = c;
                rows = r;
            }
        }

        return columns > 0;
    }

    /// <summary>
    /// The symbol's codewords: the length descriptor (the count of data codewords, itself and the pads included), the data, pad codewords
    /// (900) up to the data capacity, and the error correction codewords.
    /// </summary>
    internal static int[] Codewords(List<int> data, int capacity, int ecc)
    {
        int dataCount = capacity - ecc;
        int[] full = new int[capacity];
        full[0] = dataCount;
        data.CopyTo(full, 1);
        full.AsSpan(1 + data.Count, dataCount - 1 - data.Count).Fill(Pad);
        ErrorCorrection(full.AsSpan(0, dataCount), full.AsSpan(dataCount));
        return full;
    }

    /// <summary>
    /// Reed-Solomon error correction over GF(929) (ISO/IEC 15438 §5.8): the generator is the product of (x - 3^i) for i = 1 to the count,
    /// and the error correction codewords are the complements of the remainder of the data times x^count divided by it, highest degree
    /// first.
    /// </summary>
    internal static void ErrorCorrection(ReadOnlySpan<int> data, Span<int> ecc)
    {
        int count = ecc.Length;
        int[] generator = Generator(count);
        Span<int> remainder = count <= 512 ? stackalloc int[count] : new int[count];
        remainder.Clear();
        foreach (int codeword in data)
        {
            int factor = (codeword + remainder[0]) % Modulus;
            for (int index = 0; index < count - 1; index++)
            {
                remainder[index] = (remainder[index + 1] + Modulus - (factor * generator[index + 1] % Modulus)) % Modulus;
            }

            remainder[count - 1] = (Modulus - (factor * generator[count] % Modulus)) % Modulus;
        }

        for (int index = 0; index < count; index++)
        {
            ecc[index] = (Modulus - remainder[index]) % Modulus;
        }
    }

    /// <summary>The generator polynomial of <paramref name="count"/> error correction codewords, highest degree first, leading 1.</summary>
    internal static int[] Generator(int count)
    {
        int[] generator = new int[count + 1];
        generator[0] = 1;
        int root = 1;
        for (int degree = 1; degree <= count; degree++)
        {
            root = root * 3 % Modulus;
            for (int index = degree; index > 0; index--)
            {
                generator[index] = (generator[index] + Modulus - (generator[index - 1] * root % Modulus)) % Modulus;
            }
        }

        return generator;
    }

    /// <summary>
    /// Lays the codewords out row by row (ISO/IEC 15438 §5.3): start pattern, left row indicator, the data columns, right row indicator and
    /// stop pattern, row r in cluster 3 × (r mod 3). Each row is repeated <see cref="RowHeight"/> times.
    /// </summary>
    private static bool[] Matrix(int[] codewords, int columns, int rows, int level)
    {
        int width = Width(columns);
        bool[] modules = new bool[width * rows * RowHeight];
        for (int row = 0; row < rows; row++)
        {
            Span<bool> line = modules.AsSpan(row * RowHeight * width, width);
            int cluster = row % 3;
            (int left, int right) = RowIndicators(row, rows, columns, level);
            int at = Put(line, 0, StartPattern, 17);
            at = Put(line, at, BarcodePdf417Tables.Pattern(cluster, left), 17);
            for (int column = 0; column < columns; column++)
            {
                at = Put(line, at, BarcodePdf417Tables.Pattern(cluster, codewords[(row * columns) + column]), 17);
            }

            at = Put(line, at, BarcodePdf417Tables.Pattern(cluster, right), 17);
            Put(line, at, StopPattern, 18);
            for (int copy = 1; copy < RowHeight; copy++)
            {
                line.CopyTo(modules.AsSpan(((row * RowHeight) + copy) * width, width));
            }
        }

        return modules;
    }

    /// <summary>
    /// The left and right row indicators of a row (ISO/IEC 15438 §5.3.1): 30 × (row / 3) plus, by cluster, (rows - 1) / 3, the error
    /// correction level × 3 + (rows - 1) mod 3, or columns - 1.
    /// </summary>
    internal static (int Left, int Right) RowIndicators(int row, int rows, int columns, int level)
    {
        int baseValue = 30 * (row / 3);
        int rowsValue = baseValue + ((rows - 1) / 3);
        int levelValue = baseValue + (level * 3) + ((rows - 1) % 3);
        int columnsValue = baseValue + (columns - 1);
        return (row % 3) switch
        {
            0 => (rowsValue, columnsValue),
            1 => (levelValue, rowsValue),
            _ => (columnsValue, levelValue),
        };
    }

    private static int Put(Span<bool> line, int at, int pattern, int length)
    {
        for (int bit = length - 1; bit >= 0; bit--)
        {
            line[at++] = ((pattern >> bit) & 1) != 0;
        }

        return at;
    }
}
