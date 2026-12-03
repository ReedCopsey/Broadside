using System.Globalization;
using Broadside.Fonts.Cmaps;
using Broadside.Fonts.Standard14;
using Broadside.Rendering;

namespace Broadside.Viewer.WinForms.Sample;

/// <summary>
/// A window around the Windows Forms <see cref="PdfView"/>: the shell's <see cref="PdfToolbar"/> (open, save, pages, zoom, find and
/// the rest of the shared toolbar model) on top, its <see cref="PdfSidebar"/> (thumbnails, outline, search, attachments, layers,
/// comments) on the left, and a status strip with what the view shows. A combo box opens the repository's sample documents.
/// </summary>
internal sealed class MainForm : Form
{
    private readonly PdfView _view = new() { Dock = DockStyle.Fill, Name = "Viewer", AccessibleName = "Document" };
    private readonly ToolStripStatusLabel _pageStatus = new() { Name = "PageStatus" };
    private readonly ToolStripStatusLabel _zoomStatus = new() { Name = "ZoomStatus" };
    private readonly ToolStripStatusLabel _message = new() { Name = "Message", Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public MainForm(string? path)
    {
        Text = "Broadside Viewer (Windows Forms)";
        Name = "MainWindow";
        ClientSize = new Size(1100, 800);
        AutoScaleMode = AutoScaleMode.Dpi;

        _view.Options = new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UsePredefinedCMaps());
        _view.StateChanged += (_, e) => ShowState(e.State);
        _view.Error += (_, e) => _message.Text = "Error: " + e.Exception.Message;
        _view.ActionRequested += (_, e) =>
        {
            // A link to a web page or another file is shown, never followed by the view.
            if (e.Uri is { } uri)
            {
                _message.Text = "Link: " + uri;
            }
        };

        var toolbar = new PdfToolbar { Viewer = _view, Dock = DockStyle.Top };
        var sidebar = new PdfSidebar { Viewer = _view, Dock = DockStyle.Fill };
        sidebar.AttachmentOpening += (_, e) => _message.Text = "Attachment: " + e.Item.FileName;

        var documents = new ToolStripComboBox { Name = "Documents", AccessibleName = "Sample documents", DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 220 };
        foreach (string document in SampleDocuments())
        {
            documents.Items.Add(new SampleDocument(document));
        }

        documents.SelectedIndexChanged += (_, _) =>
        {
            if (documents.SelectedItem is SampleDocument document)
            {
                _message.Text = string.Empty;
                _view.Source = document.Path;
            }
        };
        var dark = new ToolStripButton("Dark") { Name = "DarkMode", CheckOnClick = true };
        dark.CheckedChanged += (_, _) => _view.ColorFilter = dark.Checked ? ColorFilter.DarkMode : ColorFilter.None;
        var samples = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
        samples.Items.AddRange([documents, dark]);

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, SplitterDistance = 240 };
        split.Panel1.Controls.Add(sidebar);
        split.Panel2.Controls.Add(_view);

        var status = new StatusStrip();
        status.Items.AddRange([_pageStatus, _zoomStatus, _message]);

        // Fill first, then the edges: docking lays out the last-added control first.
        Controls.Add(split);
        Controls.Add(toolbar);
        Controls.Add(samples);
        Controls.Add(status);

        Shown += (_, _) =>
        {
            if (path is not null)
            {
                _view.Source = path;
            }
            else if (documents.Items.Count > 0)
            {
                documents.SelectedIndex = 0;
            }

            _view.Focus();
        };
    }

    private void ShowState(PdfViewState state)
    {
        _pageStatus.Text = state.IsLoading ? "Opening…" : string.Create(CultureInfo.InvariantCulture, $"Page {state.PageIndex + 1} of {state.PageCount}");
        _zoomStatus.Text = string.Create(CultureInfo.InvariantCulture, $"{Math.Round(state.Zoom * 100)} %");
    }

    // The repository's representative documents (samples/documents/pdf), found by walking up from the executable.
    private static IEnumerable<string> SampleDocuments()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = System.IO.Path.Combine(directory.FullName, "samples", "documents", "pdf");
            if (Directory.Exists(candidate))
            {
                return Directory.GetFiles(candidate, "*.pdf").Order(StringComparer.Ordinal);
            }
        }

        return [];
    }

    private sealed record SampleDocument(string Path)
    {
        public override string ToString() => System.IO.Path.GetFileName(Path);
    }
}
