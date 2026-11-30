namespace Broadside.Viewer;

/// <summary>The file formats a <see cref="DocumentDataExchange"/> exports annotations and form data to.</summary>
/// <remarks>
/// ISO 32000-2 §12.7.8 (forms data format); XFDF is ISO 19444-1, which Broadside follows through Adobe's public XFDF 3.0
/// specification (see <see cref="Forms.PdfFormDataFormat"/>).
/// </remarks>
public enum ViewerDataFormat
{
    /// <summary>XML Forms Data Format: an XML file whose root is <c>&lt;xfdf&gt;</c> (Adobe XFDF 3.0, ISO 19444-1).</summary>
    Xfdf,

    /// <summary>Forms Data Format: a PDF-syntax file with a <c>%FDF-1.2</c> header (ISO 32000-2 §12.7.8).</summary>
    Fdf,
}

/// <summary>What a view's data export writes (<see cref="IDocumentDataFiles.SaveDataAsync"/>).</summary>
/// <remarks>ISO 32000-2 §12.7.8.3.2 (field values) and §12.7.8.3.4 (annotations).</remarks>
public enum ViewerDataContent
{
    /// <summary>The markup annotations (comments) of every page, with their pop-ups.</summary>
    Annotations,

    /// <summary>The values of the interactive form's fields.</summary>
    FormData,
}
