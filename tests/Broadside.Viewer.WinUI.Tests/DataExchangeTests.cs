using System.Text;
using Broadside.Forms;
using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>
/// The WinUI shell's data commands (issue #663) apart from its framework: the toolbar's <c>data.export</c> and <c>data.import</c> through
/// the shell's <c>DataFlows</c> over its controller's annotation layer and edit history. The pickers run in the platform UI tests.
/// </summary>
public sealed class DataExchangeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_toolbars_data_commands_export_and_import_form_data_as_one_undoable_edit() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Corpus.Bytes("acroform-fields.pdf"));
        var viewer = new DataViewer(new PdfToolbarTests.ControllerViewer(shell), "forms/acroform-fields.pdf");
        using var toolbar = new ViewerToolbar(viewer, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Data]));
        var import = (ViewerButtonCommand)toolbar.Find(ViewerCommandIds.DataImport)!;
        var export = (ViewerChoiceCommand)toolbar.Find(ViewerCommandIds.DataExport)!;
        Assert.True(import.IsEnabled && export.IsEnabled);

        export.Selected = 2; // form data as XFDF
        string xfdf = Encoding.UTF8.GetString(await viewer.Exported.Task.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.Equal("acroform-fields.xfdf", viewer.Suggested);
        Assert.Contains("<f href=\"acroform-fields.pdf\"", xfdf, StringComparison.Ordinal);

        var name = (PdfTextField)shell.Controller.Session!.Document.AcroForm!.FindField("name")!;
        string before = name.Value!;
        viewer.Import = Encoding.UTF8.GetBytes(xfdf.Replace($"<value>{before}</value>", "<value>Grace</value>", StringComparison.Ordinal));
        import.Execute();
        DataImportResult? result = await viewer.Imported.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.True(result!.FieldsSet > 0);
        Assert.Equal("Grace", name.Value);
        EditHistory history = shell.Controller.Annotations!.History!;
        Assert.Equal("Import data", history.UndoName);
        Assert.True(history.Undo());
        Assert.Equal(before, name.Value);
        Assert.Empty(viewer.Errors);
    });

    /// <summary>The view's data commands, as <c>PdfView.Data.cs</c> wires them to <c>DataFlows</c>, over the test viewer.</summary>
    private sealed class DataViewer(PdfToolbarTests.ControllerViewer inner, string source) : IDocumentViewer, IDocumentDataFiles
    {
        private DocumentDataExchange? _exchange;

        public event EventHandler? ViewChanged
        {
            add => inner.ViewChanged += value;
            remove => inner.ViewChanged -= value;
        }

        public event EventHandler? ViewportChanged
        {
            add => inner.ViewportChanged += value;
            remove => inner.ViewportChanged -= value;
        }

        public bool TryGetPagePoint(double x, double y, out PagePoint point) => inner.TryGetPagePoint(x, y, out point);

        public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform) => inner.TryGetPageTransform(pageIndex, out transform);

        public TaskCompletionSource<byte[]> Exported { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<DataImportResult?> Imported { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? Suggested { get; private set; }

        public byte[]? Import { get; set; }

        public List<Exception> Errors { get; } = [];

        public DocumentSession? Session => inner.Session;

        public int PageIndex => inner.PageIndex;

        public int PageCount => inner.PageCount;

        public double Zoom => inner.Zoom;

        public TextSelection? Selection => inner.Selection;

        public DocumentSearch? Search => inner.Search;

        public AnnotationLayer? Annotations => inner.Annotations;

        public PageLabelTable? PageLabels => inner.PageLabels;

        public PageLayoutOptions? LayoutOptions => inner.LayoutOptions;

        public ColorFilter? ColorFilter
        {
            get => inner.ColorFilter;
            set => inner.ColorFilter = value;
        }

        public async Task<DataImportResult?> ImportDataAsync(CancellationToken cancellationToken = default)
        {
            DataImportResult? result = await DataFlows.ImportAsync(
                DataFlows.Exchange(ref _exchange, Annotations, source), () => Task.FromResult<Stream?>(new MemoryStream(Import!)), null, Errors.Add, cancellationToken);
            Imported.TrySetResult(result);
            return result;
        }

        public async Task<bool> SaveDataAsync(ViewerDataContent content, ViewerDataFormat format, CancellationToken cancellationToken = default)
        {
            Suggested = DataFlows.SuggestedFileName(source, format);
            var output = new MemoryStream();
            bool written = await DataFlows.SaveAsync(
                DataFlows.Exchange(ref _exchange, Annotations, source), content, format, () => Task.FromResult<Stream?>(output), Errors.Add, cancellationToken);
            Exported.TrySetResult(output.ToArray());
            return written;
        }

        public void GoToPage(int pageIndex) => inner.GoToPage(pageIndex);

        public void NextPage() => inner.NextPage();

        public void PreviousPage() => inner.PreviousPage();

        public void GoTo(ViewTarget target) => inner.GoTo(target);

        public void ZoomTo(ZoomMode mode) => inner.ZoomTo(mode);

        public void ZoomBy(double factor) => inner.ZoomBy(factor);

        public void SetLayout(PageLayoutOptions options) => inner.SetLayout(options);

        public void Reveal(int pageIndex, PdfRectangle area) => inner.Reveal(pageIndex, area);
    }
}
