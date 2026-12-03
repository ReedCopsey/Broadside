using System.Globalization;
using System.Text;
using Broadside.Forms;

namespace Broadside.Fuzz;

/// <summary>
/// The <c>form-script-recognizer</c> target (issue #691): the input is a form script's text (UTF-8), recognized by
/// <see cref="FormScript.TryRecognize"/> as one call of the closed list of Acrobat <c>AF</c> functions, then evaluated in C# with
/// the input itself and fixed values as field values. Invariants: nothing throws; a recognized call has arguments in their
/// documented ranges; every display string is bounded by the input and the format's own size; a number read from a value and
/// written back as JavaScript writes it reads again as the same number.
/// </summary>
/// <remarks>ISO 32000-2 §12.6.3, Table 199, and §12.6.4.17; the <c>AF</c> functions are the Acrobat JavaScript API's.</remarks>
internal static class FormScriptTarget
{
    private static readonly string[] Values = ["", "0", "-1234.5", "1,234.50", "($1.00)", "0.125", "12/31/1999 11:59 pm", "5551234567", "1e400", "abc"];

    public static void Target(ReadOnlySpan<byte> data)
    {
        // A whole file (the smoke seeds) is read from its first "/JS (" up to the next unescaped ")", so form-calculated.pdf seeds the target.
        if (data.StartsWith("%PDF-"u8) && data.IndexOf("/JS ("u8) is >= 0 and int start)
        {
            data = data[(start + 5)..];
            data = data[..Math.Min(data.Length, FormScript.MaxLength)];
        }

        string script = Encoding.UTF8.GetString(data).Replace("\\(", "(", StringComparison.Ordinal).Replace("\\)", ")", StringComparison.Ordinal);
        if (FormScript.TryRecognize(script, out FormScript? call))
        {
            Check(call, script);
        }

        foreach (string value in Values.Append(script))
        {
            if (FormValueFormatter.ParseNumber(value, null) is { } number)
            {
                string written = FormValueFormatter.ToJavaScriptString(number);
                if (double.Parse(written, NumberStyles.Float, CultureInfo.InvariantCulture) != number)
                {
                    throw new InvalidOperationException($"{number:R} was written as {written}, which reads as another number.");
                }
            }
        }
    }

    private static void Check(FormScript call, string script)
    {
        switch (call)
        {
            case SimpleCalculation { Function: not ("SUM" or "PRD" or "AVG" or "MIN" or "MAX") } calculation:
                throw new InvalidOperationException($"Function {calculation.Function} recognized.");
            case SimpleCalculation calculation:
                double result = calculation.Compute([.. calculation.FieldNames.Select(name => FormValueFormatter.ParseNumber(name, null) ?? 0)]);
                _ = FormValueFormatter.ToJavaScriptString(result);
                return;
            case NumberFormat { Decimals: < 0 or > NumberFormat.MaxDecimals } or NumberFormat { SeparatorStyle: < 0 or > 4 }:
            case PercentFormat { Decimals: < 0 } or PercentFormat { SeparatorStyle: < 0 or > 4 }:
            case SpecialFormat { Kind: < 0 or > 3 }:
            case DateFormat { Format.Length: 0 or > DateFormat.MaxFormatLength }:
                throw new InvalidOperationException($"{call} recognized with an argument out of range.");
        }

        foreach (string value in Values.Append(script))
        {
            string display = FormValueFormatter.Format(call, value, 2024);
            long bound = 400 + (4L * value.Length) + (call switch
            {
                NumberFormat number => (2L * number.Currency.Length) + number.Decimals,
                PercentFormat percent => percent.Decimals,
                DateFormat date => 16L * date.Format.Length,
                _ => 0,
            });
            if (display.Length > bound)
            {
                throw new InvalidOperationException($"{call} shows {display.Length} characters for a value of {value.Length}.");
            }
        }
    }
}
