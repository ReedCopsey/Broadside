using System.Globalization;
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
        BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfAnnotationsPanel), null, propertyChanged: (b, _, n) => ((PdfAnnotationsPanel)b)._follower.Attach((PdfView?)n));

    private readonly ViewerFollower _follower;
    private readonly Switch _show;
    private readonly Switch _move;
    private readonly Label _addHeading = PanelKit.Heading("Add to the page in view");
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
        (View showRow, _show) = PanelKit.Toggle("Show annotations and form fields", "annotations-show", true, value =>
        {
            if (_follower.View is { } view)
            {
                view.ShowAnnotations = value;
            }
        });
        (View moveRow, _move) = PanelKit.Toggle("Drag to move annotations", "annotations-move", false, value =>
        {
            if (_follower.View is { } view)
            {
                view.AllowAnnotationEditing = value;
            }
        });
        _highlight = PanelKit.Button("Highlight selection", "annotate-highlight", HighlightSelection);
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
                        PanelKit.Button("Note", "annotate-note", () => Add(AnnotationTool.Note)),
                        PanelKit.Button("Box", "annotate-box", () => Add(AnnotationTool.Box)),
                        PanelKit.Button("Text", "annotate-text", () => Add(AnnotationTool.Text)),
                        PanelKit.Button("Stamp", "annotate-stamp", () => Add(AnnotationTool.Stamp)),
                        _highlight),
                    PanelKit.Hint("Added through the viewer's annotation layer: the appearance is generated and only the tiles it touches redraw."),
                    PanelKit.Heading("In the document"),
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
        _addHeading.Text = string.Create(CultureInfo.InvariantCulture, $"Add to page {page + 1}");
        _highlight.IsEnabled = true;
        if (_follower.View?.Annotations is not { } layer)
        {
            Follow(null);
            _list.Children.Clear();
            _count.Text = "No document.";
            return;
        }

        if (!ReferenceEquals(_model?.Layer, layer))
        {
            Follow(new AnnotationList(layer));
            _list.Children.Clear();
            _count.Text = "Reading…";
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
                _count.Text = "The annotations could not be read: " + exception.Message;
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
            ? (model.IsComplete ? "No annotations." : "Reading…")
            : string.Create(CultureInfo.InvariantCulture, $"{items.Count} in the document{(model.IsComplete ? string.Empty : " so far")}");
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
                _list.Children.Add(PanelKit.Hint(string.Create(CultureInfo.InvariantCulture, $"Page {page + 1}")));
            }

            ThreadCount++;
            CommentThread thread = CommentThread.Read(layer, item.Target, _author);
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 6 };
            var show = new Button
            {
                Text = CommentText.Describe(item, thread),
                LineBreakMode = LineBreakMode.TailTruncation,
                HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.Fill,
                AutomationId = "annotation-item",
                FontAttributes = item.Target == open ? FontAttributes.Bold : FontAttributes.None,
            };
            show.Clicked += (_, _) => model.Reveal(item, _follower.View);
            row.Add(show);
            if (item.IsRemovable)
            {
                Button remove = PanelKit.Button("×", "annotation-remove", () => Remove(item), "Remove " + item.Kind);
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
            replies.Children.Add(new Label { Text = CommentText.Describe(reply), AutomationId = "comment-reply", LineBreakMode = LineBreakMode.WordWrap });
            if (reply.IsMine)
            {
                replies.Children.Add(PanelKit.Button(CommentText.DeleteButton, "comment-delete", () => Edit(editing.Delete(reply)), CommentText.DeleteName(reply)));
            }
        }

        replies.Children.Add(PanelKit.Hint(CommentText.ReviewHeading));
        var states = new List<Button>();
        foreach (string state in CommentText.ReviewRows.SelectMany(row => row))
        {
            Button button = PanelKit.Button(CommentText.StateName(state), "comment-state-" + state.ToLowerInvariant(), () => Edit(editing.SetReviewState(thread.Root, state) is not null), CommentText.StateActionName(state));
            states.Add(button);
        }

        PanelKit.Select(states, states.FirstOrDefault(button => button.AutomationId == "comment-state-" + thread.ReviewState?.ToLowerInvariant()));
        replies.Children.Add(PanelKit.Wrap([.. states]));
        var box = new Entry { Placeholder = CommentText.ReplyPlaceholder, AutomationId = "comment-reply-box", ReturnType = ReturnType.Send };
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
        send.Add(PanelKit.Button(CommentText.ReplyButton, "comment-reply-box-go", Send), 1, 0);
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
    public const string ReplyPlaceholder = "Reply";
    public const string ReplyButton = "Reply";
    public const string DeleteButton = "Delete";
    public const string ReviewHeading = "Review status";

    /// <summary>The review states the panel offers (ISO 32000-2 §12.5.6.3, Table 174), in two rows.</summary>
    public static readonly string[][] ReviewRows =
    [
        [PdfAnnotationStates.Accepted, PdfAnnotationStates.Rejected, PdfAnnotationStates.Completed],
        [PdfAnnotationStates.Cancelled, PdfAnnotationStates.None],
    ];

    /// <summary>A state as the user reads it: the specification's names, with Cancelled spelled Canceled.</summary>
    public static string StateName(string state) => state == PdfAnnotationStates.Cancelled ? "Canceled" : state;

    public static string StateActionName(string state) => "Set review status to " + StateName(state);

    public static string DeleteName(CommentItem reply) => "Delete reply" + (reply.Text is { Length: > 0 } text ? ": " + text : string.Empty);

    /// <summary>A thread's root: author, kind and text, reply count and review state.</summary>
    public static string Describe(AnnotationListItem item, CommentThread thread)
    {
        string text = string.IsNullOrEmpty(item.Text) ? item.Kind : item.Kind + ": " + item.Text;
        if (item.Author is { } author)
        {
            text = author + " · " + text;
        }

        int replies = thread.Items.Count - 1;
        if (replies > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" ({replies} repl{(replies == 1 ? "y" : "ies")})");
        }

        if (thread.ReviewState is { } state)
        {
            text += " [" + StateName(state) + "]";
        }

        return text;
    }

    /// <summary>A reply: its author and text.</summary>
    public static string Describe(CommentItem reply) => (reply.Author is { } author ? author + ": " : string.Empty) + (reply.Text ?? string.Empty);
}
