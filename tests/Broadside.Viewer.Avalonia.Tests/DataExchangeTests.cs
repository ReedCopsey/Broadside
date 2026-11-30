using System.Text;
using Broadside.Forms;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view's data commands (issue #663), headless: export and import of form data as XFDF through the toolbar.</summary>
public sealed class DataExchangeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_toolbars_data_commands_export_and_import_form_data_as_one_undoable_edit() => Ui.RunAsync(async () =>
    {
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("acroform-fields.pdf"));
        using var toolbar = new ViewerToolbar(viewer.Viewer, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Data]));
        var import = (ViewerButtonCommand)toolbar.Find(ViewerCommandIds.DataImport)!;
        var export = (ViewerChoiceCommand)toolbar.Find(ViewerCommandIds.DataExport)!;
        Assert.True(import.IsEnabled && export.IsEnabled);

        var exported = new CapturedStream();
        string? suggested = null;
        viewer.Viewer.DataSavePicker = name =>
        {
            suggested = name;
            return exported.HandOver();
        };
        export.Selected = 2; // form data as XFDF
        string xfdf = Encoding.UTF8.GetString(await exported.Written.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.Equal("acroform-fields.xfdf", suggested);
        Assert.Contains("<f href=\"acroform-fields.pdf\"", xfdf, StringComparison.Ordinal);

        PdfTextField name = (PdfTextField)viewer.Viewer.CurrentSession!.Document.AcroForm!.FindField("name")!;
        string before = name.Value!;
        viewer.Viewer.DataOpenPicker = () => Task.FromResult<Stream?>(new MemoryStream(Encoding.UTF8.GetBytes(xfdf.Replace($"<value>{before}</value>", "<value>Grace</value>", StringComparison.Ordinal))));
        import.Execute();
        EditHistory history = viewer.Viewer.Annotations!.History!;
        for (int i = 0; i < 300 && history.UndoName is null; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal("Grace", name.Value);
        Assert.Equal("Import data", history.UndoName);
        Assert.True(history.Undo());
        Assert.Equal(before, name.Value);
        Assert.Empty(viewer.Errors);
    });

    /// <summary>A stream whose bytes are handed over when the view disposes it.</summary>
    private sealed class CapturedStream : MemoryStream
    {
        private readonly TaskCompletionSource<byte[]> _written = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<byte[]> Written => _written.Task;

        public Task<Stream?> HandOver() => Task.FromResult<Stream?>(this);

        protected override void Dispose(bool disposing)
        {
            _written.TrySetResult(ToArray());
            base.Dispose(disposing);
        }
    }
}
