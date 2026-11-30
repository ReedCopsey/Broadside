using Broadside.Annotations;
using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <summary>
/// Annotation editing for a <see cref="PdfView"/>: show or hide annotations and form fields, let presses move markup annotations, add a
/// note, box, typed text or stamp to the page in view, highlight the selected text, and list (reveal, remove) every annotation of the
/// document, page by page, with its author and replies (the core's <see cref="AnnotationList"/>). The list shows comment threads
/// (#666): the thread of the annotation selected in the view opens under it with its replies, a reply box and the review states
/// (the core's <see cref="CommentThread"/> and <see cref="CommentEditing"/>). Every change goes through the view's <see cref="PdfView.Annotations"/> layer: appearances are generated and only the
/// overlay tiles an edit touches are drawn again.
/// </summary>
/// <remarks>ISO 32000-2 §12.5 (annotations), §12.5.6.2 and §12.5.6.3 (replies and review states), §12.5.6.4 (text), §12.5.6.6 (free text), §12.5.6.8 (square), §12.5.6.10 (highlight), §12.5.6.12 (stamp).</remarks>
public sealed class PdfAnnotationsPanel : ContentView
{
    /// <summary>The <see cref="Viewer"/> property.</summary>
    public static readonly BindableProperty ViewerProperty =
        BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfAnnotationsPanel), null, propertyChanged: (b, _, n) => ((PdfAnnotationsPanel)b).Attach((PdfView?)n));

    private readonly ViewerFollower _follower;
    private readonly PanelText _text = new();
    private readonly Switch _show;
    private readonly Switch _move;
    private readonly Label _addHeading = PanelKit.Heading(ViewerStrings.Resolve(null, "annotationsPanel.addHeading", null));
    private readonly Button _highlight;
    private readonly Label _count = PanelKit.Hint(string.Empty, "annotation-count");
    private readonly VerticalStackLayout _list = new() { Spacing = 2, AutomationId = "annotation-list" };
    private AnnotationList? _model;
    private AnnotationLayer? _layer;
    private AnnotationTarget? _selected;
    private string? _author;
    private int _generation;
    private int _added;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to the view it edits.</summary>
    public PdfAnnotationsPanel()
    {
        _follower = new ViewerFollower(OnDocumentChanged, () => _ = ReloadAsync());
        (View showRow, _show) = _text.Toggle("annotationsPanel.show", "annotations-show", true, value =>
        {
            if (_follower.View is { } view)
            {
                view.ShowAnnotations = value;
            }
        });
        (View moveRow, _move) = _text.Toggle("annotationsPanel.move", "annotations-move", false, value =>
        {
            if (_follower.View is { } view)
            {
                view.AllowAnnotationEditing = value;
            }
        });
        _highlight = _text.Button("annotationsPanel.highlight", "annotate-highlight", HighlightSelection);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    showRow,
                    moveRow,
                    _addHeading,
                    PanelKit.Wrap(
                        _text.Button("annotationsPanel.note", "annotate-note", () => Add(AnnotationTool.Note)),
                        _text.Button("annotationsPanel.box", "annotate-box", () => Add(AnnotationTool.Box)),
                        _text.Button("annotationsPanel.text", "annotate-text", () => Add(AnnotationTool.Text)),
                        _text.Button("annotationsPanel.stamp", "annotate-stamp", () => Add(AnnotationTool.Stamp)),
                        _highlight),
                    _text.Hint("annotationsPanel.hint"),
                    _text.Heading("annotationsPanel.inDocument"),
                    _count,
                    _list,
                },
            },
        };
    }

    /// <summary>Raised after the panel added or removed an annotation (the document now differs from its file).</summary>
    public event EventHandler? Edited;

    /// <summary>Gets or sets the view whose annotations this panel edits.</summary>
    public PdfView? Viewer
    {
        get => (PdfView?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>
    /// Gets or sets the user's name, written as the author (<c>T</c>) of the replies and review states they add; <see langword="null"/>
    /// (the default) writes none. The viewer never guesses it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172.</remarks>
    public string? CommentAuthor
    {
        get => _author;
        set
        {
            _author = value;
            Render();
        }
    }

    /// <summary>Gets the number of comment threads listed: the annotations that are no reply, review state or group member of another.</summary>
    public int ThreadCount { get; private set; }

    /// <summary>Gets the thread open under its annotation (the one selected in the view), or <see langword="null"/>.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.2 and §12.5.6.3.</remarks>
    public CommentThread? OpenThread { get; private set; }

    /// <summary>Reads the annotations of the page in view again (after edits made elsewhere).</summary>
    /// <param name="cancellationToken">Stops waiting for the list; the panel still shows it when it is read.</param>
    /// <returns>A task that completes when the list shows them.</returns>
    public Task RefreshAsync(CancellationToken cancellationToken = default) => ReloadAsync().WaitAsync(cancellationToken);

    private void Attach(PdfView? view)
    {
        _text.Use(view, this);
        _follower.Attach(view);
    }

    private void OnDocumentChanged()
    {
        if (_follower.View is { } view)
        {
            _show.IsToggled = view.ShowAnnotations;
            _move.IsToggled = view.AllowAnnotationEditing;
        }

        _ = ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        int generation = ++_generation;
        int page = _follower.CurrentPage;
        _addHeading.Text = _text.Get("annotationsPanel.addToPage", page + 1);
        _highlight.IsEnabled = true;
        if (_follower.View?.Annotations is not { } layer)
        {
            Follow(null);
            _list.Children.Clear();
            _count.Text = _text.Get("sidebar.noDocument");
            return;
        }

        if (!ReferenceEquals(_model?.Layer, layer))
        {
            Follow(new AnnotationList(layer));
            _list.Children.Clear();
            _count.Text = _text.Get("sidebar.reading");
            try
            {
                await _model!.RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
#pragma warning disable CA1031 // shown in the panel
            catch (Exception exception)
#pragma warning restore CA1031
            {
                _count.Text = _text.Get("sidebar.annotations.error", exception.Message);
                return;
            }
        }

        if (generation == _generation)
        {
            Render();
        }
    }

    private void Follow(AnnotationList? model)
    {
        _model?.Changed -= OnModelChanged;
        _layer?.Changed -= OnLayerChanged;
        _model = model;
        _layer = model?.Layer;
        _model?.Changed += OnModelChanged;
        _layer?.Changed += OnLayerChanged;
    }

    private void OnModelChanged(object? sender, EventArgs e) => Render();

    // The layer raises Changed for selection too: open the newly selected annotation's thread.
    private void OnLayerChanged(object? sender, EventArgs e)
    {
        if (_layer is { } layer && layer.Selected != _selected)
        {
            Render();
        }
    }

    // Every page's comment threads, grouped by page, in focus order (the core's AnnotationList); the selected one's thread open.
    private void Render()
    {
        _list.Children.Clear();
        ThreadCount = 0;
        OpenThread = null;
        if (_model is not { } model)
        {
            return;
        }

        AnnotationLayer layer = model.Layer;
        _selected = layer.Selected;
        AnnotationTarget? open = _selected is { } selected ? CommentThread.FindRoot(layer, selected) : null;
        IReadOnlyList<AnnotationListItem> items = model.Items;
        _count.Text = items.Count == 0
            ? (model.IsComplete ? _text.Get("sidebar.annotations.empty") : _text.Get("sidebar.reading"))
            : _text.Get(model.IsComplete ? "annotationsPanel.count" : "annotationsPanel.countPartial", items.Count);
        int page = -1;
        foreach (AnnotationListItem item in items)
        {
            if (!CommentThread.IsRoot(layer.GetAnnotation(item.Target)))
            {
                continue; // shown inside its thread
            }

            if (item.Target.PageIndex != page)
            {
                page = item.Target.PageIndex;
                _list.Children.Add(PanelKit.Hint(_text.Get("sidebar.pageHeading", page + 1)));
            }

            ThreadCount++;
            CommentThread thread = CommentThread.Read(layer, item.Target, _author);
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 6 };
            var show = new Button
            {
                Text = CommentText.Describe(_text, item, thread),
                LineBreakMode = LineBreakMode.TailTruncation,
                HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.Fill,
                AutomationId = "annotation-item",
                FontAttributes = item.Target == open ? FontAttributes.Bold : FontAttributes.None,
            };
            show.Clicked += (_, _) => model.Reveal(item, _follower.View);
            row.Add(show);
            if (item.IsRemovable)
            {
                Button remove = PanelKit.Button("×", "annotation-remove", () => Remove(item), _text.Get("annotationsPanel.remove.name", item.Kind));
                row.Add(remove, 1, 0);
            }

            _list.Children.Add(row);
            if (item.Target == open)
            {
                OpenThread = thread;
                AddThread(new CommentEditing(layer, _author), thread);
            }
        }
    }

    // The open thread: its replies (the user's own with Delete), the review states and a reply box.
    private void AddThread(CommentEditing editing, CommentThread thread)
    {
        var replies = new VerticalStackLayout { Spacing = 2, Margin = new Thickness(16, 0, 0, 4), AutomationId = "comment-thread" };
        foreach (CommentItem reply in thread.Items.Skip(1))
        {
            replies.Children.Add(new Label { Text = CommentText.Describe(_text, reply), AutomationId = "comment-reply", LineBreakMode = LineBreakMode.WordWrap });
            if (reply.IsMine)
            {
                replies.Children.Add(PanelKit.Button(CommentText.DeleteButton(_text), "comment-delete", () => Edit(editing.Delete(reply)), CommentText.DeleteName(_text, reply)));
            }
        }

        replies.Children.Add(PanelKit.Hint(CommentText.ReviewHeading(_text)));
        var states = new List<Button>();
        foreach (string state in CommentText.ReviewRows.SelectMany(row => row))
        {
            Button button = PanelKit.Button(CommentText.StateName(_text, state), "comment-state-" + state.ToLowerInvariant(), () => Edit(editing.SetReviewState(thread.Root, state) is not null), CommentText.StateActionName(_text, state));
            states.Add(button);
        }

        PanelKit.Select(states, states.FirstOrDefault(button => button.AutomationId == "comment-state-" + thread.ReviewState?.ToLowerInvariant()));
        replies.Children.Add(PanelKit.Wrap([.. states]));
        var box = new Entry { Placeholder = CommentText.ReplyPlaceholder(_text), AutomationId = "comment-reply-box", ReturnType = ReturnType.Send };
        void Send()
        {
            if (!string.IsNullOrWhiteSpace(box.Text))
            {
                Edit(editing.Reply(thread.Root, box.Text) is not null);
            }
        }

        box.Completed += (_, _) => Send();
        var send = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 6 };
        send.Add(box);
        send.Add(PanelKit.Button(CommentText.ReplyButton(_text), "comment-reply-box-go", Send), 1, 0);
        replies.Children.Add(send);
        _list.Children.Add(replies);
    }

    private void Edit(bool changed)
    {
        if (changed)
        {
            Changed();
        }
    }

    private void Add(AnnotationTool tool)
    {
        if (_follower.View is not { Annotations: { } layer } view)
        {
            return;
        }

        int page = _follower.CurrentPage;
        if (AnnotationEditing.Add(layer, page, tool, _added++) is { } target)
        {
            view.Reveal(page, layer.GetRectangle(target));
            Changed();
        }
    }

    private void HighlightSelection()
    {
        if (_follower.View is { Annotations: { } layer, Selection: { } selection } && AnnotationEditing.HighlightSelection(layer, selection) is not null)
        {
            Changed();
        }
    }

    private void Remove(AnnotationListItem item)
    {
        if (_follower.View?.Annotations is { } layer && layer.Remove(item.Target))
        {
            Changed();
        }
    }

    // The list follows the layer's edits itself (AnnotationList.Changed).
    private void Changed() => Edited?.Invoke(this, EventArgs.Empty);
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

    public static string ReplyPlaceholder(PanelText strings) => Text(strings, "comments.reply.placeholder");

    public static string ReplyButton(PanelText strings) => Text(strings, "comments.reply");

    public static string DeleteButton(PanelText strings) => Text(strings, "common.delete");

    public static string ReviewHeading(PanelText strings) => Text(strings, "comments.review");

    /// <summary>A state as the user reads it (#665 keys <c>comments.state.*</c>): the specification's names, with Cancelled spelled Canceled.</summary>
    public static string StateName(PanelText strings, string state) =>
        Text(strings, "comments.state." + state.ToLowerInvariant()) is var text && text.StartsWith("comments.state.", StringComparison.Ordinal) ? state : text;

    public static string StateActionName(PanelText strings, string state) => Text(strings, "comments.state.set.name", StateName(strings, state));

    public static string DeleteName(PanelText strings, CommentItem reply) =>
        reply.Text is { Length: > 0 } text ? Text(strings, "comments.reply.delete.withText.name", text) : Text(strings, "comments.reply.delete.name");

    /// <summary>A thread's root: author, kind and text, reply count and review state.</summary>
    public static string Describe(PanelText strings, AnnotationListItem item, CommentThread thread)
    {
        string text = string.IsNullOrEmpty(item.Text) ? item.Kind : Text(strings, "sidebar.annotation.withText", item.Kind, item.Text);
        if (item.Author is { } author)
        {
            text = Text(strings, "sidebar.annotation.withAuthor", author, text);
        }

        int replies = thread.Items.Count - 1;
        if (replies > 0)
        {
            text += " " + Text(strings, replies == 1 ? "sidebar.annotation.replies.one" : "sidebar.annotation.replies.other", replies);
        }

        if (thread.ReviewState is { } state)
        {
            text += " " + Text(strings, "comments.thread.state", StateName(strings, state));
        }

        return text;
    }

    /// <summary>A reply: its author and text.</summary>
    public static string Describe(PanelText strings, CommentItem reply) =>
        reply.Author is { } author ? Text(strings, "comments.reply.withAuthor", author, reply.Text ?? string.Empty) : reply.Text ?? string.Empty;

    private static string Text(PanelText strings, string key, params ReadOnlySpan<object?> arguments) => strings.Get(key, arguments);
}
