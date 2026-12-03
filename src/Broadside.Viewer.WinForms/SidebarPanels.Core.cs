// The side panels' logic over the core's ViewerSidebar (#636), written against SidebarKit so that every XAML shell shares it: the
// Avalonia, WPF, WinUI, Uno and Windows Forms copies differ only in this header (the element type and the namespace) and in SidebarKit.
using Broadside.Annotations;
using UiElement = System.Windows.Forms.Control;

namespace Broadside.Viewer.WinForms;

/// <summary>One panel's logic: binds to a viewer (its own <see cref="ViewerSidebar"/>) or to a sidebar's shared one, and lays it out.</summary>
internal abstract class SidebarPanelCore
{
    private ViewerSidebar? _owned;

    protected SidebarPanelCore()
    {
        List = new SidebarList();
    }

    public ViewerSidebar? Sidebar { get; private set; }

    public abstract SidebarPanels Panel { get; }

    public virtual UiElement Root => List.Root;

    protected SidebarList List { get; }

    /// <summary>Follows a viewer with a sidebar model of this panel's own (none for <see langword="null"/>).</summary>
    public void Bind(IDocumentViewer? viewer)
    {
        ViewerSidebar? old = _owned;
        _owned = viewer is null ? null : new ViewerSidebar(viewer, Panel);
        Use(_owned);
        old?.Dispose();
    }

    /// <summary>Lays out a model another control owns (the sidebar's shared one).</summary>
    public void Use(ViewerSidebar? sidebar)
    {
        if (Sidebar is not null)
        {
            Sidebar.Changed -= OnChanged;
            Unbound(Sidebar);
        }

        Sidebar = sidebar;
        if (sidebar is not null)
        {
            sidebar.Changed += OnChanged;
            Bound(sidebar);
        }

        Render();
    }

    protected virtual void Bound(ViewerSidebar sidebar)
    {
    }

    protected virtual void Unbound(ViewerSidebar sidebar)
    {
    }

    protected virtual bool Concerns(SidebarChangedEventArgs e) => e.Change == SidebarChange.Document || (e.Panels & Panel) != 0;

    protected abstract void Render();

    /// <summary>The status line for a panel whose model is missing: no document, being read, or why it could not be.</summary>
    // The view's text (#665): its table and culture, or the defaults while the panel is not bound.
    protected string Text(string key, params ReadOnlySpan<object?> arguments) =>
        Sidebar is { } sidebar ? sidebar.Viewer.GetText(key, arguments) : ViewerStrings.Resolve(null, key, null, arguments);

    // errorKey names the panel's "could not be read" text, which takes the error.
    protected bool Missing(object? model, string errorKey)
    {
        if (Sidebar is not { Session: not null } sidebar)
        {
            List.Add(SidebarKit.Text(Text("sidebar.noDocument"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return true;
        }

        if (model is null)
        {
            List.Add(SidebarKit.Text(sidebar.GetError(Panel) is { } error ? Text(errorKey, error) : Text("sidebar.reading"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return true;
        }

        return false;
    }

    private void OnChanged(object? sender, SidebarChangedEventArgs e)
    {
        if (Concerns(e))
        {
            Changed(e);
        }
    }

    protected virtual void Changed(SidebarChangedEventArgs e) => Render();
}

/// <summary>Page thumbnails with their labels; a click shows the page, the page in view is marked.</summary>
internal sealed class ThumbnailsCore : SidebarPanelCore
{
    private const int MaxPages = 500;
    private readonly List<SidebarThumbnailSlot> _slots = [];
    private CancellationTokenSource? _work;

    public override SidebarPanels Panel => SidebarPanels.Thumbnails;

    public int Count => _slots.Count;

    public int RenderedCount => _slots.Count(slot => slot.HasImage);

    protected override bool Concerns(SidebarChangedEventArgs e) => base.Concerns(e) || e.Change == SidebarChange.CurrentPage;

    protected override void Changed(SidebarChangedEventArgs e)
    {
        switch (e.Change)
        {
            case SidebarChange.Thumbnail when (uint)e.PageIndex < (uint)_slots.Count && Sidebar?.GetThumbnail(e.PageIndex) is { } thumbnail:
                _slots[e.PageIndex].SetImage(thumbnail);
                break;
            case SidebarChange.CurrentPage:
                MarkCurrent();
                break;
            default:
                Render();
                break;
        }
    }

    protected override void Unbound(ViewerSidebar sidebar) => Cancel();

    protected override void Render()
    {
        Cancel();
        List.Clear();
        _slots.Clear();
        if (Missing(Sidebar?.Session, "sidebar.thumbnails.error") || Sidebar is not { } sidebar)
        {
            return;
        }

        int count = Math.Min(sidebar.PageCount, MaxPages);
        for (int page = 0; page < count; page++)
        {
            int index = page;
            SidebarThumbnailSlot slot = SidebarKit.Thumbnail(sidebar.GetPageLabel(page), Text("sidebar.pageHeading", sidebar.GetPageLabel(page)), () => sidebar.GoToPage(index));
            if (sidebar.GetThumbnail(page) is { } thumbnail)
            {
                slot.SetImage(thumbnail);
            }

            _slots.Add(slot);
            List.Add(slot.Element);
        }

        MarkCurrent();
        var work = new CancellationTokenSource();
        _work = work;
        _ = sidebar.RenderThumbnailsAsync(0, count, work.Token);
    }

    private void MarkCurrent()
    {
        int current = Sidebar?.PageIndex ?? -1;
        for (int i = 0; i < _slots.Count; i++)
        {
            _slots[i].SetCurrent(i == current);
        }
    }

    private void Cancel()
    {
        if (_work is { } work)
        {
            _work = null;
            work.Cancel();
            work.Dispose();
        }
    }
}

/// <summary>The outline as a tree that expands and collapses; a click shows the entry's destination.</summary>
internal sealed class OutlineCore : SidebarPanelCore
{
    public override SidebarPanels Panel => SidebarPanels.Outline;

    public int VisibleCount { get; private set; }

    protected override bool Concerns(SidebarChangedEventArgs e) => base.Concerns(e) || e.Change == SidebarChange.CurrentPage;

    protected override void Render()
    {
        List.Clear();
        VisibleCount = 0;
        if (Missing(Sidebar?.Outline, "sidebar.outline.error") || Sidebar is not { Outline: { } outline } sidebar)
        {
            return;
        }

        if (outline.IsEmpty)
        {
            List.Add(SidebarKit.Text(Text("sidebar.outline.empty"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return;
        }

        OutlineEntry? current = sidebar.CurrentOutlineEntry;
        foreach (OutlineEntry entry in sidebar.GetVisibleOutline())
        {
            string chevron = entry.Children.Count == 0 ? "  " : sidebar.IsOpen(entry) ? "▾" : "▸";
            UiElement toggle = SidebarKit.Button(chevron, "outline-toggle", () => sidebar.Toggle(entry), Text(sidebar.IsOpen(entry) ? "sidebar.outline.collapse" : "sidebar.outline.expand", entry.Title), small: true);
            string page = entry.PageLabel is { } label ? "  " + Text("sidebar.outline.page", label) : string.Empty;
            UiElement title = SidebarKit.Button(entry.Title + page, "outline-entry", () => sidebar.GoTo(entry), selected: ReferenceEquals(entry, current));
            List.Add(SidebarKit.Row(entry.Level * 14, toggle, title));
            VisibleCount++;
        }
    }
}

/// <summary>A query box, the search's progress, and its matches by page with their context; a click shows a match.</summary>
internal sealed class SearchCore : SidebarPanelCore
{
    private const int MaxResults = 500;
    private readonly SidebarList _results = new();
    private readonly UiElement _root;
    private readonly SidebarQueryBox _query;
    private readonly UiElement _status;

    public SearchCore()
    {
        _query = SidebarKit.QueryBox("search-query", Text("sidebar.search.query"), text => Sidebar?.Search(text));
        _status = SidebarKit.Text(string.Empty, SidebarTextStyle.Hint, automationId: "search-status");
        _root = SidebarKit.Docked(SidebarKit.Stack(_query.Element, _status), _results.Root);
    }

    public override SidebarPanels Panel => SidebarPanels.Search;

    public override UiElement Root => _root;

    protected override void Bound(ViewerSidebar sidebar) => _query.Localize(Text("sidebar.search.query"), Text("sidebar.search.find"));

    public int ResultCount { get; private set; }

    public void Run(string query)
    {
        _query.Text = query;
        Sidebar?.Search(query);
    }

    protected override void Render()
    {
        _results.Clear();
        ResultCount = 0;
        if (Sidebar is not { SearchResults: { } results } sidebar)
        {
            SidebarKit.SetText(_status, Sidebar?.Session is null ? Text("sidebar.noDocument") : Text("sidebar.search.unavailable"));
            return;
        }

        DocumentSearch search = results.Search;
        SidebarKit.SetText(_status, search.Query.Length == 0
            ? string.Empty
            : results.Count > 0
                ? Text(search.IsSearchComplete ? "sidebar.search.position" : "sidebar.search.positionPartial", search.CurrentIndex + 1, results.Count)
                : search.IsSearchComplete ? Text("sidebar.search.noMatches") : Text("sidebar.search.progress", search.SearchedPageCount, sidebar.PageCount));
        if (sidebar.CanMarkSearchResults && search.IsSearchComplete)
        {
            // Mark all results (#653): one Redact annotation per match, one undoable step; nothing is removed until applied.
            _results.Add(SidebarKit.Button(Text("sidebar.search.markRedaction"), "search-mark-redaction", () => _ = sidebar.MarkSearchResultsForRedactionAsync()));
        }

        foreach (SearchResultGroup group in results.Pages)
        {
            if (ResultCount >= MaxResults)
            {
                break;
            }

            _results.Add(SidebarKit.Text(Text("sidebar.pageHeading", sidebar.GetPageLabel(group.PageIndex)), SidebarTextStyle.Heading));
            foreach (SearchResultItem item in group.Items)
            {
                if (ResultCount++ >= MaxResults)
                {
                    break;
                }

                _results.Add(SidebarKit.Button(item.Before + item.Text + item.After, "search-result", () => sidebar.Show(item), selected: item.MatchIndex == search.CurrentIndex));
            }
        }
    }
}

/// <summary>Embedded files and file attachment annotations; Open and Save hand the bytes to the app.</summary>
internal sealed class AttachmentsCore : SidebarPanelCore
{
    public override SidebarPanels Panel => SidebarPanels.Attachments;

    public int Count => Sidebar?.Attachments?.Items.Count ?? 0;

    /// <summary>What the standalone panel does with an attachment's bytes (raises its own event); the sidebar handles its shared model's.</summary>
    public Action<AttachmentOpeningEventArgs>? Opening { get; set; }

    protected override void Bound(ViewerSidebar sidebar) => sidebar.AttachmentOpening += OnOpening;

    protected override void Unbound(ViewerSidebar sidebar) => sidebar.AttachmentOpening -= OnOpening;

    private void OnOpening(object? sender, AttachmentOpeningEventArgs e) => Opening?.Invoke(e);

    protected override void Render()
    {
        List.Clear();
        if (Missing(Sidebar?.Attachments, "sidebar.attachments.error") || Sidebar is not { Attachments: { } attachments } sidebar)
        {
            return;
        }

        if (attachments.IsEmpty)
        {
            List.Add(SidebarKit.Text(Text("sidebar.attachments.empty"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return;
        }

        foreach (AttachmentItem item in attachments.Items)
        {
            List.Add(SidebarKit.Text(item.FileName, SidebarTextStyle.Heading, automationId: "attachment"));
            List.Add(SidebarKit.Text(SidebarText.Describe(item, sidebar.Viewer), SidebarTextStyle.Hint));
            var buttons = new List<UiElement>();
            if (item.IsEmbedded)
            {
                buttons.Add(SidebarKit.Button(Text("common.open"), "attachment-open", () => _ = sidebar.OpenAttachmentAsync(item, AttachmentAction.Open), Text("sidebar.attachments.open.name", item.FileName)));
                buttons.Add(SidebarKit.Button(Text("common.save"), "attachment-save", () => _ = sidebar.OpenAttachmentAsync(item, AttachmentAction.Save), Text("sidebar.attachments.save.name", item.FileName)));
            }

            if (item.PageIndex is not null)
            {
                buttons.Add(SidebarKit.Button(Text("common.show"), "attachment-show", () => sidebar.Reveal(item), Text("sidebar.attachments.show.name", item.FileName)));
            }

            List.Add(SidebarKit.Row(0, [.. buttons]));
        }

        if (!attachments.IsComplete)
        {
            List.Add(SidebarKit.Text(Text("sidebar.attachments.partial"), SidebarTextStyle.Hint));
        }
    }
}

/// <summary>The layer tree with a check box per layer; locked layers and labels cannot be switched. Reset returns to the file's states.</summary>
internal sealed class LayersCore : SidebarPanelCore
{
    public override SidebarPanels Panel => SidebarPanels.Layers;

    protected override void Render()
    {
        List.Clear();
        if (Missing(Sidebar?.Layers, "sidebar.layers.error") || Sidebar is not { Layers: { } layers } sidebar)
        {
            return;
        }

        if (layers.IsEmpty)
        {
            List.Add(SidebarKit.Text(Text("sidebar.layers.empty"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return;
        }

        foreach ((LayerItem item, int depth) in SidebarText.Flatten(layers.Roots))
        {
            List.Add(item.Group is null
                ? SidebarKit.Text(item.Title, SidebarTextStyle.Label, depth * 16)
                : SidebarKit.Check(item.IsLocked ? Text("sidebar.layers.locked", item.Title) : item.Title, "layer", item.IsVisible, !item.IsLocked, visible =>
                {
                    if (!sidebar.SetLayerVisible(item, visible))
                    {
                        Render(); // refused: show the state again
                    }
                }, depth * 16));
        }

        List.Add(SidebarKit.Button(Text("common.reset"), "layers-reset", sidebar.ResetLayers, Text("sidebar.layers.reset.name")));
    }
}

/// <summary>
/// Every annotation and comment by page as threads (#666): each thread's root with its author, text, reply count and review state; a
/// click selects it and shows it. The thread of the annotation selected in the view opens under it: its replies, a reply box and the
/// review states.
/// </summary>
internal sealed class AnnotationsCore : SidebarPanelCore
{
    private AnnotationLayer? _layer;
    private AnnotationTarget? _selected;
    private string? _author;

    public override SidebarPanels Panel => SidebarPanels.Annotations;

    public int Count => Sidebar?.Annotations?.Items.Count ?? 0;

    /// <summary>The number of threads listed: the annotations that are no reply, state or group member of another.</summary>
    public int ThreadCount { get; private set; }

    /// <summary>The open thread: the one of the annotation selected in the view.</summary>
    public CommentThread? Thread { get; private set; }

    /// <summary>The user's name, written as the author of their replies and states; <see langword="null"/> writes none.</summary>
    public string? Author
    {
        get => _author;
        set
        {
            _author = value;
            Render();
        }
    }

    /// <summary>Replies to the open thread, as its reply box does.</summary>
    public bool Reply(string text) =>
        !string.IsNullOrWhiteSpace(text) && Thread is { } thread && Editing() is { } editing && editing.Reply(thread.Root, text) is not null;

    /// <summary>Sets the user's review state of the open thread, as its state buttons do.</summary>
    public bool SetState(string state) => Thread is { } thread && Editing() is { } editing && editing.SetReviewState(thread.Root, state) is not null;

    protected override void Unbound(ViewerSidebar sidebar) => Watch(null);

    protected override void Render()
    {
        List.Clear();
        Thread = null;
        ThreadCount = 0;
        if (Sidebar is { Session: not null, Annotations: null })
        {
            Watch(null);
            List.Add(SidebarKit.Text(Text("sidebar.annotations.unavailable"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return;
        }

        if (Missing(Sidebar?.Annotations, "sidebar.annotations.error") || Sidebar is not { Annotations: { } annotations } sidebar)
        {
            Watch(null);
            return;
        }

        AnnotationLayer layer = annotations.Layer;
        Watch(layer);
        _selected = layer.Selected;
        if (annotations.Items.Count == 0)
        {
            List.Add(SidebarKit.Text(annotations.IsComplete ? Text("sidebar.annotations.empty") : Text("sidebar.reading"), SidebarTextStyle.Hint, automationId: "sidebar-status"));
            return;
        }

        AnnotationTarget? open = _selected is { } selected ? CommentThread.FindRoot(layer, selected) : null;
        int page = -1;
        foreach (AnnotationListItem item in annotations.Items)
        {
            if (!CommentThread.IsRoot(layer.GetAnnotation(item.Target)))
            {
                continue; // shown inside its thread
            }

            if (item.Target.PageIndex != page)
            {
                page = item.Target.PageIndex;
                List.Add(SidebarKit.Text(Text("sidebar.pageHeading", sidebar.GetPageLabel(page)), SidebarTextStyle.Heading));
            }

            ThreadCount++;
            CommentThread thread = CommentThread.Read(layer, item.Target, _author);
            bool isOpen = item.Target == open;
            List.Add(SidebarKit.Button(CommentText.Describe(sidebar.Viewer, item, thread), "annotation-item", () => sidebar.Reveal(item), selected: isOpen));
            if (isOpen)
            {
                Thread = thread;
                AddThread(sidebar.Viewer, new CommentEditing(layer, _author), thread);
            }
        }
    }

    private void AddThread(IDocumentViewer viewer, CommentEditing editing, CommentThread thread)
    {
        foreach (CommentItem reply in thread.Items.Skip(1))
        {
            List.Add(SidebarKit.Text(CommentText.Describe(viewer, reply), indent: 16, automationId: "comment-reply"));
            if (reply.IsMine)
            {
                List.Add(SidebarKit.Row(16, SidebarKit.Button(CommentText.DeleteButton(viewer), "comment-delete", () => editing.Delete(reply), CommentText.DeleteName(viewer, reply), small: true)));
            }
        }

        List.Add(SidebarKit.Text(CommentText.ReviewHeading(viewer), SidebarTextStyle.Label, 16));
        foreach (string[] row in CommentText.ReviewRows)
        {
            List.Add(SidebarKit.Row(16, [.. row.Select(state => SidebarKit.Button(
                CommentText.StateName(viewer, state), "comment-state-" + state.ToLowerInvariant(), () => SetState(state), CommentText.StateActionName(viewer, state), selected: thread.ReviewState == state, small: true))]));
        }

        List.Add(SidebarKit.QueryBox("comment-reply-box", CommentText.ReplyPlaceholder(viewer), text => Reply(text), CommentText.ReplyButton(viewer)).Element);
    }

    private CommentEditing? Editing() => Sidebar?.Annotations?.Layer is { } layer ? new CommentEditing(layer, _author) : null;

    // The layer raises Changed for selection too: open the newly selected annotation's thread.
    private void Watch(AnnotationLayer? layer)
    {
        if (ReferenceEquals(layer, _layer))
        {
            return;
        }

        _layer?.Changed -= OnLayerChanged;
        _layer = layer;
        _layer?.Changed += OnLayerChanged;
    }

    private void OnLayerChanged(object? sender, EventArgs e)
    {
        if (_layer is { } layer && layer.Selected != _selected)
        {
            Render();
        }
    }
}

/// <summary>The six panels behind a row of tabs, sharing one <see cref="ViewerSidebar"/>.</summary>
internal sealed class SidebarCore
{
    // The tab names are keys (sidebar.tab.<id>), looked up when the sidebar binds to a view (#665).
    private static readonly (SidebarPanels Panel, string Id)[] Tabs =
    [
        (SidebarPanels.Thumbnails, "thumbnails"),
        (SidebarPanels.Outline, "outline"),
        (SidebarPanels.Search, "search"),
        (SidebarPanels.Attachments, "attachments"),
        (SidebarPanels.Layers, "layers"),
        (SidebarPanels.Annotations, "annotations"),
    ];

    private readonly SidebarTabs _tabs;
    private ViewerSidebar? _sidebar;

    public SidebarCore(Action<AttachmentOpeningEventArgs> opening)
    {
        Opening = opening;
        Panels = [new ThumbnailsCore(), new OutlineCore(), new SearchCore(), new AttachmentsCore(), new LayersCore(), new AnnotationsCore()];
        _tabs = SidebarKit.Tabs([.. Tabs.Select((tab, i) => (ViewerStrings.Resolve(null, "sidebar.tab." + tab.Id, null), "sidebar-tab-" + tab.Id, Panels[i].Root))]);
    }

    public UiElement Root => _tabs.Element;

    public SidebarPanelCore[] Panels { get; }

    public ViewerSidebar? Sidebar => _sidebar;

    public AnnotationsCore Annotations => (AnnotationsCore)Panels[^1];

    public SidebarPanels Selected
    {
        get => Tabs[_tabs.Selected].Panel;
        set
        {
            int index = Array.FindIndex(Tabs, tab => tab.Panel == value);
            if (index >= 0)
            {
                _tabs.Selected = index;
            }
        }
    }

    private Action<AttachmentOpeningEventArgs> Opening { get; }

    public void Bind(IDocumentViewer? viewer)
    {
        ViewerSidebar? old = _sidebar;
        old?.AttachmentOpening -= OnOpening;
        _sidebar = viewer is null ? null : new ViewerSidebar(viewer);
        _sidebar?.AttachmentOpening += OnOpening;
        if (viewer is not null)
        {
            _tabs.SetNames([.. Tabs.Select(tab => viewer.GetText("sidebar.tab." + tab.Id))]);
            SidebarKit.SetRightToLeft(_tabs.Element, viewer.IsRightToLeft());
        }

        foreach (SidebarPanelCore panel in Panels)
        {
            panel.Use(_sidebar);
        }

        old?.Dispose();
    }

    private void OnOpening(object? sender, AttachmentOpeningEventArgs e) => Opening(e);
}

/// <summary>The panels' texts.</summary>
internal static class SidebarText
{
    public static string Describe(AttachmentItem item, IDocumentViewer viewer)
    {
        var parts = new List<string>();
        if (item.Description is { Length: > 0 } description)
        {
            parts.Add(description);
        }

        if (item.MediaType is { } type)
        {
            parts.Add(type);
        }

        if (item.Size is long size)
        {
            parts.Add(size < 1024 ? viewer.GetText("sidebar.attachment.bytes", size) : viewer.GetText("sidebar.attachment.kilobytes", size / 1024.0));
        }

        if (item.PageIndex is int page)
        {
            parts.Add(viewer.GetText("sidebar.attachment.onPage", page + 1));
        }

        parts.Add(viewer.GetText(!item.IsEmbedded ? "sidebar.attachment.notEmbedded" : item.CheckSum switch
        {
            PdfCheckSumStatus.Matches => "sidebar.attachment.checksumVerified",
            PdfCheckSumStatus.DoesNotMatch => "sidebar.attachment.checksumMismatch",
            _ => "sidebar.attachment.noChecksum",
        }));
        return string.Join(" · ", parts);
    }

    public static string Describe(AnnotationListItem item, IDocumentViewer viewer)
    {
        string text = string.IsNullOrEmpty(item.Text) ? item.Kind : viewer.GetText("sidebar.annotation.withText", item.Kind, item.Text);
        if (item.Author is { } author)
        {
            text = viewer.GetText("sidebar.annotation.withAuthor", author, text);
        }

        if (item.ReplyCount > 0)
        {
            text += " " + viewer.GetText(item.ReplyCount == 1 ? "sidebar.annotation.replies.one" : "sidebar.annotation.replies.other", item.ReplyCount);
        }

        return text;
    }

    public static IEnumerable<(LayerItem Item, int Depth)> Flatten(IReadOnlyList<LayerItem> items, int depth = 0)
    {
        foreach (LayerItem item in items)
        {
            yield return (item, depth);
            foreach ((LayerItem, int) child in Flatten(item.Children, depth + 1))
            {
                yield return child;
            }
        }
    }
}

/// <summary>How a panel's text reads.</summary>
internal enum SidebarTextStyle
{
    Normal,
    Heading,
    Hint,
    Label,
}

/// <summary>The comment threads' texts (#666), in one place for localization.</summary>
internal static class CommentText
{
    /// <summary>The review states the panel offers (ISO 32000-2 §12.5.6.3, Table 174), in two rows.</summary>
    public static readonly string[][] ReviewRows =
    [
        [PdfAnnotationStates.Accepted, PdfAnnotationStates.Rejected, PdfAnnotationStates.Completed],
        [PdfAnnotationStates.Cancelled, PdfAnnotationStates.None],
    ];

    public static string ReplyPlaceholder(IDocumentViewer? viewer) => Text(viewer, "comments.reply.placeholder");

    public static string ReplyButton(IDocumentViewer? viewer) => Text(viewer, "comments.reply");

    public static string DeleteButton(IDocumentViewer? viewer) => Text(viewer, "common.delete");

    public static string ReviewHeading(IDocumentViewer? viewer) => Text(viewer, "comments.review");

    /// <summary>A state as the user reads it (#665 keys <c>comments.state.*</c>): the specification's names, with Cancelled spelled Canceled.</summary>
    public static string StateName(IDocumentViewer? viewer, string state) =>
        Text(viewer, "comments.state." + state.ToLowerInvariant()) is var text && text.StartsWith("comments.state.", StringComparison.Ordinal) ? state : text;

    public static string StateActionName(IDocumentViewer? viewer, string state) => Text(viewer, "comments.state.set.name", StateName(viewer, state));

    public static string DeleteName(IDocumentViewer? viewer, CommentItem reply) =>
        reply.Text is { Length: > 0 } text ? Text(viewer, "comments.reply.delete.withText.name", text) : Text(viewer, "comments.reply.delete.name");

    /// <summary>A thread's root: author, kind and text, reply count and review state.</summary>
    public static string Describe(IDocumentViewer? viewer, AnnotationListItem item, CommentThread thread)
    {
        string text = string.IsNullOrEmpty(item.Text) ? item.Kind : Text(viewer, "sidebar.annotation.withText", item.Kind, item.Text);
        if (item.Author is { } author)
        {
            text = Text(viewer, "sidebar.annotation.withAuthor", author, text);
        }

        int replies = thread.Items.Count - 1;
        if (replies > 0)
        {
            text += " " + Text(viewer, replies == 1 ? "sidebar.annotation.replies.one" : "sidebar.annotation.replies.other", replies);
        }

        if (thread.ReviewState is { } state)
        {
            text += " " + Text(viewer, "comments.thread.state", StateName(viewer, state));
        }

        return text;
    }

    /// <summary>A reply: its author and text.</summary>
    public static string Describe(IDocumentViewer? viewer, CommentItem reply) =>
        reply.Author is { } author ? Text(viewer, "comments.reply.withAuthor", author, reply.Text ?? string.Empty) : reply.Text ?? string.Empty;

    private static string Text(IDocumentViewer? viewer, string key, params ReadOnlySpan<object?> arguments) =>
        viewer is not null ? viewer.GetText(key, arguments) : ViewerStrings.Resolve(null, key, null, arguments);
}
