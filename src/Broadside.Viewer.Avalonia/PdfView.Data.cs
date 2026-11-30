using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Broadside.Viewer.Avalonia;

/// <content>Importing and exporting annotations and form data as FDF and XFDF (issue #663).</content>
public sealed partial class PdfView : IDocumentDataFiles
{
    private FilePickerFileType DataFiles() => new(ShellText.Get(this, "files.formData")) { Patterns = ["*.xfdf", "*.fdf"], MimeTypes = ["application/vnd.adobe.xfdf", "application/vnd.fdf"] };

    private DocumentDataExchange? _dataExchange;

    /// <summary>
    /// Gets the annotation and form data exchange of the open document, or <see langword="null"/> while nothing is open: export as
    /// XFDF or FDF, and import as one undoable edit. It names <see cref="Source"/>'s file as the data's source document.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public DocumentDataExchange? DataExchange => DataFlows.Exchange(ref _dataExchange, Annotations, Source);

    /// <summary>
    /// Gets or sets what <see cref="ImportDataAsync"/> (and so the toolbar's <see cref="ViewerCommandIds.DataImport"/>) applies, or
    /// <see langword="null"/> (the default) for annotations and form data, keeping an annotation already in the document over the
    /// file's copy of the same name.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8.3.</remarks>
    public DataImportOptions? DataImportOptions { get; set; }

    /// <summary>Gets or sets the data file picker (tests): returns the picked file's stream, or <see langword="null"/> when canceled.</summary>
    internal Func<Task<Stream?>>? DataOpenPicker { get; set; }

    /// <summary>Gets or sets the data save picker (tests): takes the suggested name, returns the stream to write, or <see langword="null"/>.</summary>
    internal Func<string, Task<Stream?>>? DataSavePicker { get; set; }

    /// <summary>Shows the storage provider's open-file picker for an XFDF or FDF file and imports it into the open document as one undoable edit.</summary>
    /// <param name="cancellationToken">Cancels reading the file.</param>
    /// <returns>What was imported, or <see langword="null"/> when nothing is open, no file was picked, or the import failed (raised as <see cref="Error"/>).</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public Task<DataImportResult?> ImportDataAsync(CancellationToken cancellationToken = default) =>
        DataFlows.ImportAsync(DataExchange, DataOpenPicker ?? PickDataFileAsync, DataImportOptions, ReportDataError, cancellationToken);

    /// <summary>Shows the storage provider's save-file picker and exports the open document's annotations or field values there.</summary>
    /// <param name="content">What to export.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>Whether the file was written; a failure is raised as <see cref="Error"/>.</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public Task<bool> SaveDataAsync(ViewerDataContent content, ViewerDataFormat format, CancellationToken cancellationToken = default)
    {
        string suggested = DataFlows.SuggestedFileName(Source, format);
        return DataFlows.SaveAsync(DataExchange, content, format, () => (DataSavePicker ?? PickDataSaveFileAsync)(suggested), ReportDataError, cancellationToken);
    }

    private void ReportDataError(Exception exception) => Error?.Invoke(this, new PdfViewErrorEventArgs(exception));

    private async Task<Stream?> PickDataFileAsync()
    {
        IReadOnlyList<IStorageFile> files = TopLevel.GetTopLevel(this)?.StorageProvider is { CanOpen: true } storage
            ? await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = ShellText.Get(this, "files.importDataTitle"), FileTypeFilter = [DataFiles()] }).ConfigureAwait(true)
            : [];
        return files.Count > 0 ? await files[0].OpenReadAsync().ConfigureAwait(true) : null;
    }

    private async Task<Stream?> PickDataSaveFileAsync(string suggested)
    {
        string extension = Path.GetExtension(suggested);
        var type = new FilePickerFileType(extension == ".fdf" ? "FDF" : "XFDF") { Patterns = ["*" + extension] };
        IStorageFile? file = TopLevel.GetTopLevel(this)?.StorageProvider is { CanSave: true } storage
            ? await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = ShellText.Get(this, "files.exportDataTitle"), SuggestedFileName = suggested, DefaultExtension = extension.TrimStart('.'), FileTypeChoices = [type], ShowOverwritePrompt = true }).ConfigureAwait(true)
            : null;
        return file is null ? null : await file.OpenWriteAsync().ConfigureAwait(true);
    }
}
