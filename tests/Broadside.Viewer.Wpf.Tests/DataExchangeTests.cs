using System.Text;
using Broadside.Forms;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>The WPF view's data commands (issue #663): export and import of form data as XFDF through the toolbar, on an STA thread.</summary>
public sealed class DataExchangeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_toolbars_data_commands_export_and_import_form_data_as_one_undoable_edit() => Sta.Run(async () =>
    {
        var view = new PdfView { Options = Shell.Options(), OpenFilePicker = () => Shell.CorpusFile("acroform-fields.pdf") };
        Assert.True(await view.OpenFileAsync(Token));
        using var toolbar = new ViewerToolbar(view, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Data]));
        var import = (ViewerButtonCommand)toolbar.Find(ViewerCommandIds.DataImport)!;
        var export = (ViewerChoiceCommand)toolbar.Find(ViewerCommandIds.DataExport)!;
        Assert.True(import.IsEnabled && export.IsEnabled);

        var exported = new CapturedStream();
        string? suggested = null;
        view.DataSavePicker = name =>
        {
            suggested = name;
            return exported;
        };
        export.Selected = 2; // form data as XFDF
        string xfdf = Encoding.UTF8.GetString(await exported.Written.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.Equal("acroform-fields.xfdf", suggested);
        Assert.Contains("<f href=\"acroform-fields.pdf\"", xfdf, StringComparison.Ordinal);

        var name = (PdfTextField)view.CurrentSession!.Document.AcroForm!.FindField("name")!;
        string before = name.Value!;
        view.DataOpenPicker = () => new MemoryStream(Encoding.UTF8.GetBytes(xfdf.Replace($"<value>{before}</value>", "<value>Grace</value>", StringComparison.Ordinal)));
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
        view.Dispose();
    });

    /// <summary>A stream whose bytes are handed over when the view disposes it.</summary>
    private sealed class CapturedStream : MemoryStream
    {
        private readonly TaskCompletionSource<byte[]> _written = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<byte[]> Written => _written.Task;

        protected override void Dispose(bool disposing)
        {
            _written.TrySetResult(ToArray());
            base.Dispose(disposing);
        }
    }
}
