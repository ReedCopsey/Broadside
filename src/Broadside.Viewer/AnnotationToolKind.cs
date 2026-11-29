namespace Broadside.Viewer;

/// <summary>The interactive annotation tools of <see cref="AnnotationTools"/>: what a pointer drag or tap on a page makes.</summary>
/// <remarks>ISO 32000-2 §12.5.6: every subtype the tools write exists in PDF 1.3 or earlier.</remarks>
public enum AnnotationToolKind
{
    /// <summary>No tool: pointer input pans, selects text and works the annotation layer as usual.</summary>
    None,

    /// <summary>A freehand pen: each drag is one stroke of an ink annotation.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.13.</remarks>
    Ink,

    /// <summary>A freehand highlighter: a wide, translucent ink stroke.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.13.</remarks>
    Highlighter,

    /// <summary>A straight line from the press to the release.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.7.</remarks>
    Line,

    /// <summary>A line with an arrowhead (<see cref="Annotations.PdfLineEnding.OpenArrow"/> unless the style names another) at the release point.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.7, Table 179.</remarks>
    Arrow,

    /// <summary>A rectangle dragged from corner to corner (a square annotation).</summary>
    /// <remarks>ISO 32000-2 §12.5.6.8.</remarks>
    Rectangle,

    /// <summary>An ellipse inscribed in the dragged rectangle (a circle annotation).</summary>
    /// <remarks>ISO 32000-2 §12.5.6.8.</remarks>
    Ellipse,

    /// <summary>A closed polygon: one vertex per tap, finished by a double tap or <see cref="AnnotationTools.Finish"/>.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.9.</remarks>
    Polygon,

    /// <summary>An open polyline: one vertex per tap, finished by a double tap or <see cref="AnnotationTools.Finish"/>.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.9.</remarks>
    PolyLine,

    /// <summary>Highlights selected text (applied at once to a selection, otherwise to the text dragged over).</summary>
    /// <remarks>ISO 32000-2 §12.5.6.10.</remarks>
    Highlight,

    /// <summary>Underlines selected text.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.10.</remarks>
    Underline,

    /// <summary>Strikes out selected text.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.10.</remarks>
    StrikeOut,

    /// <summary>Underlines selected text with a squiggle.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.10.</remarks>
    Squiggly,

    /// <summary>A sticky note (a text annotation) placed with a tap.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.4.</remarks>
    Note,

    /// <summary>A free text box, placed with a tap (a default size) or dragged out.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.6.</remarks>
    FreeText,

    /// <summary>A rubber stamp of <see cref="AnnotationTools.StampName"/>, placed with a tap.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.12.</remarks>
    Stamp,

    /// <summary>Removes the annotation tapped or dragged over; on an ink annotation, only the stroke touched.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.13 (an ink annotation's <c>InkList</c>, one stroke at a time).</remarks>
    Eraser,

    /// <summary>
    /// Marks content for redaction (#653): a drag marks its rectangle, and choosing the tool while text is selected marks the selection,
    /// each as a Redact annotation in the <see cref="AnnotationTools.Redaction"/> style. Nothing is removed until the marks are applied
    /// (<see cref="RedactionSession.ApplyAsync"/>).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    Redact,
}
