using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Broadside.Rendering;
using TileBitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Wpf;

/// <summary>
/// A page organizer for a <see cref="PdfView"/>'s document: a grid of page thumbnails where pages are selected, reordered by drag and
/// drop or the keyboard, rotated, deleted and inserted, over the viewer core's <see cref="PageOrganizer"/>. Every change is one step of
/// the view's edit history, so Ctrl+Z on the view undoes it, and the view lays its pages out again after each one.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.7.3 (the page tree), Table 31 (<c>Rotate</c>), §14.11.2 (the thumbnails show each page's displayed region). Issue #654.
/// </para>
/// <para>
/// A click selects a page, Ctrl with a click adds or removes one, Shift with a click selects a range. The arrow keys, Home and End move
/// the selection (with Shift they extend it), Ctrl with an arrow key moves the selected pages, Delete and Backspace delete them
/// (<see cref="PageOrganizer.HandleKey"/>). Dragging a thumbnail moves the selected pages to the gap under the pointer. Hovering a
/// thumbnail shows its rotate button; the "+" between thumbnails inserts a blank page there. "Insert from file" raises
/// <see cref="OpenRequested"/> for the app to supply the file. Dragging near the top or bottom edge scrolls the grid. Each thumbnail
/// shows its page label (ISO 32000-2 §12.4.2). A change the organizer warns of (<see cref="PageOrganizer.Warning"/>: it invalidates
/// the document's signatures, or deletes pages of a tagged document) shows its message above the grid until it is dismissed.
/// </para>
/// <para>
/// The thumbnails come from <see cref="PageThumbnails"/> (each page replayed from the session's shared display-list cache, after the
/// view's own tiles), are drawn only while the control is loaded, and are drawn again for the pages a change touched; a page that only
/// moved keeps its thumbnail.
/// </para>
/// </remarks>
public sealed class PdfPageOrganizer : UserControl, IDisposable
{
    /// <summary>Identifies the <see cref="Viewer"/> property.</summary>
    public static readonly DependencyProperty ViewerProperty = DependencyProperty.Register(
        nameof(Viewer), typeof(PdfView), typeof(PdfPageOrganizer), new PropertyMetadata(null, (d, e) => ((PdfPageOrganizer)d).Attach((PdfView?)e.OldValue, (PdfView?)e.NewValue)));

    private const int ThumbnailPixels = 160;
    private const double ThumbnailWidth = 120;
    private const double ThumbnailHeight = 150;
    private const double GapWidth = 18;
    private const double DragThreshold = 4;
    private static readonly DependencyPropertyDescriptor ColorFilterDescriptor = DependencyPropertyDescriptor.FromProperty(PdfView.ColorFilterProperty, typeof(PdfView));

    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };
    private readonly ToolBar _commands;
    private readonly ScrollViewer _scroll;
    private readonly Border _warning;
    private readonly Button _dismiss;
    private readonly TextBlock _warningText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _autoScroll = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly Button _rotateLeft;
    private readonly Button _rotateRight;
    private readonly Button _delete;
    private readonly Button _insertBlank;
    private readonly Button _insertFile;
    private readonly List<Thumbnail> _thumbnails = [];
    private readonly List<Button> _gaps = [];
    private CancellationTokenSource? _work;
    private int _generation;
    private Press? _press;
    private int _dropGap = -1;
    private Point _dragPoint; // the pointer during a drag, in the scroll viewer's viewport

    /// <summary>Initializes a new instance of the <see cref="PdfPageOrganizer"/> class; set <see cref="Viewer"/> to the view whose document it organizes.</summary>
    public PdfPageOrganizer()
    {
        Focusable = true;
        _rotateLeft = CommandButton("organizer.rotate-left", () => RotateSelected(-1));
        _rotateRight = CommandButton("organizer.rotate-right", () => RotateSelected(1));
        _delete = CommandButton("organizer.delete", () => DeleteSelected());
        _insertBlank = CommandButton("organizer.insert-blank", () => InsertBlank(InsertionPoint()));
        _insertFile = CommandButton("organizer.insert-file", () => _ = InsertFromFileAsync(InsertionPoint()));
        var commands = new ToolBar { Items = { _rotateLeft, _rotateRight, _delete, _insertBlank, _insertFile } };
        _commands = commands;
        DockPanel.SetDock(commands, Dock.Top);
        _scroll = new ScrollViewer { Content = _grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _dismiss = CommandButton("organizer.dismiss-warning", () => ShowWarning(null));
        DockPanel.SetDock(_dismiss, Dock.Right);
        _warning = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(4, 0, 4, 4),
            Visibility = Visibility.Collapsed,
            Child = new DockPanel { Children = { _dismiss, _warningText } },
        };
        AutomationProperties.SetLiveSetting(_warningText, AutomationLiveSetting.Polite);
        DockPanel.SetDock(_warning, Dock.Top);
        _autoScroll.Tick += (_, _) => AutoScrollTick();
        var root = new DockPanel();
        root.Children.Add(commands);
        root.Children.Add(_warning);
        root.Children.Add(_scroll);
        Content = root;
        Localize();
        Loaded += (_, _) => _ = RenderAsync();
        Unloaded += (_, _) => Cancel();
        UpdateCommands();
    }

    /// <summary>Raised by <see cref="InsertFromFileAsync"/> for the app to supply the file to insert: set <see cref="PageOpenRequestedEventArgs.File"/>.</summary>
    public event EventHandler<PageOpenRequestedEventArgs>? OpenRequested;

    /// <summary>Gets or sets the view whose document the organizer shows and edits.</summary>
    public PdfView? Viewer
    {
        get => (PdfView?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>Gets the page organizer of the view's open document, or <see langword="null"/> while no document is open.</summary>
    public PageOrganizer? Organizer { get; private set; }

    internal IReadOnlyList<Border> Thumbnails => [.. _thumbnails.Select(thumbnail => thumbnail.Frame)];

    internal IReadOnlyList<Button> Gaps => _gaps;

    internal IReadOnlyList<Button> RotateButtons => [.. _thumbnails.Select(thumbnail => thumbnail.Rotate)];

    internal int RenderedCount => _thumbnails.Count(thumbnail => thumbnail.Image.Source is not null && !thumbnail.Stale);

    internal int DropGap => _dropGap;

    internal IReadOnlyList<string> Labels => [.. _thumbnails.Select(thumbnail => thumbnail.Label)];

    /// <summary>Gets the warning shown above the grid, or <see langword="null"/>.</summary>
    internal string? WarningText => _warning.Visibility == Visibility.Visible ? _warningText.Text : null;

    internal ScrollViewer Scroller => _scroll;

    internal bool AutoScrolling => _autoScroll.IsEnabled;

    /// <summary>Gets how many thumbnails a row of the grid shows, as the up and down keys step.</summary>
    internal int Columns
    {
        get
        {
            if (_thumbnails.Count == 0 || _thumbnails[0].Cell.ActualWidth <= 0)
            {
                return Math.Max(1, (int)(_grid.ActualWidth / (ThumbnailWidth + GapWidth + 4)));
            }

            double top = CellBounds(_thumbnails[0]).Top;
            return Math.Max(1, _thumbnails.TakeWhile(thumbnail => Math.Abs(CellBounds(thumbnail).Top - top) < 0.5).Count());
        }
    }

    /// <summary>Rotates the selected pages, as the rotate commands do.</summary>
    /// <param name="quarterTurns">Quarter turns clockwise (negative turns counterclockwise).</param>
    /// <returns>Whether pages were rotated: <see langword="false"/> without a selection or a document that can be edited.</returns>
    /// <remarks>ISO 32000-2 §7.7.3.3, Table 31 (<c>Rotate</c>).</remarks>
    public bool RotateSelected(int quarterTurns) =>
        Organizer is { CanEdit: true, Selected.Count: > 0 } organizer && organizer.Rotate([.. organizer.Selected.Order()], quarterTurns);

    /// <summary>Deletes the selected pages, as the delete command and the Delete key do.</summary>
    /// <returns>Whether pages were deleted: <see langword="false"/> without a selection, or when the change was refused.</returns>
    /// <remarks>ISO 32000-2 §7.7.3.</remarks>
    public bool DeleteSelected() =>
        Organizer is { CanEdit: true, Selected.Count: > 0 } organizer && organizer.Delete([.. organizer.Selected.Order()]);

    /// <summary>Inserts a blank page, as the "+" between thumbnails does; it takes the size of the page before it.</summary>
    /// <param name="atIndex">The new page's index: 0 before the first page, the page count after the last.</param>
    /// <returns>The new page's index, or -1 without a document that can be edited or when the change was refused.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="atIndex"/> is negative or greater than the page count.</exception>
    /// <remarks>ISO 32000-2 §7.7.3.3, Table 31.</remarks>
    public int InsertBlank(int atIndex) => Organizer is { CanEdit: true } organizer ? organizer.InsertBlank(atIndex) : -1;

    /// <summary>
    /// Inserts every page of a file the app supplies, as "Insert from file" does: raises <see cref="OpenRequested"/>, awaits the stream
    /// the app sets, inserts its pages and disposes it. Nothing happens when no handler supplies a file (the picker was canceled).
    /// </summary>
    /// <param name="atIndex">Where the first page goes: 0 before the first page, the page count after the last.</param>
    /// <param name="cancellationToken">Cancels reading the file the app gave.</param>
    /// <returns>A task that completes when the pages are inserted.</returns>
    /// <remarks>ISO 32000-2 §7.5 and §7.7.3 (<see cref="PageOrganizer.InsertFileAsync"/>).</remarks>
    public async Task InsertFromFileAsync(int atIndex, CancellationToken cancellationToken = default)
    {
        if (Organizer is not { CanEdit: true } organizer)
        {
            return;
        }

        var request = new PageOpenRequestedEventArgs(atIndex);
        OpenRequested?.Invoke(this, request);
        if (request.File is not { } pending || await pending.ConfigureAwait(true) is not { } stream)
        {
            return;
        }

        await using (stream.ConfigureAwait(true))
        {
            if (ReferenceEquals(Organizer, organizer) && organizer.CanEdit)
            {
                await organizer.InsertFileAsync(stream, Math.Min(atIndex, organizer.PageCount), cancellationToken).ConfigureAwait(true);
            }
        }
    }

    /// <summary>Detaches the organizer from its view and stops drawing thumbnails; the document is left as it is.</summary>
    public void Dispose()
    {
        Viewer = null;
        Bind(null);
        _work?.Dispose();
    }

    /// <summary>Hands a key to the organizer (the key handler; tests call it directly).</summary>
    internal bool HandleKey(Key key, ModifierKeys modifiers)
    {
        InputKey input = key switch
        {
            Key.Left => InputKey.ArrowLeft,
            Key.Right => InputKey.ArrowRight,
            Key.Up => InputKey.ArrowUp,
            Key.Down => InputKey.ArrowDown,
            Key.Home => InputKey.Home,
            Key.End => InputKey.End,
            Key.Delete => InputKey.Delete,
            Key.Back => InputKey.Backspace,
            _ => InputKey.None,
        };
        return input != InputKey.None && Organizer is { } organizer && organizer.HandleKey(input, KeyNames.Modifiers(modifiers), Columns);
    }

    /// <summary>A left button press on a page's thumbnail (the mouse handler; tests call it directly): selects the page.</summary>
    internal void PressThumbnail(int page, Point inGrid, ModifierKeys modifiers)
    {
        if (Organizer is not { } organizer || (uint)page >= (uint)organizer.PageCount)
        {
            return;
        }

        bool extend = (modifiers & ModifierKeys.Control) != 0;
        bool range = (modifiers & ModifierKeys.Shift) != 0;
        bool deferred = !extend && !range && organizer.Selected.Contains(page);
        if (!deferred)
        {
            organizer.Select(page, extend, range);
        }

        _press = new Press(page, inGrid, deferred);
    }

    /// <summary>The pointer moved with the button held: past a few pixels it drags, and the gap under it shows the drop point.</summary>
    internal void DragThumbnail(Point inGrid)
    {
        if (_press is not { } press)
        {
            return;
        }

        if (!press.Dragging && Math.Abs(inGrid.X - press.Start.X) < DragThreshold && Math.Abs(inGrid.Y - press.Start.Y) < DragThreshold)
        {
            return;
        }

        press.Dragging = true;
        ShowDrop(GapAt(inGrid));
        _dragPoint = new Point(inGrid.X - _scroll.HorizontalOffset, inGrid.Y - _scroll.VerticalOffset); // the grid is the scroll viewer's content
        if (!_autoScroll.IsEnabled && PageOrganizer.GetAutoScrollStep(_dragPoint.Y, _scroll.ViewportHeight) != 0)
        {
            _autoScroll.Start();
        }
    }

    /// <summary>
    /// One step of the scrolling a drag near the top or bottom edge does (the timer runs it while the pointer stays there): scrolls the
    /// grid, then shows the gap now under the pointer. Stops the timer once the pointer leaves the edge or the drag ends.
    /// </summary>
    /// <returns>Whether the grid scrolled.</returns>
    internal bool AutoScrollTick()
    {
        double step = _press is { Dragging: true } ? PageOrganizer.GetAutoScrollStep(_dragPoint.Y, _scroll.ViewportHeight) : 0;
        double top = Math.Clamp(_scroll.VerticalOffset + step, 0, _scroll.ScrollableHeight);
        if (step == 0 || top == _scroll.VerticalOffset)
        {
            _autoScroll.Stop();
            return false;
        }

        _scroll.ScrollToVerticalOffset(top);
        _scroll.UpdateLayout();
        ShowDrop(GapAt(new Point(_dragPoint.X + _scroll.HorizontalOffset, _dragPoint.Y + _scroll.VerticalOffset)));
        return true;
    }

    /// <summary>The button was released: a drag moves the pages to the gap under the pointer, a click on a selected page selects it alone.</summary>
    internal void ReleaseThumbnail(Point inGrid)
    {
        if (_press is not { } press)
        {
            return;
        }

        _press = null;
        _autoScroll.Stop();
        ShowDrop(-1);
        if (Organizer is not { } organizer || press.Page >= organizer.PageCount)
        {
            return;
        }

        if (press.Dragging)
        {
            int[] pages = organizer.Selected.Contains(press.Page) ? [.. organizer.Selected.Order()] : [press.Page];
            if (organizer.CanEdit)
            {
                organizer.Move(pages, GapAt(inGrid));
            }
        }
        else if (press.Deferred)
        {
            organizer.Select(press.Page);
        }
    }

    /// <summary>The gap (0 before the first page, the page count after the last) nearest a point in the grid's coordinates.</summary>
    internal int GapAt(Point point)
    {
        if (_thumbnails.Count == 0)
        {
            return 0;
        }

        // The row nearest the point, then the first thumbnail in it whose center is right of the point.
        double Distance(Rect bounds) => point.Y < bounds.Top ? bounds.Top - point.Y : point.Y > bounds.Bottom ? point.Y - bounds.Bottom : 0;
        double rowTop = CellBounds(_thumbnails.MinBy(thumbnail => Distance(CellBounds(thumbnail)))!).Top;
        int last = -1;
        foreach (Thumbnail thumbnail in _thumbnails)
        {
            if (Math.Abs(CellBounds(thumbnail).Top - rowTop) >= 0.5)
            {
                continue;
            }

            Rect frame = FrameBounds(thumbnail);
            if (point.X < frame.Left + (frame.Width / 2))
            {
                return thumbnail.PageIndex;
            }

            last = thumbnail.PageIndex;
        }

        return last + 1;
    }

    /// <summary>Gets a page thumbnail's bounds in the grid's coordinates.</summary>
    internal Rect FrameBounds(int page) => FrameBounds(_thumbnails[page]);

    /// <summary>Gets the grid the thumbnails are laid out in (the coordinates of the pointer methods).</summary>
    internal WrapPanel ThumbnailGrid => _grid;

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (!e.Handled && HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    // The theme's brushes: the view's theme, or the light one while no view is set (#665).
    private ThemeBrushes Theme => ThemeBrushes.For(Viewer?.ActiveTheme ?? ViewerTheme.Light);

    private string Text(string key, params ReadOnlySpan<object?> arguments) =>
        Viewer is { } view ? view.Text(key, arguments) : ViewerStrings.Resolve(null, key, null, arguments);

    // Labels the commands and the regions in the view's language, and lays them out in its reading direction (#665).
    private void Localize()
    {
        Label(_rotateLeft, "↺", "organizer.rotateLeft");
        Label(_rotateRight, "↻", "organizer.rotateRight");
        Label(_delete, Text("common.delete"), "organizer.delete.name");
        Label(_insertBlank, Text("organizer.insertBlank"), "organizer.insertBlank.name");
        Label(_insertFile, Text("organizer.insertFile"), "organizer.insertFile.name");
        AutomationProperties.SetName(_commands, Text("organizer.commands.name"));
        AutomationProperties.SetName(_grid, Text("organizer.pages.name"));
        AutomationProperties.SetName(this, Text("organizer.name"));
        Label(_dismiss, "✕", "organizer.dismissWarning.name");
        ThemeBrushes theme = Theme;
        _warning.Background = theme.Chrome; // the warning banner in the view's theme (#665)
        _warning.BorderBrush = theme.Accent;
        _warningText.Foreground = theme.ChromeText;
        OnLabelsChanged(null, EventArgs.Empty); // the thumbnails' and gaps' names in the new language
        _commands.FlowDirection = Viewer is IDocumentViewer viewer && viewer.IsRightToLeft() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if (Viewer is { } view)
        {
            ThemeBrushes.For(view.ActiveTheme).Publish(Resources);
        }

        void Label(Button button, string content, string nameKey)
        {
            string name = Text(nameKey);
            button.Content = content;
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
        }
    }

    private static Button CommandButton(string id, Action run)
    {
        var button = new Button();
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, e) =>
        {
            run();
            e.Handled = true;
        };
        return button;
    }

    private string Number(int pageIndex) => (pageIndex + 1).ToString(Viewer is IDocumentViewer viewer ? viewer.Culture : CultureInfo.CurrentUICulture);

    private string LabelOf(int pageIndex) => Organizer?.GetPageLabel(pageIndex) ?? Number(pageIndex);

    private Rect CellBounds(Thumbnail thumbnail) =>
        new(thumbnail.Cell.TranslatePoint(default, _grid), new Size(thumbnail.Cell.ActualWidth, thumbnail.Cell.ActualHeight));

    private Rect FrameBounds(Thumbnail thumbnail) =>
        new(thumbnail.Frame.TranslatePoint(default, _grid), new Size(thumbnail.Frame.ActualWidth, thumbnail.Frame.ActualHeight));

    // The gap new pages go in: after the focused page, or after the last one.
    private int InsertionPoint() =>
        Organizer is not { } organizer ? 0 : organizer.FocusedPage >= 0 && organizer.FocusedPage < organizer.PageCount ? organizer.FocusedPage + 1 : organizer.PageCount;

    private void Attach(PdfView? old, PdfView? view)
    {
        if (old is not null)
        {
            old.StateChanged -= OnViewStateChanged;
            ColorFilterDescriptor.RemoveValueChanged(old, OnColorFilterChanged);
        }

        if (view is not null)
        {
            view.StateChanged += OnViewStateChanged;
            ColorFilterDescriptor.AddValueChanged(view, OnColorFilterChanged);
        }

        Localize();
        Sync();
    }

    private void OnViewStateChanged(object? sender, PdfViewStateChangedEventArgs e) => Sync();

    // Thumbnails are drawn with the session's color filter: a change draws them again, after the view has applied it.
    private void OnColorFilterChanged(object? sender, EventArgs e)
    {
        _generation++; // a thumbnail still on its way has the old colors
        Localize(); // the theme follows dark mode
        foreach (Thumbnail thumbnail in _thumbnails)
        {
            thumbnail.Stale = true;
        }

        Dispatcher.InvokeAsync(() => _ = RenderAsync(), DispatcherPriority.Background);
    }

    // A new document (or none): a new organizer over it, with the view's edit history.
    private void Sync()
    {
        PdfView? view = Viewer;
        DocumentSession? session = view is { State.IsLoading: false } ? view.CurrentSession : null;
        if (ReferenceEquals(session, Organizer?.Session))
        {
            return;
        }

        Bind(session is null ? null : new PageOrganizer(session, view!.Annotations?.History));
    }

    private void Bind(PageOrganizer? organizer)
    {
        Cancel();
        if (Organizer is { } old)
        {
            old.PagesChanged -= OnPagesChanged;
            old.SelectionChanged -= OnSelectionChanged;
            old.LabelsChanged -= OnLabelsChanged;
            old.Warning -= OnWarning;
            old.Dispose();
        }

        Organizer = organizer;
        organizer?.PagesChanged += OnPagesChanged;
        organizer?.SelectionChanged += OnSelectionChanged;
        organizer?.LabelsChanged += OnLabelsChanged;
        organizer?.Warning += OnWarning;
        ShowWarning(null);
        Rebuild(new Thumbnail?[organizer?.PageCount ?? 0]);
        _ = RenderAsync();
    }

    // Pages moved, rotated, came or went: thumbnails follow their pages, and a page whose rotation changed (or that is new) is drawn again.
    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        Cancel();
        var kept = new Thumbnail?[e.PageCount];
        for (int old = 0; old < _thumbnails.Count; old++)
        {
            int index = old < e.OldToNew.Count ? e.OldToNew[old] : -1;
            if ((uint)index < (uint)kept.Length)
            {
                kept[index] = _thumbnails[old];
            }
        }

        DocumentSession session = Organizer!.Session;
        for (int index = 0; index < kept.Length; index++)
        {
            if (kept[index] is { } thumbnail)
            {
                thumbnail.Stale |= !session.TryGetPageMetrics(index, out PageMetrics metrics) || metrics.Rotation != thumbnail.Rotation;
            }
        }

        Rebuild(kept);
        _ = RenderAsync();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        UpdateSelection();
        UpdateCommands();
    }

    // The labels were read (again): every thumbnail and gap shows and names its page by its label.
    private void OnLabelsChanged(object? sender, EventArgs e)
    {
        for (int index = 0; index < _thumbnails.Count; index++)
        {
            _thumbnails[index].SetLabel(LabelOf(index));
        }

        NameGaps();
    }

    private void OnWarning(object? sender, PageOrganizerWarningEventArgs e) => ShowWarning(e.Message);

    private void ShowWarning(string? message)
    {
        _warningText.Text = message ?? string.Empty;
        _warning.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void NameGaps()
    {
        for (int index = 0; index < _gaps.Count; index++)
        {
            string gapName = index < _thumbnails.Count ? Text("organizer.gap.before", LabelOf(index)) : Text("organizer.gap.end");
            AutomationProperties.SetName(_gaps[index], gapName);
            _gaps[index].ToolTip = gapName;
        }
    }

    private void Rebuild(Thumbnail?[] pages)
    {
        _generation++;
        foreach (Thumbnail thumbnail in _thumbnails)
        {
            thumbnail.Cell.Children.Clear();
        }

        _thumbnails.Clear();
        _gaps.Clear();
        _grid.Children.Clear();
        _press = null;
        _dropGap = -1;
        _autoScroll.Stop();
        for (int index = 0; index <= pages.Length; index++)
        {
            int gapIndex = index;
            var gap = new Button
            {
                Content = "+",
                Width = GapWidth,
                Height = ThumbnailHeight,
                Padding = default,
                Background = Brushes.Transparent,
                BorderThickness = default,
            };
            gap.Click += (_, e) =>
            {
                InsertBlank(gapIndex);
                e.Handled = true;
            };
            _gaps.Add(gap);
            if (index == pages.Length)
            {
                _grid.Children.Add(gap);
                break;
            }

            Thumbnail thumbnail = pages[index] ?? new Thumbnail(this);
            thumbnail.Bind(index, LabelOf(index));
            thumbnail.Cell.Children.Add(gap);
            thumbnail.Cell.Children.Add(thumbnail.Frame);
            _thumbnails.Add(thumbnail);
            _grid.Children.Add(thumbnail.Cell);
        }

        NameGaps();
        UpdateSelection();
        UpdateCommands();
    }

    private void UpdateSelection()
    {
        PageOrganizer? organizer = Organizer;
        foreach (Thumbnail thumbnail in _thumbnails)
        {
            bool selected = organizer?.Selected.Contains(thumbnail.PageIndex) == true;
            bool focused = organizer?.FocusedPage == thumbnail.PageIndex;
            thumbnail.Frame.Background = selected ? Theme.FocusTint : Brushes.Transparent;
            thumbnail.Frame.BorderBrush = focused ? Theme.Focus : Brushes.Transparent;
            AutomationProperties.SetHelpText(thumbnail.Frame, selected ? Text("organizer.selected") : string.Empty);
        }
    }

    private void UpdateCommands()
    {
        bool editable = Organizer is { CanEdit: true };
        bool selection = editable && Organizer!.Selected.Count > 0;
        _rotateLeft.IsEnabled = _rotateRight.IsEnabled = _delete.IsEnabled = selection;
        _insertBlank.IsEnabled = _insertFile.IsEnabled = editable;
        foreach (Button gap in _gaps)
        {
            gap.IsEnabled = editable;
        }
    }

    private void ShowDrop(int gap)
    {
        if (gap == _dropGap)
        {
            return;
        }

        if ((uint)_dropGap < (uint)_gaps.Count)
        {
            _gaps[_dropGap].Background = Brushes.Transparent;
        }

        _dropGap = gap;
        if ((uint)gap < (uint)_gaps.Count)
        {
            _gaps[gap].Background = Theme.Focus;
        }
    }

    // ---- Thumbnails ----

    private async Task RenderAsync()
    {
        Cancel();
        if (!IsLoaded || Organizer is not { } organizer || _thumbnails.Count == 0)
        {
            return;
        }

        DocumentSession session = organizer.Session;
        int count = _thumbnails.Count;
        int first = Math.Clamp(organizer.FocusedPage >= 0 ? organizer.FocusedPage : Viewer?.State.PageIndex ?? 0, 0, count - 1);
        int[] order = [.. Enumerable.Range(0, count).Select(n => (first + n) % count).Where(page => _thumbnails[page].Stale)];
        if (order.Length == 0)
        {
            return;
        }

        var work = new CancellationTokenSource();
        _work = work;
        var thumbnails = new PageThumbnails(session, new ThumbnailSurface(this, _generation), new ThumbnailOptions().WithSize(ThumbnailPixels));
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

    private void Apply(int generation, int pageIndex, ImageSource image)
    {
        if (generation != _generation || (uint)pageIndex >= (uint)_thumbnails.Count || Organizer is not { } organizer)
        {
            return;
        }

        Thumbnail thumbnail = _thumbnails[pageIndex];
        thumbnail.Rotation = organizer.Session.TryGetPageMetrics(pageIndex, out PageMetrics metrics) ? metrics.Rotation : -1;
        thumbnail.Image.Source = image;
        thumbnail.Stale = false;
    }

    /// <summary>Turns each finished thumbnail (on a worker in a background session) into a frozen bitmap and hands it to the UI thread.</summary>
    private sealed class ThumbnailSurface(PdfPageOrganizer owner, int generation) : IRenderSurface
    {
        public void Present(Tile tile, TileBitmap pixels)
        {
            if (pixels.Width <= 0 || pixels.Height <= 0)
            {
                return;
            }

            var image = (ImageSource)FrameRenderer.CreateImage(pixels);
            int page = tile.PageIndex;
            if (owner.Dispatcher.CheckAccess())
            {
                owner.Apply(generation, page, image);
            }
            else
            {
                owner.Dispatcher.InvokeAsync(() => owner.Apply(generation, page, image));
            }
        }
    }

    private sealed class Press(int page, Point start, bool deferred)
    {
        public int Page { get; } = page;

        public Point Start { get; } = start;

        public bool Deferred { get; } = deferred;

        public bool Dragging { get; set; }
    }

    /// <summary>One page of the grid: its "+" gap and its thumbnail (the image, the page number, the rotate button shown on hover).</summary>
    private sealed class Thumbnail
    {
        private readonly TextBlock _label = new() { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };

        private readonly PdfPageOrganizer _owner;

        public Thumbnail(PdfPageOrganizer owner)
        {
            _owner = owner;
            Image = new Image { Width = ThumbnailWidth - 12, Height = ThumbnailHeight - 32, Stretch = Stretch.Uniform };
            var placeholder = new Border { Background = owner.Theme.Background, Child = Image, HorizontalAlignment = HorizontalAlignment.Center };
            Rotate = new Button
            {
                Content = "↻",
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(2),
                ToolTip = owner.Text("organizer.rotate.toolTip"),
            };
            Rotate.Click += (_, e) =>
            {
                if (owner.Organizer is { CanEdit: true } organizer)
                {
                    organizer.Rotate([PageIndex], 1);
                }

                e.Handled = true;
            };
            var stack = new StackPanel { Children = { placeholder, _label } };
            var layers = new Grid { Children = { stack, Rotate } };
            Frame = new Border
            {
                Width = ThumbnailWidth,
                Height = ThumbnailHeight,
                Padding = new Thickness(4),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(4),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                Child = layers,
            };
            Frame.MouseEnter += (_, _) => Rotate.Visibility = Visibility.Visible;
            Frame.MouseLeave += (_, _) => Rotate.Visibility = Visibility.Collapsed;
            Frame.MouseLeftButtonDown += (_, e) =>
            {
                owner.Focus();
                owner.PressThumbnail(PageIndex, e.GetPosition(owner._grid), Keyboard.Modifiers);
                Frame.CaptureMouse();
                e.Handled = true;
            };
            Frame.MouseMove += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    owner.DragThumbnail(e.GetPosition(owner._grid));
                }
            };
            Frame.MouseLeftButtonUp += (_, e) =>
            {
                owner.ReleaseThumbnail(e.GetPosition(owner._grid));
                Frame.ReleaseMouseCapture();
                e.Handled = true;
            };
            Frame.LostMouseCapture += (_, _) =>
            {
                owner._autoScroll.Stop();
                owner.ShowDrop(-1);
            };
        }

        public StackPanel Cell { get; } = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };

        public Border Frame { get; }

        public Image Image { get; }

        public Button Rotate { get; }

        public int PageIndex { get; private set; }

        public string Label => _label.Text;

        /// <summary>Gets or sets whether the image is missing or out of date (a placeholder until the page is drawn again).</summary>
        public bool Stale { get; set; } = true;

        /// <summary>Gets or sets the page's rotation when its image was drawn.</summary>
        public int Rotation { get; set; } = -1;

        public void Bind(int pageIndex, string label)
        {
            PageIndex = pageIndex;
            SetLabel(label);
            Rotate.Visibility = Visibility.Collapsed;
        }

        public void SetLabel(string label)
        {
            _label.Text = label;
            AutomationProperties.SetName(Frame, _owner.Text("a11y.page", label));
            AutomationProperties.SetName(Rotate, _owner.Text("organizer.rotatePage.name", label));
        }
    }
}
