using System.Text;
using Broadside.Forms;
using Broadside.TestSupport;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>The MAUI view's data commands (issue #663) without a platform: export and import of form data as XFDF through the toolbar.</summary>
[Collection(HeavyTestCollection.Name)] // installs a process-wide dispatcher for its view: nothing runs beside it
public sealed class DataExchangeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_toolbars_data_commands_export_and_import_form_data_as_one_undoable_edit() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("acroform-fields.pdf"), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        using var toolbar = new ViewerToolbar(view, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Data]));
        var import = (ViewerButtonCommand)toolbar.Find(ViewerCommandIds.DataImport)!;
        var export = (ViewerChoiceCommand)toolbar.Find(ViewerCommandIds.DataExport)!;
        Assert.True(import.IsEnabled && export.IsEnabled);
        var errors = new List<Exception>();
        view.Error += (_, e) => errors.Add(e.Exception);

        var exported = new CapturedStream();
        string? suggested = null;
        view.DataSavePicker = name =>
        {
            suggested = name;
            return exported.HandOver();
        };
        export.Selected = 2; // form data as XFDF
        string xfdf = Encoding.UTF8.GetString(await exported.Written.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.Equal("document.xfdf", suggested); // a session has no file name
        Assert.Contains("<field name=\"name\">", xfdf, StringComparison.Ordinal);

        var name = (PdfTextField)session.Document.AcroForm!.FindField("name")!;
        string before = name.Value!;
        view.DataOpenPicker = () => Task.FromResult<Stream?>(new MemoryStream(Encoding.UTF8.GetBytes(xfdf.Replace($"<value>{before}</value>", "<value>Grace</value>", StringComparison.Ordinal))));
        import.Execute();
        EditHistory history = view.Annotations!.History!;
        for (int i = 0; i < 300 && history.UndoName is null; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal("Grace", name.Value);
        Assert.Equal("Import data", history.UndoName);
        Assert.True(history.Undo());
        Assert.Equal(before, name.Value);
        Assert.Empty(errors);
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
