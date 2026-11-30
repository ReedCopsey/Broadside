namespace Broadside.Viewer;

/// <summary>
/// The data commands of a view (<see cref="ViewerCommandIds.DataImport"/> and <see cref="ViewerCommandIds.DataExport"/>): each shell's
/// view implements it over its <see cref="DocumentDataExchange"/> with its own platform's file picker, or a browser download and
/// file input in Blazor.
/// </summary>
/// <remarks>
/// ISO 32000-2 §12.7.8 (FDF); Adobe XFDF 3.0 (ISO 19444-1). Issue #663. Both methods run on the UI thread, report a failure through
/// the view's <c>Error</c> event and return <see langword="null"/> or <see langword="false"/> then; they never throw for a canceled picker.
/// </remarks>
public interface IDocumentDataFiles
{
    /// <summary>
    /// Lets the user pick an FDF or XFDF file and imports its annotations and field values into the open document as one undoable edit
    /// (<see cref="DocumentDataExchange.ImportAsync"/>, with the default <see cref="DataImportOptions"/>).
    /// </summary>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>What was imported, or <see langword="null"/> when no file was picked or the import failed.</returns>
    Task<DataImportResult?> ImportDataAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Exports the open document's annotations or field values (<see cref="DocumentDataExchange.SaveAnnotationsAsync"/> or
    /// <see cref="DocumentDataExchange.SaveFormDataAsync"/>) to a file the user picks, or as a browser download in Blazor.
    /// </summary>
    /// <param name="content">What to export.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>Whether the file was written.</returns>
    Task<bool> SaveDataAsync(ViewerDataContent content, ViewerDataFormat format, CancellationToken cancellationToken = default);
}
