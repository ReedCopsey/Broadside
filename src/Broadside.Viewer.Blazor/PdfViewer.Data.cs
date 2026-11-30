using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace Broadside.Viewer.Blazor;

/// <content>Importing and exporting annotations and form data as FDF and XFDF (issue #663).</content>
public sealed partial class PdfViewer : IDocumentDataFiles
{
    private DocumentDataExchange? _dataExchange;
    private TaskCompletionSource<DataImportResult?>? _dataPicked;

    /// <summary>
    /// Gets the annotation and form data exchange of the open document, or <see langword="null"/> while nothing is open: export as
    /// XFDF or FDF, and import as one undoable edit. It names the picked file, or <see cref="Source"/>'s, as the data's source document.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public DocumentDataExchange? DataExchange => DataFlows.Exchange(ref _dataExchange, Annotations, DataSource);

    /// <summary>
    /// Gets or sets what <see cref="ImportDataAsync"/> (and so the toolbar's <see cref="ViewerCommandIds.DataImport"/>) applies, or
    /// <see langword="null"/> (the default) for annotations and form data, keeping an annotation already in the document over the
    /// file's copy of the same name.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8.3.</remarks>
    [Parameter]
    public DataImportOptions? DataImportOptions { get; set; }

    private string? DataSource => _pickedName ?? (_controller?.Session is null ? null : Source?.OriginalString);

    /// <summary>
    /// Shows the browser's file picker for an XFDF or FDF file and imports it into the open document as one undoable edit.
    /// </summary>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>What was imported, or <see langword="null"/> when nothing is open, no file was picked, or the import failed (reported through <see cref="OnError"/>).</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1). Call it from a user gesture (a click): browsers open pickers only then.</remarks>
    public async Task<DataImportResult?> ImportDataAsync(CancellationToken cancellationToken = default)
    {
        if (_controller is null || !_attached || DataExchange is null)
        {
            return null;
        }

        var picked = new TaskCompletionSource<DataImportResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dataPicked = picked;
        if (!await ViewerInterop.PickDataFile(_controller.ElementId).ConfigureAwait(true))
        {
            picked.TrySetResult(null);
        }

        return await picked.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Exports the open document's annotations or field values and hands the file to the browser as a download.</summary>
    /// <param name="content">What to export.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>Whether the file was written; a failure is reported through <see cref="OnError"/>.</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1). The file is built in memory before the download starts.</remarks>
    public async Task<bool> SaveDataAsync(ViewerDataContent content, ViewerDataFormat format, CancellationToken cancellationToken = default)
    {
        var buffer = new MemoryStream();
        if (!await DataFlows.SaveAsync(DataExchange, content, format, () => Task.FromResult<Stream?>(buffer), ReportError, cancellationToken).ConfigureAwait(true))
        {
            return false;
        }

        byte[] bytes = buffer.ToArray();
        string type = format == ViewerDataFormat.Fdf ? "application/vnd.fdf" : "application/vnd.adobe.xfdf";
        ViewerInterop.Download(bytes, DataFlows.SuggestedFileName(DataSource, format), type);
        return true;
    }

    private void RenderDataInput(RenderTreeBuilder builder)
    {
        builder.OpenRegion(45);
        builder.OpenComponent<InputFile>(0);
        builder.AddAttribute(1, "class", "bs-data-input");
        builder.AddAttribute(2, "accept", ".xfdf,.fdf,application/vnd.adobe.xfdf,application/vnd.fdf");
        builder.AddAttribute(3, "hidden", true);
        builder.AddAttribute(4, "tabindex", "-1");
        builder.AddAttribute(5, "aria-hidden", "true");
        builder.AddAttribute(6, nameof(InputFile.OnChange), EventCallback.Factory.Create<InputFileChangeEventArgs>(this, OnDataPickedAsync));
        builder.CloseComponent();
        builder.CloseRegion();
    }

    private async Task OnDataPickedAsync(InputFileChangeEventArgs e)
    {
        TaskCompletionSource<DataImportResult?>? waiting = _dataPicked;
        _dataPicked = null;
        DataImportResult? result = null;
        if (e.FileCount > 0)
        {
            IBrowserFile file = e.File;
            result = await DataFlows.ImportAsync(
                DataExchange,
                async () =>
                {
                    var bytes = new MemoryStream();
                    Stream stream = file.OpenReadStream(file.Size);
                    await using (stream.ConfigureAwait(true))
                    {
                        await stream.CopyToAsync(bytes).ConfigureAwait(true);
                    }

                    bytes.Position = 0;
                    return bytes;
                },
                DataImportOptions,
                ReportError,
                CancellationToken.None).ConfigureAwait(true);
            RequestRender();
        }

        waiting?.TrySetResult(result);
    }
}
