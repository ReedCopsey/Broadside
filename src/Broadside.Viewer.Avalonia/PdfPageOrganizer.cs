using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Broadside.Rendering;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;
using PixelSize = Avalonia.PixelSize;
using TileBitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Avalonia;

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
/// A click selects a page, Ctrl or Cmd with a click adds or removes one, Shift with a click selects a range. The arrow keys, Home and
/// End move the selection (with Shift they extend it), Ctrl or Cmd with an arrow key moves the selected pages, Delete and Backspace
/// delete them (<see cref="PageOrganizer.HandleKey"/>). Dragging a thumbnail moves the selected pages to the gap under the pointer.
/// Hovering a thumbnail shows its rotate button; the "+" between thumbnails inserts a blank page there. "Insert from file" raises
/// <see cref="OpenRequested"/> for the app to supply the file. Dragging near the top or bottom edge scrolls the grid. Each thumbnail
/// shows its page label (ISO 32000-2 §12.4.2). A change the organizer warns of (<see cref="PageOrganizer.Warning"/>: it invalidates
/// the document's signatures, or deletes pages of a tagged document) shows its message above the grid until it is dismissed.
/// </para>
/// <para>
/// The thumbnails come from <see cref="PageThumbnails"/> (each page replayed from the session's shared display-list cache, after the
/// view's own tiles), are drawn only while the control is in a visual tree, and are drawn again for the pages a change touched; a page
/// that only moved keeps its thumbnail.
/// </para>
/// </remarks>
public sealed class PdfPageOrganizer : UserControl, IDisposable
{
    /// <summary>The <see cref="Viewer"/> property.</summary>
    public static readonly StyledProperty<PdfView?> ViewerProperty = AvaloniaProperty.Register<PdfPageOrganizer, PdfView?>(nameof(Viewer));

    private const int ThumbnailPixels = 160;
    private const double ThumbnailWidth = 120;
    private const double ThumbnailHeight = 150;
    private const double GapWidth = 18;
    private const double DragThreshold = 4;
    private static readonly Vector Dpi = new(96, 96);

    private readonly WrapPanel _grid = new() { Orientation = Orientation.Horizontal };

    // The theme's brushes (#665), recolored in place when the view's theme changes: the selection is the focus color, faint.
    private readonly SolidColorBrush _selectedBrush = new(Color.FromUInt32(ViewerTheme.WithAlpha(ViewerTheme.Light.Focus, 0x40)));
    private readonly SolidColorBrush _focusBrush = new(Color.FromUInt32(ViewerTheme.Light.Focus));
    private readonly SolidColorBrush _placeholderBrush = new(Color.FromUInt32(ViewerTheme.Light.Background));
    private readonly StackPanel _commands;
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
    private bool _attached;
    private Press? _press;
    private int _dropGap = -1;
    private Point _dragPoint; // the pointer during a drag, in the scroll viewer's coordinates

    /// <summary>Creates the organizer; set <see cref="Viewer"/> to the view whose document it organizes.</summary>
    public PdfPageOrganizer()
    {
        Focusable = true;
        _rotateLeft = CommandButton("↺", "organizer.rotate-left", () => RotateSelected(-1));
        _rotateRight = CommandButton("↻", "organizer.rotate-right", () => RotateSelected(1));
        _delete = CommandButton(string.Empty, "organizer.delete", () => DeleteSelected());
        _insertBlank = CommandButton(string.Empty, "organizer.insert-blank", () => InsertBlank(InsertionPoint()));
        _insertFile = CommandButton(string.Empty, "organizer.insert-file", () => _ = InsertFromFileAsync(InsertionPoint()));
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(4) };
        _commands = commands;
        commands.Children.AddRange([_rotateLeft, _rotateRight, _delete, _insertBlank, _insertFile]);
        AutomationProperties.SetControlTypeOverride(commands, global::Avalonia.Automation.Peers.AutomationControlType.ToolBar);
        DockPanel.SetDock(commands, Dock.Top);
        _scroll = new ScrollViewer { Content = _grid, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        _dismiss = CommandButton("✕", "organizer.dismiss-warning", () => ShowWarning(null));
        DockPanel.SetDock(_dismiss, Dock.Right);
        _warning = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 4),
            Margin = new Thickness(4, 0, 4, 4),
            IsVisible = false,
            Child = new DockPanel { Children = { _dismiss, _warningText } },
        };
        DockPanel.SetDock(_warning, Dock.Top);
        _autoScroll.Tick += (_, _) => AutoScrollTick();
        var root = new DockPanel();
        root.Children.Add(commands);
        root.Children.Add(_warning);
        root.Children.Add(_scroll);
        Content = root;
        Localize();
        UpdateCommands();
    }

    /// <summary>Raised by <see cref="InsertFromFileAsync"/> for the app to supply the file to insert: set <see cref="PageOpenRequestedEventArgs.File"/>.</summary>
    public event EventHandler<PageOpenRequestedEventArgs>? OpenRequested;

    /// <summary>Gets or sets the view whose document the organizer shows and edits.</summary>
    public PdfView? Viewer
    {
        get => GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>Gets the page organizer of the view's open document, or <see langword="null"/> while no document is open.</summary>
    public PageOrganizer? Organizer { get; private set; }

    internal IReadOnlyList<Border> Thumbnails => [.. _thumbnails.Select(thumbnail => thumbnail.Frame)];

    internal IReadOnlyList<Button> Gaps => _gaps;

    internal IReadOnlyList<Button> RotateButtons => [.. _thumbnails.Select(thumbnail => thumbnail.Rotate)];

    internal int RenderedCount => _thumbnails.Count(thumbnail => thumbnail.Image.Source is not null && !thumbnail.Stale);

    internal int DropGap => _dropGap;

    internal IReadOnlyList<string?> Labels => [.. _thumbnails.Select(thumbnail => thumbnail.Label)];

    /// <summary>Gets the warning shown above the grid, or <see langword="null"/>.</summary>
    internal string? WarningText => _warning.IsVisible ? _warningText.Text : null;

    internal ScrollViewer Scroller => _scroll;

    internal bool AutoScrolling => _autoScroll.IsEnabled;

    /// <summary>Gets how many thumbnails a row of the grid shows, as the up and down keys step.</summary>
    internal int Columns
    {
        get
        {
            if (_thumbnails.Count == 0 || _thumbnails[0].Cell.Bounds.Width <= 0)
            {
                return Math.Max(1, (int)(_grid.Bounds.Width / (ThumbnailWidth + GapWidth + 4)));
            }

            double top = _thumbnails[0].Cell.Bounds.Top;
            return Math.Max(1, _thumbnails.TakeWhile(thumbnail => Math.Abs(thumbnail.Cell.Bounds.Top - top) < 0.5).Count());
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

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == ViewerProperty)
        {
            if (change.OldValue is PdfView old)
            {
                old.StateChanged -= OnViewStateChanged;
                old.PropertyChanged -= OnViewPropertyChanged;
            }

            if (change.NewValue is PdfView view)
            {
                view.StateChanged += OnViewStateChanged;
                view.PropertyChanged += OnViewPropertyChanged;
            }

            Localize();
            Sync();
        }
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _ = RenderAsync();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Cancel();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Handled || Organizer is not { } organizer)
        {
            return;
        }

        InputKey key = e.Key switch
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
        if (key != InputKey.None && organizer.HandleKey(key, ModifiersOf(e.KeyModifiers), Columns))
        {
            e.Handled = true;
        }
    }

    private static InputModifiers ModifiersOf(AvaloniaKeyModifiers modifiers)
    {
        InputModifiers result = InputModifiers.None;
        result |= (modifiers & AvaloniaKeyModifiers.Shift) != 0 ? InputModifiers.Shift : InputModifiers.None;
        result |= (modifiers & AvaloniaKeyModifiers.Control) != 0 ? InputModifiers.Control : InputModifiers.None;
        result |= (modifiers & AvaloniaKeyModifiers.Alt) != 0 ? InputModifiers.Alt : InputModifiers.None;
        result |= (modifiers & AvaloniaKeyModifiers.Meta) != 0 ? InputModifiers.Meta : InputModifiers.None;
        return result;
    }

    private static Button CommandButton(string text, string id, Action run)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, e) =>
        {
            run();
            e.Handled = true;
        };
        return button;
    }

    private string Number(int pageIndex) => (pageIndex + 1).ToString(Viewer is IDocumentViewer viewer ? viewer.Culture : CultureInfo.CurrentCulture);

    // The organizer's text (#665), in the bound view's table and culture.
    private string Text(string key, params ReadOnlySpan<object?> arguments) => ShellText.Get(Viewer, key, arguments);

    private static void SetName(Control control, string name)
    {
        ToolTip.SetTip(control, name);
        AutomationProperties.SetName(control, name);
    }

    // Names the commands and pages in the view's language, lays the chrome out in its direction and colors it with its theme (#665).
    private void Localize()
    {
        SetName(_rotateLeft, Text("organizer.rotateLeft"));
        SetName(_rotateRight, Text("organizer.rotateRight"));
        _delete.Content = Text("common.delete");
        SetName(_delete, Text("organizer.delete.name"));
        _insertBlank.Content = Text("organizer.insertBlank");
        SetName(_insertBlank, Text("organizer.insertBlank.name"));
        _insertFile.Content = Text("organizer.insertFile");
        SetName(_insertFile, Text("organizer.insertFile.name"));
        AutomationProperties.SetName(_commands, Text("organizer.commands.name"));
        AutomationProperties.SetName(_grid, Text("organizer.pages.name"));
        AutomationProperties.SetName(this, Text("organizer.name"));
        _commands.FlowDirection = ShellText.IsRightToLeft(Viewer) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ViewerTheme theme = ViewerThemeKeys.Resolve(Viewer?.Options?.Theme, Viewer);
        _selectedBrush.Color = Color.FromUInt32(ViewerTheme.WithAlpha(theme.Focus, 0x40));
        _focusBrush.Color = Color.FromUInt32(theme.Focus);
        _placeholderBrush.Color = Color.FromUInt32(theme.Background);
        _warning.Background = new SolidColorBrush(Color.FromUInt32(theme.Chrome)); // the warning banner in the view's theme
        _warning.BorderBrush = new SolidColorBrush(Color.FromUInt32(theme.Accent));
        _warningText.Foreground = new SolidColorBrush(Color.FromUInt32(theme.ChromeText));
        SetName(_dismiss, Text("organizer.dismissWarning.name"));
        OnLabelsChanged(null, EventArgs.Empty); // the thumbnails' and gaps' names in the new language
        ThemeResources.Apply(Resources, theme);
    }

    private string LabelOf(int pageIndex) => Organizer?.GetPageLabel(pageIndex) ?? Number(pageIndex);

    // The gap new pages go in: after the focused page, or after the last one.
    private int InsertionPoint() =>
        Organizer is not { } organizer ? 0 : organizer.FocusedPage >= 0 && organizer.FocusedPage < organizer.PageCount ? organizer.FocusedPage + 1 : organizer.PageCount;

    private void OnViewStateChanged(object? sender, PdfViewStateChangedEventArgs e) => Sync();

    // Thumbnails are drawn with the session's color filter: a change draws them again, after the view has applied it.
    private void OnViewPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == PdfView.ColorFilterProperty)
        {
            _generation++; // a thumbnail still on its way has the old colors
            foreach (Thumbnail thumbnail in _thumbnails)
            {
                thumbnail.Stale = true;
            }

            Dispatcher.UIThread.Post(() => _ = RenderAsync());
        }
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
        foreach (Thumbnail thumbnail in _thumbnails)
        {
            thumbnail.Dispose();
        }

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
            else
            {
                _thumbnails[old].Dispose();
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
        _warningText.Text = message;
        _warning.IsVisible = message is not null;
    }

    private void NameGaps()
    {
        for (int index = 0; index < _gaps.Count; index++)
        {
            string gapName = index < _thumbnails.Count ? Text("organizer.gap.before", LabelOf(index)) : Text("organizer.gap.end");
            AutomationProperties.SetName(_gaps[index], gapName);
            ToolTip.SetTip(_gaps[index], gapName);
        }
    }

    private void Rebuild(Thumbnail?[] pages)
    {
        _generation++;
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
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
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

            Thumbnail thumbnail = pages[index] ?? new Thumbnail();
            thumbnail.Bind(this, index, LabelOf(index));
            thumbnail.Cell.Children.Clear();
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
            thumbnail.Frame.Background = selected ? _selectedBrush : Brushes.Transparent;
            thumbnail.Frame.BorderBrush = focused ? _focusBrush : Brushes.Transparent;
            AutomationProperties.SetHelpText(thumbnail.Frame, selected ? Text("organizer.selected") : null);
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

    // ---- Pointer: selection and drag reorder ----

    private void OnThumbnailPressed(Thumbnail thumbnail, PointerPressedEventArgs e)
    {
        if (Organizer is not { } organizer || !e.GetCurrentPoint(thumbnail.Frame).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        AvaloniaKeyModifiers keys = e.KeyModifiers;
        bool extend = (keys & (AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Meta)) != 0;
        bool range = (keys & AvaloniaKeyModifiers.Shift) != 0;
        int page = thumbnail.PageIndex;
        bool deferred = !extend && !range && organizer.Selected.Contains(page);
        if (!deferred)
        {
            organizer.Select(page, extend, range);
        }

        _press = new Press(page, e.GetPosition(_grid), deferred);
        e.Pointer.Capture(thumbnail.Frame);
        e.Handled = true;
    }

    private void OnThumbnailMoved(PointerEventArgs e)
    {
        if (_press is not { } press)
        {
            return;
        }

        Point at = e.GetPosition(_grid);
        if (!press.Dragging && Math.Abs(at.X - press.Start.X) < DragThreshold && Math.Abs(at.Y - press.Start.Y) < DragThreshold)
        {
            return;
        }

        press.Dragging = true;
        ShowDrop(GapAt(at));
        _dragPoint = e.GetPosition(_scroll);
        if (!_autoScroll.IsEnabled && PageOrganizer.GetAutoScrollStep(_dragPoint.Y, _scroll.Viewport.Height) != 0)
        {
            _autoScroll.Start();
        }

        e.Handled = true;
    }

    /// <summary>
    /// One step of the scrolling a drag near the top or bottom edge does (the timer runs it while the pointer stays there): scrolls the
    /// grid, then shows the gap now under the pointer. Stops the timer once the pointer leaves the edge or the drag ends.
    /// </summary>
    /// <returns>Whether the grid scrolled.</returns>
    internal bool AutoScrollTick()
    {
        double step = _press is { Dragging: true } ? PageOrganizer.GetAutoScrollStep(_dragPoint.Y, _scroll.Viewport.Height) : 0;
        double top = Math.Clamp(_scroll.Offset.Y + step, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height));
        if (step == 0 || top == _scroll.Offset.Y)
        {
            _autoScroll.Stop();
            return false;
        }

        _scroll.Offset = _scroll.Offset.WithY(top);
        ShowDrop(GapAt(new Point(_dragPoint.X + _scroll.Offset.X, _dragPoint.Y + top))); // the grid is the scroll viewer's content
        return true;
    }

    private void OnThumbnailReleased(PointerReleasedEventArgs e)
    {
        if (_press is not { } press)
        {
            return;
        }

        _press = null;
        _autoScroll.Stop();
        e.Pointer.Capture(null);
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
                organizer.Move(pages, GapAt(e.GetPosition(_grid)));
            }
        }
        else if (press.Deferred)
        {
            organizer.Select(press.Page);
        }

        e.Handled = true;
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
        Thumbnail nearest = _thumbnails.MinBy(thumbnail => Distance(thumbnail.Cell.Bounds))!;
        double rowTop = nearest.Cell.Bounds.Top;
        int last = -1;
        foreach (Thumbnail thumbnail in _thumbnails)
        {
            if (Math.Abs(thumbnail.Cell.Bounds.Top - rowTop) >= 0.5)
            {
                continue;
            }

            Rect frame = thumbnail.Frame.Bounds.Translate(thumbnail.Cell.Bounds.Position);
            if (point.X < frame.Center.X)
            {
                return thumbnail.PageIndex;
            }

            last = thumbnail.PageIndex;
        }

        return last + 1;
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
            _gaps[gap].Background = _focusBrush;
        }
    }

    // ---- Thumbnails ----

    private async Task RenderAsync()
    {
        Cancel();
        if (!_attached || Organizer is not { } organizer || _thumbnails.Count == 0)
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

    private void Apply(int generation, int pageIndex, WriteableBitmap image)
    {
        if (generation != _generation || (uint)pageIndex >= (uint)_thumbnails.Count || Organizer is not { } organizer)
        {
            image.Dispose();
            return;
        }

        Thumbnail thumbnail = _thumbnails[pageIndex];
        thumbnail.Rotation = organizer.Session.TryGetPageMetrics(pageIndex, out PageMetrics metrics) ? metrics.Rotation : -1;
        thumbnail.SetImage(image);
    }

    /// <summary>Copies each finished thumbnail (on a worker in a background session) into a bitmap and hands it to the UI thread.</summary>
    private sealed class ThumbnailSurface(PdfPageOrganizer owner, int generation) : IRenderSurface
    {
        public unsafe void Present(Tile tile, TileBitmap pixels)
        {
            if (pixels.Width <= 0 || pixels.Height <= 0)
            {
                return;
            }

#pragma warning disable CA2000 // the thumbnail owns the bitmap (Apply disposes one it does not take)
            var image = new WriteableBitmap(new PixelSize(pixels.Width, pixels.Height), Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
#pragma warning restore CA2000
            using (ILockedFramebuffer target = image.Lock())
            {
                int rowBytes = pixels.Width * 4;
                for (int y = 0; y < pixels.Height; y++)
                {
                    pixels.GetRow(y)[..rowBytes].CopyTo(new Span<byte>((byte*)target.Address + ((long)y * target.RowBytes), rowBytes));
                }
            }

            int page = tile.PageIndex;
            if (Dispatcher.UIThread.CheckAccess())
            {
                owner.Apply(generation, page, image);
            }
            else
            {
                Dispatcher.UIThread.Post(() => owner.Apply(generation, page, image));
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
    private sealed class Thumbnail : IDisposable
    {
        private readonly TextBlock _label = new() { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };
        private readonly Border _placeholder;
        private PdfPageOrganizer? _owner;

        public Thumbnail()
        {
            Image = new Image { Width = ThumbnailWidth - 8, Height = ThumbnailHeight - 28, Stretch = Stretch.Uniform };
            _placeholder = new Border { Child = Image, HorizontalAlignment = HorizontalAlignment.Center };
            Rotate = new Button { Content = "↻", IsVisible = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2) };
            Rotate.Click += (_, e) =>
            {
                if (_owner?.Organizer is { CanEdit: true } organizer)
                {
                    organizer.Rotate([PageIndex], 1);
                }

                e.Handled = true;
            };
            var stack = new StackPanel { Spacing = 2, Children = { _placeholder, _label } };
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
            Frame.PointerEntered += (_, _) => Rotate.IsVisible = true;
            Frame.PointerExited += (_, _) => Rotate.IsVisible = false;
            Frame.PointerPressed += (_, e) => _owner?.OnThumbnailPressed(this, e);
            Frame.PointerMoved += (_, e) => _owner?.OnThumbnailMoved(e);
            Frame.PointerReleased += (_, e) => _owner?.OnThumbnailReleased(e);
            Frame.PointerCaptureLost += (_, _) =>
            {
                _owner?._autoScroll.Stop();
                _owner?.ShowDrop(-1);
            };
        }

        public StackPanel Cell { get; } = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };

        public Border Frame { get; }

        public Image Image { get; }

        public Button Rotate { get; }

        public int PageIndex { get; private set; }

        public string? Label => _label.Text;

        /// <summary>Gets or sets whether the image is missing or out of date (a placeholder until the page is drawn again).</summary>
        public bool Stale { get; set; } = true;

        /// <summary>Gets or sets the page's rotation when its image was drawn.</summary>
        public int Rotation { get; set; } = -1;

        public void Bind(PdfPageOrganizer owner, int pageIndex, string label)
        {
            _owner = owner;
            PageIndex = pageIndex;
            _placeholder.Background = owner._placeholderBrush;
            ToolTip.SetTip(Rotate, owner.Text("organizer.rotate.toolTip"));
            SetLabel(label);
            Rotate.IsVisible = false;
        }

        public void SetLabel(string label)
        {
            _label.Text = label;
            AutomationProperties.SetName(Frame, Text("organizer.page.name", label));
            AutomationProperties.SetName(Rotate, Text("organizer.rotatePage.name", label));
        }

        private string Text(string key, string argument) =>
            _owner is { } owner ? owner.Text(key, argument) : ViewerStrings.Resolve(null, key, null, argument);

        public void SetImage(WriteableBitmap image)
        {
            (Image.Source as IDisposable)?.Dispose();
            Image.Source = image;
            Stale = false;
        }

        public void Dispose()
        {
            _owner = null;
            (Image.Source as IDisposable)?.Dispose();
            Image.Source = null;
        }
    }
}
