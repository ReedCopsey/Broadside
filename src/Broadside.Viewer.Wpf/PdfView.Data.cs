using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Broadside.Viewer.Wpf;

/// <content>Importing and exporting annotations and form data as FDF and XFDF (issue #663).</content>
public sealed partial class PdfView : IDocumentDataFiles
{
    private const string DataFilter = "Form data (*.xfdf;*.fdf)|*.xfdf;*.fdf|All files (*.*)|*.*";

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
    internal Func<Stream?>? DataOpenPicker { get; set; }

    /// <summary>Gets or sets the data save picker (tests): takes the suggested name, returns the stream to write, or <see langword="null"/>.</summary>
    internal Func<string, Stream?>? DataSavePicker { get; set; }

    /// <summary>Shows the standard open-file dialog for an XFDF or FDF file and imports it into the open document as one undoable edit.</summary>
    /// <param name="cancellationToken">Cancels reading the file.</param>
    /// <returns>What was imported, or <see langword="null"/> when nothing is open, no file was picked, or the import failed (raised as <see cref="Error"/>).</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public Task<DataImportResult?> ImportDataAsync(CancellationToken cancellationToken = default) =>
        DataFlows.ImportAsync(DataExchange, () => Task.FromResult((DataOpenPicker ?? PickDataFile)()), DataImportOptions, ReportDataError, cancellationToken);

    /// <summary>Shows the standard save-file dialog and exports the open document's annotations or field values there.</summary>
    /// <param name="content">What to export.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>Whether the file was written; a failure is raised as <see cref="Error"/>.</returns>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public Task<bool> SaveDataAsync(ViewerDataContent content, ViewerDataFormat format, CancellationToken cancellationToken = default)
    {
        string suggested = DataFlows.SuggestedFileName(Source, format);
        return DataFlows.SaveAsync(DataExchange, content, format, () => Task.FromResult((DataSavePicker ?? PickDataSaveFile)(suggested)), ReportDataError, cancellationToken);
    }

    private void ReportDataError(Exception exception) => Error?.Invoke(this, new PdfViewErrorEventArgs(exception));

    private FileStream? PickDataFile()
    {
        var dialog = new OpenFileDialog { Filter = DataFilter, CheckFileExists = true };
        bool picked = (Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true;
        return picked ? File.OpenRead(dialog.FileName) : null;
    }

    private FileStream? PickDataSaveFile(string suggested)
    {
        string extension = Path.GetExtension(suggested);
        var dialog = new SaveFileDialog
        {
            Filter = extension == ".fdf" ? "FDF (*.fdf)|*.fdf" : "XFDF (*.xfdf)|*.xfdf",
            FileName = suggested,
            DefaultExt = extension,
            AddExtension = true,
            OverwritePrompt = true,
        };
        bool picked = (Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true;
        return picked ? File.Create(dialog.FileName) : null;
    }
}
