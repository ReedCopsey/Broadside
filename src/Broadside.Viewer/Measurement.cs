using Broadside.Annotations;
using Broadside.Graphics;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>
/// Re-measures line, polyline and polygon annotations from their points and their scale, every time: readings are computed from the
/// live annotation and never cached beyond its caption, since the document is the model.
/// </summary>
/// <remarks>ISO 32000-2 §12.9, §12.5.6.7 (Table 178) and §12.5.6.9 (Table 181).</remarks>
public static class Measurement
{
    internal static readonly CosName LineDimension = new("LineDimension");
    internal static readonly CosName PolyLineDimension = new("PolyLineDimension");
    internal static readonly CosName PolygonDimension = new("PolygonDimension");

    /// <summary>
    /// Measures an annotation: a line's length, a polyline's length or a polygon's area, at the scale of its own <c>Measure</c>, else of
    /// the page viewport that contains its first point, else in default user space units (<c>pt</c>).
    /// </summary>
    /// <param name="annotation">A line, polyline or polygon annotation.</param>
    /// <returns>The reading; not measured (<see cref="MeasureReading.IsMeasured"/>) when the scale is geospatial.</returns>
    /// <exception cref="ArgumentException">The annotation is not a line, polyline or polygon.</exception>
    /// <remarks>
    /// ISO 32000-2 §12.9.1: a measurement that involves several viewports uses the viewport of its first point. The page's rotation does
    /// not change a reading: points are in default user space. A polygon's area is the shoelace area of its vertices, closed back to the
    /// first; a polygon drawn with <c>Path</c> (PDF 2.0) instead of <c>Vertices</c> is measured through its end points.
    /// </remarks>
    public static MeasureReading Read(PdfAnnotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        (MeasureToolKind kind, PathPoint[] points, PdfMeasure? own) = annotation switch
        {
            PdfLineAnnotation line => (MeasureToolKind.Distance, new[] { line.Start, line.End }, line.ReadMeasure()),
            PdfPolyLineAnnotation polyline => (MeasureToolKind.Perimeter, polyline.Vertices.ToArray(), polyline.ReadMeasure()),
            PdfPolygonAnnotation polygon => (MeasureToolKind.Area, polygon.Vertices.ToArray(), polygon.ReadMeasure()),
            _ => throw new ArgumentException("Only line, polyline and polygon annotations are measured.", nameof(annotation)),
        };
        PdfMeasure measure = own ?? ViewportMeasure(annotation.Page, points) ?? MeasureTools.PointMeasure;
        return Read(kind, measure, points);
    }

    /// <summary>Returns whether an annotation is a measurement: a line, polyline or polygon whose intent is a dimension (<c>IT</c>).</summary>
    /// <param name="annotation">The annotation.</param>
    /// <returns>Whether its intent is <c>LineDimension</c>, <c>PolyLineDimension</c> or <c>PolygonDimension</c>.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.7, Table 178, and §12.5.6.9, Table 181.</remarks>
    public static bool IsMeasurement(PdfAnnotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation switch
        {
            PdfLineAnnotation line => LineDimension.Equals(line.Intent),
            PdfPolyLineAnnotation polyline => PolyLineDimension.Equals(polyline.Intent),
            PdfPolygonAnnotation polygon => PolygonDimension.Equals(polygon.Intent),
            _ => false,
        };
    }

    /// <summary>Measures points at a scale.</summary>
    internal static MeasureReading Read(MeasureToolKind kind, PdfMeasure measure, ReadOnlySpan<PathPoint> points)
    {
        bool area = kind is MeasureToolKind.Area or MeasureToolKind.Rectangle;
        string unit = area ? measure.AreaUnit : measure.DistanceUnit;
        if (!measure.CanMeasure)
        {
            return new MeasureReading(kind, double.NaN, unit, string.Empty);
        }

        double value = area ? measure.GetArea(points) : measure.GetDistance(points);
        return new MeasureReading(kind, value, unit, area ? measure.FormatArea(value) : measure.FormatDistance(value));
    }

    /// <summary>The measure of the page viewport that contains the first point, or <see langword="null"/>.</summary>
    internal static PdfMeasure? ViewportMeasure(PdfPage? page, ReadOnlySpan<PathPoint> points) =>
        page is not null && points.Length > 0 ? page.FindViewport(points[0].X, points[0].Y)?.Measure : null;

    /// <summary>
    /// After an edit of a measurement (a vertex moved through <see cref="AnnotationLayer.Edit(AnnotationTarget, Action{PdfAnnotation}, bool)"/>),
    /// writes its new reading as its caption (<c>Contents</c>) before the appearance is drawn again.
    /// </summary>
    internal static void Refresh(PdfAnnotation annotation)
    {
        if (!IsMeasurement(annotation))
        {
            return;
        }

        MeasureReading reading = Read(annotation);
        if (reading.IsMeasured && !string.Equals(annotation.Contents, reading.Formatted, StringComparison.Ordinal))
        {
            annotation.Contents = reading.Formatted;
        }
    }
}
