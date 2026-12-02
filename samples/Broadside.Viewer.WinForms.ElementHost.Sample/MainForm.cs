using System.Globalization;
using Broadside.Fonts.Cmaps;
using Broadside.Fonts.Standard14;
using Broadside.Rendering;
using Broadside.Viewer.Wpf;
using WpfHost = System.Windows.Forms.Integration.ElementHost;

namespace Broadside.Viewer.WinForms.ElementHost.Sample;

/// <summary>
/// A Windows Forms window that hosts the WPF <see cref="PdfView"/> through an <see cref="WpfHost"/> (#676): a tool strip to open a
/// file or a sample document, move between pages, zoom, search and switch to dark mode, and a status strip with what the view shows.
/// </summary>
/// <remarks>
/// <para>
/// The WPF control runs unchanged; the form talks to it through its public members and events, which raise on the UI thread both
/// frameworks share. <c>Broadside.Viewer.WinForms</c> is the native shell; this sample is for an app that already uses the WPF one.
/// </para>
/// <para>
/// ElementHost's known limits, which the native shell does not have: keyboard focus does not move by Tab between the hosted view and
/// the form's controls (the form gives it focus explicitly, as below); nothing of Windows Forms can draw over the hosted area
/// (airspace: a tooltip or menu of the form shows above it, a control placed over it does not); and the hosted content follows the
/// form's DPI only with per-monitor V2 awareness, set here in the project file, and may draw blurred for a moment when the window
/// moves to a monitor with another scale. There is no designer support for the hosted control.
/// </para>
/// </remarks>
internal sealed class MainForm : Form
{
    private readonly PdfView _view = new();
    private readonly ToolStripComboBox _documents = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 220 };
    private readonly ToolStripTextBox _query = new() { AutoSize = false, Width = 160 };
    private readonly ToolStripStatusLabel _pageStatus = new();
    private readonly ToolStripStatusLabel _zoomStatus = new();
    private readonly ToolStripStatusLabel _searchStatus = new();
    private readonly ToolStripStatusLabel _message = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private DocumentSearch? _search;
    private bool _revealFirst;

    public MainForm(string? path)
    {
        Text = "Broadside Viewer (WPF in Windows Forms)";
        ClientSize = new Size(1000, 760);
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

        // The WPF view fills the host; the host is an ordinary Windows Forms control.
        var host = new WpfHost { Dock = DockStyle.Fill, Child = _view, TabStop = true };

        foreach (string document in SampleDocuments())
        {
            _documents.Items.Add(new SampleDocument(document));
        }

        _documents.SelectedIndexChanged += (_, _) =>
        {
            if (_documents.SelectedItem is SampleDocument document)
            {
                Open(document.Path);
            }
        };
        _query.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Find();
                e.Handled = e.SuppressKeyPress = true;
            }
        };

        var dark = new ToolStripButton("Dark") { CheckOnClick = true };
        dark.CheckedChanged += (_, _) => _view.ColorFilter = dark.Checked ? ColorFilter.DarkMode : ColorFilter.None;

        var tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
        tools.Items.AddRange(
        [
            Button("Open…", "Open a file", OpenFile),
            _documents,
            new ToolStripSeparator(),
            Button("◀", "Previous page", _view.PreviousPage),
            Button("▶", "Next page", _view.NextPage),
            Button("−", "Zoom out", () => _view.ZoomBy(1 / 1.25)),
            Button("+", "Zoom in", () => _view.ZoomBy(1.25)),
            Button("Fit width", "Fit the page width", () => _view.ZoomTo(ZoomMode.FitWidth)),
            new ToolStripSeparator(),
            _query,
            Button("Find", "Find in the document", Find),
            Button("↑", "Previous match", () => Step(-1)),
            Button("↓", "Next match", () => Step(1)),
            new ToolStripSeparator(),
            dark,
        ]);

        var status = new StatusStrip();
        status.Items.AddRange([_pageStatus, _zoomStatus, _searchStatus, _message]);

        // Fill first, then the edges: docking lays out the last-added control first.
        Controls.Add(host);
        Controls.Add(tools);
        Controls.Add(status);

        Shown += (_, _) =>
        {
            if (path is not null)
            {
                Open(path);
            }
            else if (_documents.Items.Count > 0)
            {
                _documents.SelectedIndex = 0;
            }

            // Tab does not cross into the hosted view: give it focus so its keys (arrows, Page Up/Down, Ctrl+C, F3) work at once.
            host.Focus();
            _view.Focus();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _view.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Open(string file)
    {
        _message.Text = string.Empty;
        _searchStatus.Text = string.Empty;
        _view.Source = file;
    }

    private void OpenFile()
    {
        using var dialog = new OpenFileDialog { Filter = "PDF documents (*.pdf)|*.pdf|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            Open(dialog.FileName);
        }
    }

    private void ShowState(PdfViewState state)
    {
        _pageStatus.Text = state.IsLoading ? "Opening…" : string.Create(CultureInfo.InvariantCulture, $"Page {state.PageIndex + 1} of {state.PageCount}");
        _zoomStatus.Text = string.Create(CultureInfo.InvariantCulture, $"{Math.Round(state.Zoom * 100)} %");
        if (!ReferenceEquals(_view.Search, _search))
        {
            _search = _view.Search;
            if (_search is { } search)
            {
                // Raised on the indexing thread: the status follows on the UI thread.
                search.Changed += (_, _) => BeginInvoke(() => ShowSearch(search));
            }
        }
    }

    private void Find()
    {
        if (_search is not { } search)
        {
            return;
        }

        _revealFirst = true;
        search.Search(_query.Text, null, _view.State.PageIndex);
        ShowSearch(search);
    }

    private void Step(int direction)
    {
        if (_search?.MatchCount > 0)
        {
            SearchMatch? match = direction < 0 ? _search.Previous() : _search.Next();
            if (match is not null)
            {
                _view.Reveal(match.PageIndex, match.Bounds);
            }

            ShowSearch(_search);
        }
    }

    private void ShowSearch(DocumentSearch search)
    {
        if (!ReferenceEquals(search, _search))
        {
            return;
        }

        if (_revealFirst && search.Current is { } first)
        {
            _revealFirst = false;
            _view.Reveal(first.PageIndex, first.Bounds);
        }

        _searchStatus.Text = search.Query.Length == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{search.CurrentIndex + 1} of {search.MatchCount}{(search.IsSearchComplete ? string.Empty : "+")}");
    }

    private static ToolStripButton Button(string text, string name, Action click)
    {
        var button = new ToolStripButton(text) { ToolTipText = name, AccessibleName = name };
        button.Click += (_, _) => click();
        return button;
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
