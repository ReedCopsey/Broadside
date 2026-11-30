using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;

namespace Broadside.Viewer.Maui;

/// <content>Importing and exporting annotations and form data as FDF and XFDF (issue #663).</content>
public sealed partial class PdfView : IDocumentDataFiles
{
    private static readonly FilePickerFileType DataFileTypes = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.iOS] = ["public.xml", "public.data"],
        [DevicePlatform.MacCatalyst] = ["public.xml", "public.data"],
        [DevicePlatform.Android] = ["application/vnd.adobe.xfdf", "application/vnd.fdf", "application/xml", "text/xml", "application/octet-stream"],
        [DevicePlatform.WinUI] = [".xfdf", ".fdf"],
    });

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

    /// <summary>Shows the platform's file picker (<see cref="FilePicker"/>) for an XFDF or FDF file and imports it into the open document as one undoable edit.</summary>
    /// <param name="cancellationToken">Cancels reading the file.</param>
    /// <returns>What was imported, or <see langword="null"/> when nothing is open, no file was picked, or the import failed (raised as <see cref="Error"/>).</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public Task<DataImportResult?> ImportDataAsync(CancellationToken cancellationToken = default) =>
        DataFlows.ImportAsync(DataExchange, DataOpenPicker ?? PickDataFileAsync, DataImportOptions, ReportDataError, cancellationToken);

    /// <summary>
    /// Exports the open document's annotations or field values to a file in the app's cache directory and offers it through the
    /// platform's share sheet, where the user saves it to Files, a drive or another app: MAUI has no save picker.
    /// </summary>
    /// <param name="content">What to export.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>Whether the file was written; a failure is raised as <see cref="Error"/>.</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public async Task<bool> SaveDataAsync(ViewerDataContent content, ViewerDataFormat format, CancellationToken cancellationToken = default)
    {
        string suggested = DataFlows.SuggestedFileName(Source, format);
        if (DataSavePicker is { } pick)
        {
            return await DataFlows.SaveAsync(DataExchange, content, format, () => pick(suggested), ReportDataError, cancellationToken).ConfigureAwait(true);
        }

        string? path = null;
        bool written = await DataFlows.SaveAsync(
            DataExchange,
            content,
            format,
            () =>
            {
                string directory = Path.Combine(FileSystem.Current.CacheDirectory, "Broadside", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                path = Path.Combine(directory, suggested);
                return Task.FromResult<Stream?>(File.Create(path));
            },
            ReportDataError,
            cancellationToken).ConfigureAwait(true);
        if (!written || path is null)
        {
            return false;
        }

        try
        {
            string type = format == ViewerDataFormat.Fdf ? "application/vnd.fdf" : "application/vnd.adobe.xfdf";
            await Share.Default.RequestAsync(new ShareFileRequest(suggested, new ShareFile(path, type))).ConfigureAwait(true);
            return true;
        }
#pragma warning disable CA1031 // the host hears why the file was not shared
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            ReportDataError(exception);
            return false;
        }
    }

    private void ReportDataError(Exception exception) => Error?.Invoke(this, new PdfViewErrorEventArgs(exception));

    private static async Task<Stream?> PickDataFileAsync()
    {
        FileResult? file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Import annotations and form data", FileTypes = DataFileTypes }).ConfigureAwait(true);
        return file is null ? null : await file.OpenReadAsync().ConfigureAwait(true);
    }
}
