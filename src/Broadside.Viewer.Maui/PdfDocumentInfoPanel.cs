using Broadside.Diagnostics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui;

/// <summary>
/// What a <see cref="PdfView"/>'s document is, in three tabs: the document's facts (version, encryption, linearization, the document
/// information dictionary and XMP metadata, PDF/A and PDF/UA identification), the diagnostics the reader recorded while repairing or
/// reading it (Broadside never repairs silently), and its tag tree (the logical structure, as assistive technology reads it).
/// </summary>
/// <remarks>ISO 32000-2 §14.3 (metadata), §14.7 (logical structure), §14.8 (tagged PDF), §7.5.8 (linearization).</remarks>
public sealed class PdfDocumentInfoPanel : ContentView
{
    /// <summary>The <see cref="Viewer"/> property.</summary>
    public static readonly BindableProperty ViewerProperty =
        BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfDocumentInfoPanel), null, propertyChanged: (b, _, n) => ((PdfDocumentInfoPanel)b).Attach((PdfView?)n));

    /// <summary>The <see cref="FileName"/> property.</summary>
    public static readonly BindableProperty FileNameProperty =
        BindableProperty.Create(nameof(FileName), typeof(string), typeof(PdfDocumentInfoPanel), null, propertyChanged: (b, _, _) => ((PdfDocumentInfoPanel)b).Refresh());

    private const int MaxDiagnostics = 300;
    private readonly ViewerFollower _follower;
    private readonly PanelText _text = new();
    private readonly Button[] _tabs;
    private readonly ContentView _body = new();
    private readonly CollectionView _diagnostics = new() { AutomationId = "info-diagnostics" };
    private readonly CollectionView _tags = new() { SelectionMode = SelectionMode.Single, AutomationId = "info-tags" };

    // The two tabs that hold a CollectionView are built once: a view can have one parent only (Android throws when a second layout
    // adds a native view that is still attached to the first), so a tab shows again by changing what it lists, never by a new grid.
    private readonly Label _diagnosticCount = PanelKit.Hint(string.Empty, "info-diagnostic-count");
    private readonly Label _tagHint;
    private readonly Grid _diagnosticsTab;
    private readonly Grid _tagsTab;
    private PdfDocument? _document;
    private TagTree? _tree;
    private int _tab;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to the view whose document it describes.</summary>
    public PdfDocumentInfoPanel()
    {
        _follower = new ViewerFollower(Refresh);
        _tagHint = _text.Hint("info.tags.hint", "info-tag-count");
        _tabs =
        [
            _text.Button("info.tab.document", "info-tab-document", () => ShowTab(0)),
            _text.Button("info.tab.diagnostics", "info-tab-diagnostics", () => ShowTab(1)),
            _text.Button("info.tab.tags", "info-tab-tags", () => ShowTab(2)),
        ];
        _diagnostics.ItemTemplate = new DataTemplate(() =>
        {
            var code = new Label { FontAttributes = FontAttributes.Bold, FontSize = 13 };
            code.SetBinding(Label.TextProperty, static (DiagnosticItem d) => d.Code);
            var severity = new Label { FontSize = 11, TextColor = PanelKit.HintColorFor(_text.Theme) };
            severity.SetBinding(Label.TextProperty, static (DiagnosticItem d) => d.Detail);
            var message = new Label { FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
            message.SetBinding(Label.TextProperty, static (DiagnosticItem d) => d.Message);
            return new VerticalStackLayout { Padding = new Thickness(2, 6), Children = { code, severity, message } };
        });
        _tags.ItemTemplate = new DataTemplate(() =>
        {
            var text = new Label { FontSize = 13, LineBreakMode = LineBreakMode.TailTruncation };
            text.SetBinding(Label.TextProperty, static (TagItem t) => t.Text);
            text.SetBinding(MarginProperty, static (TagItem t) => t.Indent);
            return new ContentView { Padding = new Thickness(2, 6), Content = text };
        });
        _tags.SelectionChanged += (_, e) =>
        {
            if (e.CurrentSelection.Count > 0 && e.CurrentSelection[0] is TagItem item && _tree is not null && item.Row.HasChildren)
            {
                _tree.Toggle(item.Row.Element);
                ShowTags();
            }
        };

        _diagnosticsTab = Tab(_diagnosticCount, _diagnostics);
        _tagsTab = Tab(_tagHint, _tags);
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, RowSpacing = 6 };
        root.Add(PanelKit.Wrap(_tabs));
        root.Add(_body, 0, 1);
        Content = root;
        ShowTab(0);
    }

    /// <summary>Gets or sets the view whose document this panel describes.</summary>
    public PdfView? Viewer
    {
        get => (PdfView?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>Gets or sets the file name the Document tab lists (the view does not know where its document came from).</summary>
    public string? FileName
    {
        get => (string?)GetValue(FileNameProperty);
        set => SetValue(FileNameProperty, value);
    }

    private void Attach(PdfView? view)
    {
        _text.Use(view, this);
        _follower.Attach(view);
    }

    /// <summary>Reads the document again: diagnostics grow as pages are read, and an edit can change the facts.</summary>
    public void Refresh()
    {
        Refresh(_follower?.View?.CurrentSession?.Document);
    }

    // The view's document, or (a unit test without a platform) any document: the tab shown again keeps the views it built before.
    internal void Refresh(PdfDocument? document)
    {
        _tree = document is not null ? new TagTree(document) : null;
        _document = document;
        ShowTab(_tab);
    }

    internal void SelectTab(int tab) => ShowTab(tab);

    private void ShowTab(int tab)
    {
        _tab = tab;
        PanelKit.Select(_tabs, _tabs[tab], _text.Theme);
        PdfDocument? document = _document;
        if (document is null)
        {
            _body.Content = PanelKit.Hint(_text.Get("sidebar.noDocument"));
            return;
        }

        switch (tab)
        {
            case 0:
                IReadOnlyList<DocumentFact> facts = DocumentFacts.Read(document, FileName, out bool incomplete, _text);
                var stack = new VerticalStackLayout { Spacing = 8, Children = { PanelKit.Facts(facts, "info-facts", _text.Theme) } };
                if (incomplete)
                {
                    stack.Children.Add(PanelKit.Hint(_text.Get("info.incomplete")));
                }

                _body.Content = new ScrollView { Content = stack };
                break;
            case 1:
                IReadOnlyList<Diagnostic> diagnostics = document.Diagnostics;
                _diagnostics.ItemsSource = diagnostics.Take(MaxDiagnostics).Select(d => DiagnosticItem.From(d, _text)).ToList();
                _diagnosticCount.Text = diagnostics.Count == 0
                    ? _text.Get("info.diagnostics.none")
                    : _text.Get("info.diagnostics.count", diagnostics.Count);
                _body.Content = _diagnosticsTab;
                break;
            default:
                ShowTags();
                break;
        }
    }

    private void ShowTags()
    {
        if (_tree is null || _tree.IsEmpty)
        {
            _body.Content = PanelKit.Hint(_text.Get("info.tags.none"), "info-tag-count");
            return;
        }

        _tags.SelectedItem = null;
        _tags.ItemsSource = _tree.Rows().Select(row => new TagItem(row)).ToList();
        _body.Content = _tagsTab;
    }

    private static Grid Tab(Label hint, CollectionView list)
    {
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, RowSpacing = 4 };
        grid.Add(hint);
        grid.Add(list, 0, 1);
        return grid;
    }

    /// <summary>One listed diagnostic.</summary>
    internal sealed record DiagnosticItem(string Code, string Detail, string Message)
    {
        public static DiagnosticItem From(Diagnostic diagnostic, PanelText text) => new(
            diagnostic.Code,
            diagnostic.Offset is long offset ? text.Get("info.diagnostic.atByte", diagnostic.Severity.ToString(), offset) : diagnostic.Severity.ToString(),
            diagnostic.Message);
    }

    /// <summary>One visible tag row.</summary>
    internal sealed record TagItem(TagRow Row)
    {
        public string Text => (Row.HasChildren ? (Row.IsExpanded ? "▾ " : "▸ ") : "   ") + Row.Text;

        public Thickness Indent => new(Row.Depth * 14, 0, 0, 0);
    }
}
