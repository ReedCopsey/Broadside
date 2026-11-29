using Broadside.Annotations;

namespace Broadside.Viewer;

/// <summary>How an <see cref="AnnotationTools"/> tool draws: colors, line width, opacity, font size, author and line ending.</summary>
/// <param name="Color">The stroke color (<c>C</c>): the pen, the border, the markup, the note's icon or the free text's text.</param>
/// <param name="Interior">The fill of a rectangle, ellipse, polygon or closed arrowhead (<c>IC</c>), or <see langword="null"/> for none.</param>
/// <param name="Width">The line width in default user space units (<c>BS</c> <c>W</c>); 0 draws no border.</param>
/// <param name="Opacity">The constant opacity (<c>CA</c>), from 0 to 1.</param>
/// <param name="FontSize">The free text's font size, in points.</param>
/// <param name="Author">The author written as the markup annotation's <c>T</c>, or <see langword="null"/> to write none.</param>
/// <param name="LineEnd">The ending of a line's end point; <see cref="AnnotationToolKind.Arrow"/> draws <see cref="PdfLineEnding.OpenArrow"/> when this is <see cref="PdfLineEnding.None"/>.</param>
/// <remarks>ISO 32000-2 §12.5.2 (Table 166, <c>C</c>), §12.5.4 (Table 168, <c>BS</c>), §12.5.6.2 (Table 172, <c>T</c> and <c>CA</c>), Table 179 (line endings).</remarks>
public sealed record AnnotationToolStyle(
    PdfDeviceColor Color,
    PdfDeviceColor? Interior,
    double Width,
    double Opacity,
    double FontSize,
    string? Author,
    PdfLineEnding LineEnd = PdfLineEnding.None)
{
    /// <summary>Gets the style a tool starts with: a blue pen, a yellow highlighter, red shapes and so on, with no author.</summary>
    /// <param name="kind">The tool.</param>
    /// <returns>The style.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.</remarks>
    public static AnnotationToolStyle GetDefault(AnnotationToolKind kind) => kind switch
    {
        AnnotationToolKind.Ink => new(new PdfDeviceColor(0, 0.3, 0.9), null, 2, 1, 12, null),
        AnnotationToolKind.Highlighter => new(new PdfDeviceColor(1, 0.9, 0), null, 12, 0.4, 12, null),
        AnnotationToolKind.Highlight => new(new PdfDeviceColor(1, 0.95, 0.2), null, 1, 1, 12, null),
        AnnotationToolKind.Underline => new(new PdfDeviceColor(0, 0.5, 0), null, 1, 1, 12, null),
        AnnotationToolKind.Squiggly => new(new PdfDeviceColor(0.9, 0.3, 0), null, 1, 1, 12, null),
        AnnotationToolKind.Note => new(new PdfDeviceColor(1, 0.85, 0.2), null, 1, 1, 12, null),
        AnnotationToolKind.FreeText => new(new PdfDeviceColor(0.1, 0.3, 0.8), null, 0, 1, 12, null),
        AnnotationToolKind.Stamp => new(new PdfDeviceColor(0.1, 0.55, 0.2), null, 1, 1, 12, null),
        _ => new(new PdfDeviceColor(0.85, 0.1, 0.1), null, 2, 1, 12, null),
    };
}
