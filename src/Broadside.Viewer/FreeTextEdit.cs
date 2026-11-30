using Broadside.Annotations;

namespace Broadside.Viewer;

/// <summary>
/// A free text annotation being edited in place (<see cref="AnnotationTools.Editing"/>): where it is, the text typed so far, and how a
/// shell styles its text editor over it so the edit looks like the committed appearance.
/// </summary>
/// <remarks>
/// ISO 32000-2 §12.5.6.6 (free text, Table 177): <see cref="FontSize"/> and <see cref="TextColor"/> come from the annotation's default
/// appearance string (<c>DA</c>, §12.7.4.3), which a free text placed with the tool takes from its <see cref="AnnotationToolStyle"/>.
/// The appearance draws the text in Helvetica, so a shell uses a sans-serif face. The editor holds <see cref="Text"/> until
/// <see cref="AnnotationTools.CommitEdit"/> writes it to <c>Contents</c> as one step of the edit history.
/// </remarks>
public sealed class FreeTextEdit
{
    internal FreeTextEdit(AnnotationTarget target, PdfRectangle rect, string text, double fontSize, uint textColor, PdfTextJustification justification, bool isNew)
    {
        Target = target;
        Rect = rect;
        OriginalText = text;
        Text = text;
        FontSize = fontSize;
        TextColor = textColor;
        Justification = justification;
        IsNew = isNew;
    }

    /// <summary>Gets the annotation being edited.</summary>
    public AnnotationTarget Target { get; }

    /// <summary>Gets the annotation's rectangle in default user space of its page (<c>Rect</c>).</summary>
    /// <remarks>ISO 32000-2 §12.5.2, Table 166.</remarks>
    public PdfRectangle Rect { get; }

    /// <summary>Gets the text the annotation had when the edit began (<c>Contents</c>).</summary>
    /// <remarks>ISO 32000-2 §12.5.2, Table 166.</remarks>
    public string OriginalText { get; }

    /// <summary>Gets the text typed so far (<see cref="AnnotationTools.SetEditText"/>); nothing is written until the edit is committed.</summary>
    public string Text { get; internal set; }

    /// <summary>Gets the font size in points (default user space units), from <c>DA</c>; 12 when it names none or auto size.</summary>
    /// <remarks>ISO 32000-2 §12.7.4.3.</remarks>
    public double FontSize { get; }

    /// <summary>Gets the text color as 0xAARRGGBB, from <c>DA</c> (gray and CMYK converted naively); opaque black when it names none.</summary>
    /// <remarks>ISO 32000-2 §12.7.4.3.</remarks>
    public uint TextColor { get; }

    /// <summary>Gets the justification of the text (<c>Q</c>).</summary>
    /// <remarks>ISO 32000-2 §12.5.6.6, Table 177.</remarks>
    public PdfTextJustification Justification { get; }

    /// <summary>
    /// Gets whether the tool has just placed the annotation: committing joins the text to the placement as one step, and canceling
    /// an edit that typed nothing removes the empty box without a trace in the history.
    /// </summary>
    public bool IsNew { get; }

    /// <summary>Gets how many device-independent units one point of the page takes on screen, from the rectangle's screen bounds.</summary>
    /// <param name="screenWidth">The width of <see cref="Rect"/> on screen.</param>
    /// <param name="screenHeight">The height of <see cref="Rect"/> on screen.</param>
    /// <returns>The scale (the square root of the area ratio, so a rotated page gives the same scale); 1 when the rectangle is empty.</returns>
    public double GetScale(double screenWidth, double screenHeight)
    {
        double area = Rect.Width * Rect.Height;
        return area > 0 && screenWidth > 0 && screenHeight > 0 ? Math.Sqrt(screenWidth * screenHeight / area) : 1;
    }
}
