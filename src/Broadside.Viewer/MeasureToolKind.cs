namespace Broadside.Viewer;

/// <summary>What a <see cref="MeasureTools"/> tool measures, and the annotation it writes.</summary>
/// <remarks>ISO 32000-2 §12.9, §12.5.6.7 (Table 178, <c>IT</c>) and §12.5.6.9 (Table 181, <c>IT</c>).</remarks>
public enum MeasureToolKind
{
    /// <summary>The length of one line, drawn by a drag: a line annotation with <c>IT</c> <c>LineDimension</c> and a caption.</summary>
    Distance,

    /// <summary>The length of a path, a vertex per tap: a polyline annotation with <c>IT</c> <c>PolyLineDimension</c>.</summary>
    Perimeter,

    /// <summary>The area of a polygon, a vertex per tap: a polygon annotation with <c>IT</c> <c>PolygonDimension</c>.</summary>
    Area,

    /// <summary>The area of a rectangle, drawn by a drag: a four-vertex polygon annotation with <c>IT</c> <c>PolygonDimension</c>.</summary>
    Rectangle,
}
