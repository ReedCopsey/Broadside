using System.Globalization;
using System.Runtime.Versioning;
using Broadside.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// A page organizer for a <see cref="PdfViewer"/>'s document: its pages as a grid of thumbnails to reorder, rotate, insert and delete,
/// through the viewer core's <see cref="PageOrganizer"/> (<see cref="Organizer"/>). A click selects a thumbnail (Ctrl or Cmd adds it to
/// the selection or takes it out, Shift selects the range up to it); dragging a thumbnail moves the selected pages to the gap it is
/// dropped on; the ⟳ button shown over a hovered or selected thumbnail rotates that page clockwise; the "+" before each thumbnail (and
/// after the last) inserts a blank page there. Keys while the grid has focus: arrows move the selection (Shift extends it), Ctrl or Cmd
/// with an arrow moves the selected pages, Delete and Backspace delete them, Home and End select the first and last page. The command
/// row rotates and deletes the selection and inserts a blank page or another file's pages after it (<see cref="OpenRequested"/>).
/// Each thumbnail shows its page label (ISO 32000-2 §12.4.2); dragging near the grid's top or bottom edge scrolls it; a change the
/// organizer warns of (<see cref="PageOrganizer.Warning"/>: it invalidates the document's signatures, or deletes pages of a tagged
/// document) shows its message above the grid until it is dismissed.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.7.3 (the page tree: pages move, are removed and inserted in it) and §7.7.3.3, Table 31 (<c>Rotate</c>). Every change
/// is one undoable step in the viewer's edit history (<see cref="PdfViewer.Annotations"/>), so Ctrl+Z on the viewer undoes it, and the
/// viewer lays its pages out again, keeping the page in view. Thumbnails come from the viewer core's <see cref="PageThumbnails"/>, after
/// the viewer's own tiles; after a change only the pages that are new or look different are drawn again. Issue #654.
/// </para>
/// <para>
/// Markup: <c>.bs-organizer</c> holds a <c>role="toolbar"</c> command row (each button carries <c>data-command</c>) and a
/// <c>role="listbox"</c> grid of cells (<c>data-page</c>), each an insert button, the page (<c>role="option"</c>, named "Page" and its
/// label, <c>aria-selected</c>) and its rotate button; a warning shows in a <c>role="status"</c> <c>.bs-organizer-warning</c> between them. The layout rules have no specificity (<c>:where</c>), so <see cref="Class"/> wins.
/// Runs in the browser only (it imports a small JavaScript module from <c>_content/Broadside.Viewer.Blazor</c>).
/// </para>
/// </remarks>
[SupportedOSPlatform("browser")]
public sealed class PdfPageOrganizer : ComponentBase, IDisposable
{
    private const int MaxRendered = 500;
    private const int ThumbnailPixels = 220;
    private const string Style =
        ":where(.bs-organizer){display:flex;flex-direction:column;gap:6px;min-height:0}"
        + ":where(.bs-organizer-commands){display:flex;flex-wrap:wrap;gap:4px}"
        + ":where(.bs-organizer-warning){display:flex;align-items:center;gap:6px;padding:4px 8px;border:1px solid var(--broadside-accent,#337aff);border-radius:4px;background:var(--broadside-chrome,Canvas);color:var(--broadside-chrome-text,CanvasText)}"
        + ":where(.bs-organizer-warning span){flex:1}"
        + ":where(.bs-organizer-grid){display:grid;grid-template-columns:repeat(auto-fill,minmax(130px,1fr));gap:8px 2px;overflow:auto;padding:4px;align-content:start}"
        + ":where(.bs-organizer-cell){position:relative;display:flex;align-items:stretch;min-width:0}"
        + ":where(.bs-organizer-insert,.bs-organizer-end){flex:none;width:18px;padding:0;border:none;background:none;color:GrayText;cursor:pointer;opacity:.45;font-size:16px}"
        + ":where(.bs-organizer-insert:hover,.bs-organizer-insert:focus-visible,.bs-organizer-end:hover,.bs-organizer-end:focus-visible){opacity:1}"
        + ":where(.bs-organizer-end){width:auto;min-height:150px;border:1px dashed GrayText;border-radius:4px}"
        + ":where(.bs-organizer-page){flex:1;min-width:0;display:flex;flex-direction:column;align-items:center;gap:2px;padding:4px;border:2px solid transparent;border-radius:4px;cursor:grab;user-select:none;-webkit-user-select:none;outline:none}"
        + ":where(.bs-organizer-page[aria-selected=true]){background:color-mix(in srgb,var(--broadside-accent,#337aff) 18%,transparent)}"
        + ":where(.bs-organizer-page.bs-focused){border-color:var(--broadside-accent,#337aff)}"
        + ":where(.bs-organizer-page:focus-visible){box-shadow:0 0 0 2px var(--broadside-focus,#3584e4)}"
        + ":where(.bs-organizer-page img,.bs-organizer-placeholder){display:block;width:100%;height:150px;object-fit:contain;background:var(--broadside-background,#e8e8ec);pointer-events:none}"
        + ":where(.bs-organizer-page small){font-size:12px}"
        + ":where(.bs-organizer-rotate){position:absolute;top:6px;right:6px;visibility:hidden}"
        + ":where(.bs-organizer-cell:hover .bs-organizer-rotate,.bs-organizer-cell:focus-within .bs-organizer-rotate,.bs-organizer-cell.bs-selected .bs-organizer-rotate){visibility:visible}"
        + ":where(.bs-organizer-cell.bs-drop-before .bs-organizer-page){box-shadow:-5px 0 0 -1px var(--broadside-accent,#337aff)}"
        + ":where(.bs-organizer-cell.bs-drop-after .bs-organizer-page){box-shadow:5px 0 0 -1px var(--broadside-accent,#337aff)}";

    private readonly int _id;
    private readonly string _gridId;
    private PdfViewer? _boundViewer;
    private DocumentSession? _session;
    private EditHistory? _history;
    private string?[] _images = [];
    private int?[] _rotations = [];
#pragma warning disable CA2213 // canceled on dispose; the drawing loop that created it disposes it when it ends
    private CancellationTokenSource? _work;
#pragma warning restore CA2213
    private int[]? _dragged;
    private string? _warning;
    private bool _attached;
    private bool _focusAfterRender;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="PdfPageOrganizer"/> class.</summary>
    public PdfPageOrganizer()
    {
        _id = OrganizerInterop.Register(this);
        _gridId = "bs-organizer-" + _id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Raised by <see cref="InsertFromFileAsync"/> to ask the app for the file whose pages are inserted: set
    /// <see cref="PageOpenRequestedEventArgs.File"/> to a task that gives its stream (or <see langword="null"/> when the user cancels).
    /// </summary>
    public event EventHandler<PageOpenRequestedEventArgs>? OpenRequested;

    /// <summary>Gets or sets the viewer whose document's pages this component organizes.</summary>
    [Parameter]
    public PdfViewer? Viewer { get; set; }

    /// <summary>Gets or sets CSS classes added to the component's element (<c>.bs-organizer</c>).</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets the grid's accessible name ("Pages" by default).</summary>
    [Parameter]
    public string? Label { get; set; }

    /// <summary>Gets the organizer of the viewer's document, or <see langword="null"/> without one; a new one is made for each document.</summary>
    public PageOrganizer? Organizer { get; private set; }

    /// <summary>Gets how many pages the grid lists.</summary>
    public int PageCount => _images.Length;

    /// <summary>Gets how many thumbnails have been drawn.</summary>
    public int RenderedCount => _images.Count(image => image is not null);

    /// <summary>Gets how many thumbnails a row of the grid shows (what the up and down keys move by), as last measured.</summary>
    public int Columns { get; private set; } = 1;

    /// <summary>Gets the warning shown above the grid (<see cref="PageOrganizerWarningEventArgs.Message"/>), or <see langword="null"/>.</summary>
    internal string? WarningMessage => _warning;

    /// <summary>Hides the warning shown above the grid, as its dismiss button does.</summary>
    internal void DismissWarning()
    {
        _warning = null;
        _ = InvokeAsync(StateHasChanged);
    }

    // After the last selected page, or after the last page.
    private int InsertionPoint => Organizer is { Selected.Count: > 0 } organizer ? organizer.Selected.Max() + 1 : Organizer?.PageCount ?? 0;

    /// <summary>Selects a page, as a click on its thumbnail does.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="modifiers">The modifier keys held: Ctrl or Cmd adds the page to the selection or takes it out, Shift selects the range up to it.</param>
    public void Select(int pageIndex, InputModifiers modifiers = InputModifiers.None)
    {
        if (Organizer is not { } organizer || (uint)pageIndex >= (uint)organizer.PageCount)
        {
            return;
        }

        organizer.Select(pageIndex, (modifiers & (InputModifiers.Control | InputModifiers.Meta)) != 0, (modifiers & InputModifiers.Shift) != 0);
    }

    /// <summary>Handles a key, as the grid does when it has focus (see the class's summary).</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>Whether the key was handled.</returns>
    public bool HandleKey(InputKey key, InputModifiers modifiers)
    {
        if (Organizer?.HandleKey(key, modifiers, Columns) != true)
        {
            return false;
        }

        _focusAfterRender = true;
        return true;
    }

    /// <summary>Rotates the selected pages.</summary>
    /// <param name="quarterTurns">Quarter turns: +1 clockwise, -1 counterclockwise.</param>
    /// <returns>Whether any page was rotated.</returns>
    public bool RotateSelected(int quarterTurns) =>
        Organizer is { CanEdit: true, Selected.Count: > 0 } organizer && organizer.Rotate([.. organizer.Selected.Order()], quarterTurns);

    /// <summary>Deletes the selected pages.</summary>
    /// <returns>Whether any page was deleted.</returns>
    public bool DeleteSelected() =>
        Organizer is { CanEdit: true, Selected.Count: > 0 } organizer && organizer.Delete([.. organizer.Selected.Order()]);

    /// <summary>Inserts a blank page the size of its neighbor.</summary>
    /// <param name="atIndex">Where it goes: before the page at this index, or after the last page for the page count.</param>
    /// <returns>The new page's index, or -1 when nothing was inserted.</returns>
    public int InsertBlank(int atIndex) =>
        Organizer is { CanEdit: true } organizer ? organizer.InsertBlank(Math.Clamp(atIndex, 0, organizer.PageCount)) : -1;

    /// <summary>
    /// Inserts the pages of another file: raises <see cref="OpenRequested"/>, waits for the file the app gives, inserts its pages and
    /// disposes the stream. Nothing happens when no handler gives a file.
    /// </summary>
    /// <param name="atIndex">Where the pages go: before the page at this index, or after the last page for the page count.</param>
    /// <param name="cancellationToken">Cancels reading the file the app gave.</param>
    /// <returns>A task that completes when the pages are inserted.</returns>
    public async Task InsertFromFileAsync(int atIndex, CancellationToken cancellationToken = default)
    {
        if (Organizer is not { CanEdit: true } organizer)
        {
            return;
        }

        var request = new PageOpenRequestedEventArgs(Math.Clamp(atIndex, 0, organizer.PageCount));
        OpenRequested?.Invoke(this, request);
        if (request.File is not { } file || await file.ConfigureAwait(true) is not { } stream)
        {
            return;
        }

        await using (stream.ConfigureAwait(true))
        {
            if (ReferenceEquals(organizer, Organizer) && organizer.CanEdit)
            {
                await organizer.InsertFileAsync(stream, Math.Clamp(request.InsertIndex, 0, organizer.PageCount), cancellationToken).ConfigureAwait(true);
            }
        }
    }

    /// <summary>Stops following the viewer and drawing thumbnails.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Follow(null);
        Unbind();
        OrganizerInterop.Unregister(_id);
        if (_attached)
        {
            OrganizerInterop.Detach(_id);
        }
    }

    internal bool KeyDown(string key, InputModifiers modifiers, int columns)
    {
        Columns = Math.Max(1, columns);
        InputKey input = key switch
        {
            "ArrowLeft" => InputKey.ArrowLeft,
            "ArrowRight" => InputKey.ArrowRight,
            "ArrowUp" => InputKey.ArrowUp,
            "ArrowDown" => InputKey.ArrowDown,
            "Home" => InputKey.Home,
            "End" => InputKey.End,
            "Delete" => InputKey.Delete,
            "Backspace" => InputKey.Backspace,
            _ => InputKey.None,
        };
        if (input == InputKey.None || !HandleKey(input, modifiers))
        {
            return false;
        }

        _ = InvokeAsync(StateHasChanged);
        return true;
    }

    internal bool BeginDrag(int pageIndex)
    {
        if (Organizer is not { CanEdit: true } organizer || (uint)pageIndex >= (uint)organizer.PageCount)
        {
            _dragged = null;
            return false;
        }

        if (!organizer.Selected.Contains(pageIndex))
        {
            organizer.Select(pageIndex);
        }

        _dragged = [.. organizer.Selected.Order()];
        return true;
    }

    internal void Drop(int gapIndex)
    {
        int[]? pages = _dragged;
        _dragged = null;
        if (pages is { Length: > 0 } && Organizer is { CanEdit: true } organizer && pages.All(page => page < organizer.PageCount))
        {
            organizer.Move(pages, Math.Clamp(gapIndex, 0, organizer.PageCount));
        }
    }

    internal void EndDrag() => _dragged = null;

    internal void SetColumns(int columns) => Columns = Math.Max(1, columns);

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(Viewer, _boundViewer))
        {
            Follow(Viewer);
        }

        Sync();
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && !_disposed)
        {
            await OrganizerInterop.ImportAsync().ConfigureAwait(true);
            await OrganizerInterop.Attach(_id, _gridId).ConfigureAwait(true);
            _attached = true;
            _ = RenderThumbnailsAsync();
        }
        else if (_attached)
        {
            Columns = Math.Max(1, OrganizerInterop.Measure(_id));
        }

        if (_focusAfterRender && _attached)
        {
            _focusAfterRender = false;
            if (Organizer is { FocusedPage: >= 0 and int page })
            {
                OrganizerInterop.FocusPage(_id, page);
            }
        }
    }

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        PageOrganizer? organizer = Organizer;
        bool editable = organizer is { CanEdit: true };
        bool selection = editable && organizer!.Selected.Count > 0;

        builder.OpenElement(0, "style");
        builder.AddContent(1, Style + ThemeCss.Rule(_gridId + "-root", ThemeCss.For(Viewer))); // the theme (#665), overridable by the app's CSS
        builder.CloseElement();

        builder.OpenElement(2, "div");
        builder.AddAttribute(3, "class", Class is null ? "bs-organizer" : "bs-organizer " + Class);
        builder.AddAttribute(8, "id", _gridId + "-root");
        builder.AddAttribute(9, "dir", Viewer?.RightToLeft == true ? "rtl" : null); // the chrome follows the culture (#665)

        builder.OpenElement(4, "div");
        builder.AddAttribute(5, "class", "bs-organizer-commands");
        builder.AddAttribute(6, "role", "toolbar");
        builder.AddAttribute(7, "aria-label", Text("organizer.commands.name"));
        Command(builder, 10, "organizer.rotate-left", "⟲", Text("organizer.rotateLeft.toolTip"), !selection, () => RotateSelected(-1));
        Command(builder, 20, "organizer.rotate-right", "⟳", Text("organizer.rotateRight.toolTip"), !selection, () => RotateSelected(1));
        Command(builder, 30, "organizer.delete", Text("common.delete"), Text("organizer.delete.toolTip"), !selection, () => DeleteSelected());
        Command(builder, 40, "organizer.insert-blank", Text("organizer.insertBlank.plus"), Text("organizer.insertBlank.toolTip"), !editable, () => InsertBlank(InsertionPoint));
        Command(builder, 50, "organizer.insert-file", Text("organizer.insertFile.plus"), Text("organizer.insertFile.toolTip"), !editable, () => _ = InsertFromFileAsync(InsertionPoint));
        builder.CloseElement();

        if (_warning is { } warning)
        {
            builder.OpenElement(54, "div");
            builder.AddAttribute(55, "class", "bs-organizer-warning");
            builder.AddAttribute(56, "role", "status");
            builder.OpenElement(57, "span");
            builder.AddContent(58, warning);
            builder.CloseElement();
            Command(builder, 59, "organizer.dismiss-warning", "✕", Text("organizer.dismissWarning.name"), false, DismissWarning);
            builder.CloseElement();
        }

        builder.OpenElement(60, "div");
        builder.AddAttribute(61, "id", _gridId);
        builder.AddAttribute(62, "class", "bs-organizer-grid");
        builder.AddAttribute(63, "role", "listbox");
        builder.AddAttribute(64, "aria-multiselectable", "true");
        builder.AddAttribute(65, "aria-label", Label ?? Text("organizer.pages.name"));
        builder.AddAttribute(66, "data-page-count", _images.Length.ToString(CultureInfo.InvariantCulture));
        builder.AddAttribute(67, "data-rendered", RenderedCount.ToString(CultureInfo.InvariantCulture));
        if (organizer is not null)
        {
            int focused = organizer.FocusedPage;
            int tabStop = focused >= 0 && focused < _images.Length ? focused : 0;
            for (int page = 0; page < _images.Length; page++)
            {
                RenderPage(builder, page, organizer.Selected.Contains(page), page == focused, page == tabStop, editable);
            }

            if (editable)
            {
                builder.OpenElement(70, "button");
                builder.AddAttribute(71, "type", "button");
                builder.AddAttribute(72, "class", "bs-organizer-end");
                builder.AddAttribute(73, "tabindex", "-1");
                builder.AddAttribute(74, "aria-label", Text("organizer.insertEnd"));
                builder.AddAttribute(75, "title", Text("organizer.insertEnd"));
                builder.AddAttribute(76, "data-command", "organizer.insert-end");
                builder.AddAttribute(77, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => InsertBlank(Organizer?.PageCount ?? 0)));
                builder.AddContent(78, "+");
                builder.CloseElement();
            }
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    private string Number(int page) => (page + 1).ToString(Viewer?.Culture ?? CultureInfo.CurrentUICulture);

    private string Text(string key, params ReadOnlySpan<object?> arguments) =>
        Viewer is { } viewer ? viewer.Text(key, arguments) : ViewerStrings.Resolve(null, key, null, arguments);

    private string LabelOf(int page) => Organizer?.GetPageLabel(page) ?? Number(page);

    private static InputModifiers Modifiers(MouseEventArgs e) =>
        (e.ShiftKey ? InputModifiers.Shift : 0) | (e.CtrlKey ? InputModifiers.Control : 0) | (e.AltKey ? InputModifiers.Alt : 0) | (e.MetaKey ? InputModifiers.Meta : 0);

    private void Command(RenderTreeBuilder builder, int sequence, string id, string text, string label, bool disabled, Action action)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "data-command", id);
        builder.AddAttribute(3, "aria-label", label);
        builder.AddAttribute(4, "title", label);
        builder.AddAttribute(5, "disabled", disabled);
        builder.AddAttribute(6, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, action));
        builder.AddContent(7, text);
        builder.CloseElement();
        builder.CloseRegion();
    }

    private void RenderPage(RenderTreeBuilder builder, int page, bool selected, bool focused, bool tabStop, bool editable)
    {
        string number = LabelOf(page);
        builder.OpenRegion(100);
        builder.OpenElement(0, "div");
        builder.SetKey(page);
        builder.AddAttribute(1, "class", selected ? "bs-organizer-cell bs-selected" : "bs-organizer-cell");
        builder.AddAttribute(2, "data-page", page.ToString(CultureInfo.InvariantCulture));

        if (editable)
        {
            builder.OpenElement(3, "button");
            builder.AddAttribute(4, "type", "button");
            builder.AddAttribute(5, "class", "bs-organizer-insert");
            builder.AddAttribute(6, "tabindex", "-1");
            builder.AddAttribute(7, "aria-label", Text("organizer.insertBefore.name", number));
            builder.AddAttribute(8, "title", Text("organizer.insertHere"));
            builder.AddAttribute(9, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => InsertBlank(page)));
            builder.AddContent(10, "+");
            builder.CloseElement();
        }

        builder.OpenElement(11, "div");
        builder.AddAttribute(12, "class", focused ? "bs-organizer-page bs-focused" : "bs-organizer-page");
        builder.AddAttribute(13, "role", "option");
        builder.AddAttribute(14, "aria-label", Text("organizer.page.name", number));
        builder.AddAttribute(15, "aria-selected", selected ? "true" : "false");
        builder.AddAttribute(16, "tabindex", tabStop ? "0" : "-1");
        builder.AddAttribute(17, "draggable", editable ? "true" : "false");
        builder.AddAttribute(18, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, e => Select(page, Modifiers(e))));
        if (_images[page] is { } image)
        {
            builder.OpenElement(19, "img");
            builder.AddAttribute(20, "src", image);
            builder.AddAttribute(21, "alt", string.Empty);
            builder.AddAttribute(22, "draggable", "false");
            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(23, "span");
            builder.AddAttribute(24, "class", "bs-organizer-placeholder");
            builder.CloseElement();
        }

        builder.OpenElement(25, "small");
        builder.AddAttribute(26, "aria-hidden", "true");
        builder.AddContent(27, number);
        builder.CloseElement();
        builder.CloseElement();

        if (editable)
        {
            builder.OpenElement(28, "button");
            builder.AddAttribute(29, "type", "button");
            builder.AddAttribute(30, "class", "bs-organizer-rotate");
            builder.AddAttribute(31, "tabindex", "-1");
            builder.AddAttribute(32, "aria-label", Text("organizer.rotatePage.name", number));
            builder.AddAttribute(33, "title", Text("organizer.rotatePage.toolTip"));
            builder.AddAttribute(34, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => Organizer?.Rotate([page], 1)));
            builder.AddContent(35, "⟳");
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseRegion();
    }

    private void Follow(PdfViewer? viewer)
    {
        if (_boundViewer is IDocumentViewer old)
        {
            old.ViewChanged -= OnViewChanged;
        }

        _boundViewer = viewer;
        if (viewer is IDocumentViewer view)
        {
            view.ViewChanged += OnViewChanged;
        }
    }

    // The viewer raises this on every change of its state (a scroll too): only another document (or its edit history) rebinds.
    private void OnViewChanged(object? sender, EventArgs e) => _ = InvokeAsync(() =>
    {
        if (Sync())
        {
            StateHasChanged();
        }
    });

    private bool Sync()
    {
        DocumentSession? session = (_boundViewer as IDocumentViewer)?.Session;
        EditHistory? history = _boundViewer?.Annotations?.History;
        if (_disposed || (ReferenceEquals(session, _session) && ReferenceEquals(history, _history)))
        {
            return false;
        }

        Unbind();
        _session = session;
        _history = history;
        if (session is not null && (history is null || ReferenceEquals(history.Session, session)))
        {
            var organizer = new PageOrganizer(session, history);
            organizer.PagesChanged += OnPagesChanged;
            organizer.SelectionChanged += OnSelectionChanged;
            organizer.LabelsChanged += OnLabelsChanged;
            organizer.Warning += OnWarning;
            Organizer = organizer;
        }

        _images = new string?[Organizer?.PageCount ?? 0];
        _rotations = new int?[_images.Length];
        _ = RenderThumbnailsAsync();
        return true;
    }

    private void Unbind()
    {
        Cancel();
        _dragged = null;
        if (Organizer is { } old)
        {
            old.PagesChanged -= OnPagesChanged;
            old.SelectionChanged -= OnSelectionChanged;
            old.LabelsChanged -= OnLabelsChanged;
            old.Warning -= OnWarning;
            old.Dispose();
            Organizer = null;
        }

        _warning = null;

        _session = null;
        _history = null;
        _images = [];
        _rotations = [];
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    private void OnLabelsChanged(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    private void OnWarning(object? sender, PageOrganizerWarningEventArgs e)
    {
        _warning = e.Message;
        _ = InvokeAsync(StateHasChanged);
    }

    // Pages that only moved keep their thumbnails; inserted and rotated ones are drawn again.
    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, Organizer))
        {
            return;
        }

        Cancel();
        string?[] images = new string?[e.PageCount];
        int?[] rotations = new int?[e.PageCount];
        for (int old = 0; old < e.OldToNew.Count && old < _images.Length; old++)
        {
            if (e.OldToNew[old] is >= 0 and int now && now < images.Length && _images[old] is { } image && _rotations[old] is int rotation
                && rotation == RotationOf(now))
            {
                images[now] = image;
                rotations[now] = rotation;
            }
        }

        _images = images;
        _rotations = rotations;
        _ = InvokeAsync(StateHasChanged);
        _ = RenderThumbnailsAsync();
    }

    private int? RotationOf(int pageIndex) =>
        Organizer is { CanEdit: true, Session: var session } && (uint)pageIndex < (uint)session.Document.Pages.Count
            ? session.Document.Pages[pageIndex].Rotation
            : null;

    // Draws the missing thumbnails, nearest the page in view first, once the grid is in the page.
    private async Task RenderThumbnailsAsync()
    {
        Cancel();
        if (!_attached || _disposed || Organizer?.Session is not { IsClosed: false } session || _images.Length == 0)
        {
            return;
        }

        var work = new CancellationTokenSource();
        _work = work;
        string?[] images = _images;
        int?[] rotations = _rotations;
        int first = Math.Clamp((_boundViewer as IDocumentViewer)?.PageIndex ?? 0, 0, images.Length - 1);
        int[] order = [.. Enumerable.Range(0, images.Length).Select(n => (first + n) % images.Length).Where(page => images[page] is null).Take(MaxRendered)];
        foreach (int page in order)
        {
            rotations[page] = RotationOf(page); // what the thumbnail shows, to tell a rotated page from one that only moved
        }

        var surface = new OrganizerSurface((page, image) =>
        {
            if (ReferenceEquals(images, _images) && (uint)page < (uint)images.Length)
            {
                images[page] = image;
                _ = InvokeAsync(StateHasChanged);
            }
        });
        var thumbnails = new PageThumbnails(session, surface, new ThumbnailOptions().WithSize(ThumbnailPixels));
        try
        {
            await thumbnails.RenderAsync(order, work.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
        }
#pragma warning disable CA1031 // a page that cannot be drawn keeps its placeholder
        catch (Exception)
#pragma warning restore CA1031
        {
        }
        finally
        {
            if (ReferenceEquals(_work, work))
            {
                _work = null;
            }

            work.Dispose();
        }
    }

    private void Cancel()
    {
        if (_work is { } work)
        {
            _work = null;
            work.Cancel();
        }
    }

    /// <summary>Turns each finished thumbnail into a PNG data URL (the bitmap is only lent).</summary>
    private sealed class OrganizerSurface(Action<int, string> presented) : IRenderSurface
    {
        public void Present(Tile tile, Bitmap pixels)
        {
            using var stream = new MemoryStream();
            pixels.SavePng(stream);
            presented(tile.PageIndex, "data:image/png;base64," + Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length));
        }
    }
}
