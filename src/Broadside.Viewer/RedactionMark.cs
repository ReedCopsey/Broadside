using Broadside.Annotations;
using Broadside.Diagnostics;

namespace Broadside.Viewer;

/// <summary>One mark of a <see cref="RedactionSession"/>: a Redact annotation of a loaded page, as the review lists it.</summary>
/// <param name="Target">The annotation in the layer (select, move or remove it through <see cref="AnnotationLayer"/>).</param>
/// <param name="PageIndex">The zero-based page.</param>
/// <param name="Quads">The marked areas (<c>QuadPoints</c>); empty when the rectangle is the area.</param>
/// <param name="Rectangle">The annotation's rectangle, in default user space.</param>
/// <param name="OverlayText">The text drawn over the area once applied (<c>OverlayText</c>), or <see langword="null"/>.</param>
/// <remarks>ISO 32000-2 §12.5.6.23, Table 195.</remarks>
public sealed record RedactionMark(AnnotationTarget Target, int PageIndex, IReadOnlyList<PdfQuadrilateral> Quads, PdfRectangle Rectangle, string? OverlayText);

/// <summary>The overlay new redaction marks get: what is drawn over each area once the content under it is removed.</summary>
/// <param name="Fill">The fill (<c>IC</c>); black by default.</param>
/// <param name="OverlayText">The text drawn over the area (<c>OverlayText</c>), or <see langword="null"/> for none.</param>
/// <param name="RepeatOverlayText">Whether the text repeats to fill the area (<c>Repeat</c>).</param>
/// <remarks>ISO 32000-2 §12.5.6.23, Table 195.</remarks>
public sealed record RedactionStyle(PdfDeviceColor Fill, string? OverlayText, bool RepeatOverlayText)
{
    /// <summary>Gets the default style: a black fill and no text.</summary>
    public static RedactionStyle Default { get; } = new(new PdfDeviceColor(0), null, false);
}

/// <summary>
/// What applying redaction marks will do, for the confirmation a shell shows before <see cref="RedactionSession.ApplyAsync"/>:
/// <see cref="Message"/> states that applying cannot be undone, and the warnings that apply.
/// </summary>
/// <param name="MarkCount">The number of marks.</param>
/// <param name="PageIndexes">The zero-based pages that hold marks, in order.</param>
/// <param name="InvalidatesSignatures">Whether the document is signed: applying changes signed content, so the signatures no longer verify.</param>
/// <param name="CoversFormFields">Whether a mark covers a form field's widget: the field's value is cleared.</param>
/// <remarks>ISO 32000-2 §12.5.6.23, §12.8 and §12.7.4.</remarks>
public sealed record RedactionConfirmation(int MarkCount, IReadOnlyList<int> PageIndexes, bool InvalidatesSignatures, bool CoversFormFields)
{
    /// <summary>Gets the title of the confirmation.</summary>
    public string Title => TitleFor(strings: null, culture: null);

    /// <summary>Gets the confirmation's text: what applying removes, that it cannot be undone, and the warnings that apply.</summary>
    public string Message => MessageFor(strings: null, culture: null);

    /// <summary>Gets <see cref="Title"/> in a table and culture (a view passes its own: <see cref="IDocumentViewer.Strings"/>, <see cref="IDocumentViewer.Culture"/>).</summary>
    /// <param name="strings">The table, or <see langword="null"/> for <see cref="ViewerStrings.Default"/>.</param>
    /// <param name="culture">The culture, or <see langword="null"/> for <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>.</param>
    /// <returns>The title.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822", Justification = "Read beside Message, from the confirmation a shell shows.")]
    public string TitleFor(IViewerStrings? strings, System.Globalization.CultureInfo? culture) => ViewerStrings.Resolve(strings, "redaction.confirm.title", culture);

    /// <summary>Gets <see cref="Message"/> in a table and culture.</summary>
    /// <param name="strings">The table, or <see langword="null"/> for <see cref="ViewerStrings.Default"/>.</param>
    /// <param name="culture">The culture, or <see langword="null"/> for <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>.</param>
    /// <returns>The message.</returns>
    public string MessageFor(IViewerStrings? strings, System.Globalization.CultureInfo? culture)
    {
        if (MarkCount == 0)
        {
            return ViewerStrings.Resolve(strings, "redaction.confirm.none", culture);
        }

        string pages = PageIndexes.Count == 1
            ? ViewerStrings.Resolve(strings, "redaction.pages.one", culture)
            : ViewerStrings.Resolve(strings, "redaction.pages.other", culture, PageIndexes.Count);
        string marks = MarkCount == 1
            ? ViewerStrings.Resolve(strings, "redaction.marks.one", culture)
            : ViewerStrings.Resolve(strings, "redaction.marks.other", culture, MarkCount);
        string message = ViewerStrings.Resolve(strings, "redaction.confirm.message", culture, marks, pages);
        if (CoversFormFields)
        {
            message += " " + ViewerStrings.Resolve(strings, "redaction.confirm.fields", culture);
        }

        if (InvalidatesSignatures)
        {
            message += " " + ViewerStrings.Resolve(strings, "redaction.confirm.signed", culture);
        }

        return message;
    }
}

/// <summary>What <see cref="RedactionSession.ApplyAsync"/> removed, and the content it could not remove exactly.</summary>
/// <remarks>ISO 32000-2 §12.5.6.23. The counts are <see cref="PdfRedactionResult"/>'s.</remarks>
public sealed class RedactionResult
{
    internal RedactionResult(int marks, IReadOnlyList<int> pages, PdfRedactionResult result)
    {
        MarkCount = marks;
        PageIndexes = pages;
        GlyphsRemoved = result.GlyphsRemoved;
        ImagesChanged = result.ImagesChanged;
        PathsRemoved = result.PathsRemoved;
        AnnotationsRemoved = result.AnnotationsRemoved;
        FieldsCleared = result.FieldsCleared;
        Diagnostics = result.Diagnostics;
    }

    /// <summary>Gets the number of marks applied.</summary>
    public int MarkCount { get; }

    /// <summary>Gets the zero-based pages redacted, in order.</summary>
    public IReadOnlyList<int> PageIndexes { get; }

    /// <summary>Gets the number of glyphs removed.</summary>
    /// <remarks>ISO 32000-2 §9.4.3.</remarks>
    public int GlyphsRemoved { get; }

    /// <summary>Gets the number of images removed or rewritten.</summary>
    /// <remarks>ISO 32000-2 §8.9.</remarks>
    public int ImagesChanged { get; }

    /// <summary>Gets the number of subpaths removed or cut.</summary>
    /// <remarks>ISO 32000-2 §8.5.</remarks>
    public int PathsRemoved { get; }

    /// <summary>Gets the number of annotations removed: the marks and the annotations under them.</summary>
    /// <remarks>ISO 32000-2 §12.5.2.</remarks>
    public int AnnotationsRemoved { get; }

    /// <summary>Gets the number of form fields whose value was cleared.</summary>
    /// <remarks>ISO 32000-2 §12.7.4.</remarks>
    public int FieldsCleared { get; }

    /// <summary>
    /// Gets the redaction's diagnostics: content removed more coarsely than its marks (an image, text or form removed whole) and the
    /// signatures invalidated. The shell shows them with the summary.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>Gets a summary for the shell to show, such as "3 pages redacted".</summary>
    public string Summary => SummaryFor(strings: null, culture: null);

    /// <summary>Gets <see cref="Summary"/> in a table and culture.</summary>
    /// <param name="strings">The table, or <see langword="null"/> for <see cref="ViewerStrings.Default"/>.</param>
    /// <param name="culture">The culture, or <see langword="null"/> for <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>.</param>
    /// <returns>The summary.</returns>
    public string SummaryFor(IViewerStrings? strings, System.Globalization.CultureInfo? culture) => PageIndexes.Count == 1
        ? ViewerStrings.Resolve(strings, "redaction.summary.one", culture)
        : ViewerStrings.Resolve(strings, "redaction.summary.other", culture, PageIndexes.Count);
}

/// <summary>
/// Asks the app to confirm applying redaction marks (a view's <c>RedactionConfirmationRequested</c> event). With no handler the view
/// shows its own confirmation dialog; a handler answers with <see cref="Confirmed"/>, or with <see cref="PendingConfirmation"/> for an
/// answer that takes time (its own dialog).
/// </summary>
/// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
public sealed class RedactionConfirmationEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="RedactionConfirmationEventArgs"/> class.</summary>
    /// <param name="confirmation">What applying will do.</param>
    public RedactionConfirmationEventArgs(RedactionConfirmation confirmation)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        Confirmation = confirmation;
    }

    /// <summary>Gets what applying will do, and the text to show.</summary>
    public RedactionConfirmation Confirmation { get; }

    /// <summary>Gets or sets whether to apply (default <see langword="false"/>: nothing is applied).</summary>
    public bool Confirmed { get; set; }

    /// <summary>Gets or sets an answer that is not known yet, such as the app's own dialog; it takes precedence over <see cref="Confirmed"/>.</summary>
    public Task<bool>? PendingConfirmation { get; set; }
}
