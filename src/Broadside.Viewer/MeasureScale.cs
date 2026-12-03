using System.Globalization;

namespace Broadside.Viewer;

/// <summary>
/// A drawing scale for the measurement tools: <paramref name="PagePoints"/> default user space units on the page are
/// <paramref name="RealValue"/> <paramref name="Unit"/>s in the world, shown with <paramref name="Precision"/> decimal places.
/// </summary>
/// <param name="PagePoints">A length on the page in default user space units (1/72 in at the default user unit).</param>
/// <param name="RealValue">The real-world length it stands for.</param>
/// <param name="Unit">The unit's label, such as <c>ft</c> or <c>m</c>.</param>
/// <param name="Precision">The number of decimal places a reading shows, 0 to 9.</param>
/// <remarks>
/// ISO 32000-2 §12.9.1, Tables 266 to 268: written as a rectilinear measure dictionary (<see cref="ToMeasure"/>) whose <c>X</c> factor is
/// <c>RealValue / PagePoints</c>, distances in <paramref name="Unit"/>, areas in <c>sq</c> and the unit.
/// </remarks>
public sealed record MeasureScale(double PagePoints, double RealValue, string Unit, int Precision = 2)
{
    /// <summary>Gets the scale that measures the page itself: one point is one point (<c>pt</c>).</summary>
    public static MeasureScale OneToOne { get; } = new(1, 1, "pt");

    /// <summary>Gets the factor that converts default user space units into <see cref="Unit"/>s.</summary>
    public double UnitsPerPoint => RealValue / PagePoints;

    /// <summary>Returns the scale as a rectilinear measure dictionary, for a line, polyline or polygon annotation or a viewport.</summary>
    /// <returns>The measure: <c>R</c> reads such as <c>72 pt = 10 ft</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A length is not a positive finite number, the unit is empty, or the precision is outside 0 to 9.</exception>
    /// <remarks>ISO 32000-2 §12.9.1, Tables 266 to 268.</remarks>
    public PdfMeasure ToMeasure()
    {
        Validate();
        int denominator = (int)Math.Pow(10, Precision);
        string ratio = string.Create(CultureInfo.InvariantCulture, $"{PagePoints:0.####} pt = {RealValue:0.####} {Unit}");
        return PdfMeasure.CreateRectilinear(
            ratio,
            [new PdfNumberFormat(Unit, UnitsPerPoint) { Denominator = denominator }],
            [new PdfNumberFormat(Unit, 1) { Denominator = denominator }],
            [new PdfNumberFormat("sq " + Unit, 1) { Denominator = denominator }]);
    }

    /// <summary>
    /// Reads a typed length and unit, such as <c>10 ft</c>, <c>3,5 m</c> in a culture with a decimal comma, or <c>12.5in</c>: a positive
    /// number, then the unit's label.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="provider">The culture whose numbers the text is written in, or <see langword="null"/> for the current culture.</param>
    /// <param name="length">The number.</param>
    /// <param name="unit">The unit's label, trimmed.</param>
    /// <returns>Whether the text is a positive number followed by a unit.</returns>
    /// <remarks>Not a spec feature: the calibration prompt's input.</remarks>
    public static bool TryParseLength(string? text, IFormatProvider? provider, out double length, out string unit)
    {
        length = 0;
        unit = string.Empty;
        ReadOnlySpan<char> span = text.AsSpan().Trim();
        int end = 0;
        while (end < span.Length && (char.IsDigit(span[end]) || span[end] is '.' or ',' or '+' or '\'' or ' ' or ' ' || (span[end] == ' ' && end + 1 < span.Length && char.IsDigit(span[end + 1]))))
        {
            end++;
        }

        ReadOnlySpan<char> number = span[..end].Trim();
        ReadOnlySpan<char> label = span[end..].Trim();
        if (number.IsEmpty || label.IsEmpty
            || !double.TryParse(number, NumberStyles.Float | NumberStyles.AllowThousands, provider ?? CultureInfo.CurrentCulture, out double value)
            || !double.IsFinite(value) || value <= 0)
        {
            return false;
        }

        length = value;
        unit = label.ToString();
        return true;
    }

    internal void Validate()
    {
        if (!double.IsFinite(PagePoints) || PagePoints <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PagePoints), PagePoints, "The page length is a positive number.");
        }

        if (!double.IsFinite(RealValue) || RealValue <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RealValue), RealValue, "The real length is a positive number.");
        }

        if (string.IsNullOrWhiteSpace(Unit))
        {
            throw new ArgumentOutOfRangeException(nameof(Unit), Unit, "The unit has a label.");
        }

        if (Precision is < 0 or > 9)
        {
            throw new ArgumentOutOfRangeException(nameof(Precision), Precision, "The precision is 0 to 9 decimal places.");
        }
    }
}

/// <summary>A measurement: what was measured, its value in the scale's unit, and the text a caption or a readout shows.</summary>
/// <param name="Kind">The tool that measures it.</param>
/// <param name="Value">The length (in <paramref name="Unit"/>s) or area (in square <paramref name="Unit"/>s); <see cref="double.NaN"/> when the scale cannot measure (a geospatial measure).</param>
/// <param name="Unit">The unit of the value: the distance unit for a length, the area unit for an area.</param>
/// <param name="Formatted">The value as the measure's number formats write it, such as <c>12 ft 6 in</c>; empty when it was not measured.</param>
/// <remarks>ISO 32000-2 §12.9.1 and §12.9.2.</remarks>
public sealed record MeasureReading(MeasureToolKind Kind, double Value, string Unit, string Formatted)
{
    /// <summary>Gets whether the value was measured (the scale is rectilinear).</summary>
    public bool IsMeasured => double.IsFinite(Value);
}

/// <summary>A line drawn with <see cref="MeasureTools.BeginCalibration"/>: the app asks for its real length and calls <see cref="MeasureTools.Calibrate"/>.</summary>
/// <remarks>
/// ISO 32000-2 §12.9.1. Answer with <see cref="Scale"/>, or with <see cref="PendingScale"/> for a dialog that completes later; with no
/// answer the tools ask <see cref="MeasureTools.CalibrationPrompt"/>, which each shell's view sets to its own prompt.
/// </remarks>
public sealed class MeasureCalibrationEventArgs : EventArgs
{
    internal MeasureCalibrationEventArgs(int pageIndex, Broadside.Graphics.PathPoint start, Broadside.Graphics.PathPoint end, string measured)
    {
        PageIndex = pageIndex;
        Start = start;
        End = end;
        Measured = measured;
    }

    /// <summary>Gets the zero-based page the line was drawn on.</summary>
    public int PageIndex { get; }

    /// <summary>Gets where the line starts, in default user space.</summary>
    public Broadside.Graphics.PathPoint Start { get; }

    /// <summary>Gets where the line ends, in default user space.</summary>
    public Broadside.Graphics.PathPoint End { get; }

    /// <summary>Gets the line's length at the scale in force, as text, for the prompt.</summary>
    public string Measured { get; }

    /// <summary>Gets or sets the scale the app worked out (from <see cref="MeasureTools.Calibrate"/>), which marks the request handled.</summary>
    public MeasureScale? Scale { get; set; }

    /// <summary>Gets or sets a task that completes with the scale, or with <see langword="null"/> when the user canceled; marks the request handled.</summary>
    public Task<MeasureScale?>? PendingScale { get; set; }
}
