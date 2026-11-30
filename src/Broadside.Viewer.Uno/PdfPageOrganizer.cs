using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Broadside.Rendering;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;

namespace Broadside.Viewer.Uno;

/// <summary>
/// A page organizer for a <see cref="PdfView"/>'s document: its pages as a grid of thumbnails, where pages are selected, dragged to a
/// new place, rotated, deleted and inserted, each edit one undoable step in the view's edit history (Ctrl+Z in the view, or here,
/// undoes it). The edits go through a <see cref="PageOrganizer"/> (<see cref="Organizer"/>) and the view lays its pages out again
/// after each.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.7.3 (the page tree: pages are moved, removed and inserted in it) and §7.7.3.3, Table 31 (<c>Rotate</c>). Issue #654.
/// </para>
/// <para>
/// A click selects a page, Ctrl or Cmd with a click adds it to the selection or takes it out, Shift with a click selects a range.
/// Dragging a thumbnail moves the selected pages (or the page dragged, when it is not selected) to the gap under the pointer. The
/// keyboard is <see cref="PageOrganizer.HandleKey"/>'s: arrows move the selection (Shift extends it), Ctrl or Cmd with an arrow moves
/// the selected pages, Delete removes them. A thumbnail shows a rotate button under the pointer, a "+" between thumbnails inserts a
/// blank page there, and the command row rotates, deletes and inserts. "Insert from file" asks the app for the file through
/// <see cref="OpenRequested"/>: the control has no file picker of its own.
/// </para>
/// <para>
/// Thumbnails are drawn by the viewer core's <see cref="PageThumbnails"/> from the display lists the view caches, for the rows on
/// screen, after the view's own tiles; a page that only moved keeps its thumbnail.
/// </para>
/// </remarks>
#pragma warning disable CA1001 // the token source is canceled and disposed when rendering ends; Uno elements are not disposed by their owners
#pragma warning disable CA1010 // Uno's UIElement enumerates its children; the organizer adds no collection of its own
public sealed partial class PdfPageOrganizer : UserControl
#pragma warning restore CA1010
#pragma warning restore CA1001
{
    /// <summary>Identifies the <see cref="Viewer"/> property.</summary>
    public static readonly DependencyProperty ViewerProperty =
        DependencyProperty.Register(nameof(Viewer), typeof(PdfView), typeof(PdfPageOrganizer), new PropertyMetadata(null, (d, e) => ((PdfPageOrganizer)d).Attach((PdfView?)e.OldValue, (PdfView?)e.NewValue)));

    private const int ThumbnailPixels = 240;
    private const double DragThreshold = 6;
    private static readonly SolidColorBrush ClearBrush = new(FrameView.ToColor(0x00000000));

    // The theme's brushes (#665), recolored in place when the view's theme changes.
    private readonly SolidColorBrush _accentBrush = new(FrameView.ToColor(ViewerTheme.Light.Accent));
    private readonly SolidColorBrush _selectionBrush = new(FrameView.ToColor(ViewerTheme.Light.Selection));
    private readonly SolidColorBrush _paperBrush = new(FrameView.ToColor(ViewerTheme.Light.Paper));

    private readonly OrganizerGrid _grid = new(132, 184, 24, 24);
    private readonly ScrollViewer _scroller;
    private readonly Canvas _canvas = new() { Background = ClearBrush };
    private readonly Rectangle _dropIndicator = new() { Width = 4, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly List<Cell> _cells = [];
    private readonly List<Button> _gapButtons = [];
    private readonly Button _rotateLeft;
    private readonly Button _rotateRight;
    private readonly Button _delete;
    private readonly Button _insertBlank;
    private readonly Button _insertFile;
    private readonly StackPanel _commands;
    private ImageSource?[] _images = [];
    private DocumentSession? _session;
    private CancellationTokenSource? _work;
    private (int First, int Count) _rendering;
    private bool _onScreen;
    private InputModifiers _modifiers;
    private bool _pressing;
    private bool _dragging;
    private bool _collapseOnRelease;
    private int _pressPage = -1;
    private Point _pressPoint;

    /// <summary>Creates the organizer; set <see cref="Viewer"/> to the view whose pages it organizes.</summary>
    public PdfPageOrganizer()
    {
        _dropIndicator.Fill = _accentBrush;
        _rotateLeft = CommandButton("↺", "organizer-rotate-left", () => RotateSelected(-1));
        _rotateRight = CommandButton("↻", "organizer-rotate-right", () => RotateSelected(1));
        _delete = CommandButton(string.Empty, "organizer-delete", () => DeleteSelected());
        _insertBlank = CommandButton(string.Empty, "organizer-insert-blank", () => InsertBlank(InsertionIndex()));
        _insertFile = CommandButton(string.Empty, "organizer-insert-file", () => _ = InsertFromFileSafelyAsync(InsertionIndex()));
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Padding = new Thickness(4) };
        foreach (Button button in (Button[])[_rotateLeft, _rotateRight, _delete, _insertBlank, _insertFile])
        {
            commands.Children.Add(button);
        }

        _commands = commands;
        _canvas.Children.Add(_dropIndicator);
        _scroller = new ScrollViewer
        {
            Content = _canvas,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var root = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = new GridLength(1, GridUnitType.Star) } } };
        root.Children.Add(commands);
        Grid.SetRow(_scroller, 1);
        root.Children.Add(_scroller);
        Content = root;
        IsTabStop = true;
        Localize();

        _canvas.PointerPressed += OnPointerPressed;
        _canvas.PointerMoved += OnPointerMoved;
        _canvas.PointerReleased += OnPointerReleased;
        _canvas.PointerCanceled += OnPointerCanceled;
        _canvas.PointerCaptureLost += OnPointerCanceled;
        _scroller.SizeChanged += (_, _) => Relayout();
        _scroller.ViewChanged += (_, _) => RenderVisible();
        Loaded += (_, _) =>
        {
            _onScreen = true;
            Relayout();
        };
        Unloaded += (_, _) =>
        {
            _onScreen = false;
            Cancel();
        };
        UpdateCommands();
    }

    /// <summary>
    /// Raised by <see cref="InsertFromFileAsync"/> to ask the app for the file to insert: set <see cref="PageOpenRequestedEventArgs.File"/>
    /// to a task that gives the file's stream (from the app's file picker), or <see langword="null"/> when the user canceled.
    /// </summary>
    public event EventHandler<PageOpenRequestedEventArgs>? OpenRequested;

    /// <summary>Gets or sets the view whose document's pages the organizer shows and edits.</summary>
    public PdfView? Viewer
    {
        get => (PdfView?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>
    /// Gets the model the organizer edits the pages through: its selection, its operations and its events. Created for each document
    /// the view shows (with the view's edit history, so the view's undo undoes the organizer's edits), <see langword="null"/> without one.
    /// </summary>
    public PageOrganizer? Organizer { get; private set; }

    /// <summary>Rotates the selected pages, as the rotate commands do.</summary>
    /// <param name="quarterTurns">Quarter turns clockwise: 1 turns the pages 90 degrees clockwise, -1 counterclockwise.</param>
    /// <remarks>ISO 32000-2 §7.7.3.3, Table 31 (<c>Rotate</c>).</remarks>
    /// <returns>Whether pages were rotated: <see langword="false"/> when none is selected or the change was refused.</returns>
    public bool RotateSelected(int quarterTurns) =>
        Organizer is { Selected.Count: > 0 } organizer && organizer.Rotate([.. organizer.Selected.Order()], quarterTurns);

    /// <summary>Deletes the selected pages, as the delete command and the Delete key do; a document keeps at least one page.</summary>
    /// <remarks>ISO 32000-2 §7.7.3.</remarks>
    /// <returns>Whether pages were deleted: <see langword="false"/> when none is selected, every page is, or the change was refused.</returns>
    public bool DeleteSelected() =>
        Organizer is { Selected.Count: > 0 } organizer && organizer.Delete([.. organizer.Selected.Order()]);

    /// <summary>Inserts a blank page the size of the page before it, as a "+" between thumbnails does.</summary>
    /// <param name="atIndex">The new page's index: 0 before the first page, the page count after the last.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="atIndex"/> is negative or greater than the page count.</exception>
    /// <returns>The new page's index, or -1 when no document is open or the change was refused.</returns>
    /// <remarks>ISO 32000-2 §7.7.3.3.</remarks>
    public int InsertBlank(int atIndex) => Organizer?.InsertBlank(atIndex) ?? -1;

    /// <summary>
    /// Inserts every page of a PDF file the app gives: raises <see cref="OpenRequested"/>, awaits the file's stream, inserts its pages
    /// with <see cref="PageOrganizer.InsertFileAsync"/> and disposes the stream. Nothing is inserted when the app gives no stream.
    /// </summary>
    /// <param name="atIndex">Where the first page goes: 0 before the first page, the page count after the last.</param>
    /// <param name="cancellationToken">Cancels reading the file the app gave.</param>
    /// <returns>A task that completes once the pages are inserted, or nothing was.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="atIndex"/> is negative or greater than the page count.</exception>
    /// <remarks>ISO 32000-2 §7.5 and §7.7.3.</remarks>
    public async Task InsertFromFileAsync(int atIndex, CancellationToken cancellationToken = default)
    {
        if (Organizer is not { CanEdit: true } organizer)
        {
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(atIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(atIndex, organizer.PageCount);
        var request = new PageOpenRequestedEventArgs(atIndex);
        OpenRequested?.Invoke(this, request);
        if (request.File is not { } file || await file.ConfigureAwait(true) is not { } stream)
        {
            return;
        }

        await using (stream.ConfigureAwait(true))
        {
            if (ReferenceEquals(organizer, Organizer) && organizer.CanEdit)
            {
                await organizer.InsertFileAsync(stream, Math.Min(atIndex, organizer.PageCount), cancellationToken).ConfigureAwait(true);
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (TrackModifier(e.Key, true) || Organizer is not { } organizer)
        {
            return;
        }

        bool command = (_modifiers & (InputModifiers.Control | InputModifiers.Meta)) != 0;
        if (command && e.Key is VirtualKey.Z or VirtualKey.Y && Viewer?.Annotations?.History is { } history)
        {
            bool redo = e.Key == VirtualKey.Y || (_modifiers & InputModifiers.Shift) != 0;
            e.Handled = redo ? history.Redo() : history.Undo();
            return;
        }

        InputKey key = e.Key switch
        {
            VirtualKey.Left => InputKey.ArrowLeft,
            VirtualKey.Right => InputKey.ArrowRight,
            VirtualKey.Up => InputKey.ArrowUp,
            VirtualKey.Down => InputKey.ArrowDown,
            VirtualKey.Home => InputKey.Home,
            VirtualKey.End => InputKey.End,
            VirtualKey.Delete => InputKey.Delete,
            VirtualKey.Back => InputKey.Backspace,
            _ => InputKey.None,
        };
        if (key != InputKey.None && organizer.HandleKey(key, _modifiers, _grid.Columns))
        {
            e.Handled = true;
            ScrollIntoView(organizer.FocusedPage);
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyUp(KeyRoutedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyUp(e);
        TrackModifier(e.Key, false);
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        _modifiers = InputModifiers.None;
    }

    private static Button CommandButton(string content, string id, Action click)
    {
        var button = new Button { Content = content, Padding = new Thickness(8, 4, 8, 4) };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        return button;
    }

    // The organizer's text (#665), in the bound view's table and culture.
    private string Text(string key, params ReadOnlySpan<object?> arguments) => ShellText.Get(Viewer, key, arguments);

    private static void SetName(Button button, string name)
    {
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
    }

    // Names the commands and pages in the view's language, lays the chrome out in its direction and colors it with its theme (#665).
    private void Localize()
    {
        SetName(_rotateLeft, Text("organizer.rotateLeft"));
        SetName(_rotateRight, Text("organizer.rotateRight"));
        _delete.Content = Text("common.delete");
        SetName(_delete, Text("organizer.delete.name"));
        _insertBlank.Content = Text("organizer.insertBlank.plus");
        SetName(_insertBlank, Text("organizer.insertBlank.name"));
        _insertFile.Content = Text("organizer.insertFile.short");
        SetName(_insertFile, Text("organizer.insertFile.name"));
        AutomationProperties.SetName(_commands, Text("organizer.commands.name"));
        AutomationProperties.SetName(_canvas, Text("organizer.pages.name"));
        AutomationProperties.SetName(this, Text("organizer.name"));
        _commands.FlowDirection = ShellText.IsRightToLeft(Viewer) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ViewerTheme theme = ViewerThemeKeys.Resolve(Viewer?.Options?.Theme, Viewer);
        _accentBrush.Color = FrameView.ToColor(theme.Accent);
        _selectionBrush.Color = FrameView.ToColor(theme.Selection);
        _paperBrush.Color = FrameView.ToColor(theme.Paper);
        ThemeResources.Apply(Resources, theme);
        foreach (Cell cell in _cells)
        {
            cell.Localize(this);
        }
    }

    private static InputModifiers ModifiersOf(VirtualKeyModifiers keys) =>
        ((keys & VirtualKeyModifiers.Shift) != 0 ? InputModifiers.Shift : InputModifiers.None)
        | ((keys & VirtualKeyModifiers.Control) != 0 ? InputModifiers.Control : InputModifiers.None)
        | ((keys & VirtualKeyModifiers.Menu) != 0 ? InputModifiers.Alt : InputModifiers.None)
        | ((keys & VirtualKeyModifiers.Windows) != 0 ? InputModifiers.Meta : InputModifiers.None);

    private bool TrackModifier(VirtualKey key, bool down)
    {
        InputModifiers modifier = key switch
        {
            VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift => InputModifiers.Shift,
            VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl => InputModifiers.Control,
            VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu => InputModifiers.Alt,
            VirtualKey.LeftWindows or VirtualKey.RightWindows => InputModifiers.Meta,
            _ => InputModifiers.None,
        };
        if (modifier == InputModifiers.None)
        {
            return false;
        }

        _modifiers = down ? _modifiers | modifier : _modifiers & ~modifier;
        return true;
    }

    // ---- The document ----

    private void Attach(PdfView? old, PdfView? view)
    {
        old?.StateChanged -= OnViewStateChanged;
        view?.StateChanged += OnViewStateChanged;
        Rebind();
    }

    // A new document (or none) in the view: a new organizer over its session, with the view's edit history.
    private void OnViewStateChanged(object? sender, PdfViewStateChangedEventArgs e)
    {
        if (!ReferenceEquals(Viewer?.CurrentSession, _session))
        {
            Rebind();
        }
    }

    private void Rebind()
    {
        Cancel();
        if (Organizer is { } old)
        {
            old.PagesChanged -= OnPagesChanged;
            old.SelectionChanged -= OnSelectionChanged;
            old.Dispose();
            Organizer = null;
        }

        _session = Viewer?.CurrentSession;
        _images = [];
        Localize();
        if (_session is { } session && Viewer is { } view)
        {
            Organizer = new PageOrganizer(session, view.Annotations?.History);
            Organizer.PagesChanged += OnPagesChanged;
            Organizer.SelectionChanged += OnSelectionChanged;
            _images = new ImageSource?[session.PageCount];
        }

        Relayout();
    }

    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        Cancel();
        _images = OrganizerGrid.Remap(_images, e);
        Relayout();
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        UpdateCells();
        UpdateCommands();
    }

    // ---- Layout ----

    private void Relayout()
    {
        int count = Organizer is null ? 0 : _images.Length;
        double width = _scroller.ViewportWidth > 0 ? _scroller.ViewportWidth : ActualWidth;
        _grid.Update(width, count);
        _canvas.Width = Math.Max(_grid.ContentWidth, 0);
        _canvas.Height = Math.Max(_grid.ContentHeight, 0);
        while (_cells.Count < count)
        {
            var cell = new Cell(this, _cells.Count);
            _cells.Add(cell);
            _canvas.Children.Add(cell.Root);
        }

        while (_cells.Count > count)
        {
            _canvas.Children.Remove(_cells[^1].Root);
            _cells.RemoveAt(_cells.Count - 1);
        }

        int gaps = count == 0 ? 0 : count + 1;
        while (_gapButtons.Count < gaps)
        {
            Button button = GapButton(_gapButtons.Count);
            _gapButtons.Add(button);
            _canvas.Children.Add(button);
        }

        while (_gapButtons.Count > gaps)
        {
            _canvas.Children.Remove(_gapButtons[^1]);
            _gapButtons.RemoveAt(_gapButtons.Count - 1);
        }

        for (int page = 0; page < count; page++)
        {
            Place(_cells[page].Root, _grid.CellBounds(page));
            _cells[page].Image.Source = _images[page];
        }

        for (int gap = 0; gap < gaps; gap++)
        {
            LayoutRectangle strip = _grid.GapBounds(gap);
            Button button = _gapButtons[gap];
            Canvas.SetLeft(button, strip.X + ((strip.Width - button.Width) / 2));
            Canvas.SetTop(button, strip.Y + ((strip.Height - button.Height) / 2));
            AutomationProperties.SetName(button, gap < count
                ? Text("organizer.gap.before", gap + 1)
                : Text("organizer.gap.after", count));
        }

        UpdateCells();
        UpdateCommands();
        _rendering = default;
        RenderVisible();
    }

    private Button GapButton(int gap)
    {
        var button = new Button
        {
            Content = "+",
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(11),
            Opacity = 0.7,
        };
        AutomationProperties.SetAutomationId(button, "organizer-insert-gap");
        button.Click += (_, _) => InsertBlank(gap);
        return button;
    }

    private static void Place(FrameworkElement element, LayoutRectangle bounds)
    {
        Canvas.SetLeft(element, bounds.X);
        Canvas.SetTop(element, bounds.Y);
        element.Width = bounds.Width;
        element.Height = bounds.Height;
    }

    private void UpdateCells()
    {
        IReadOnlySet<int> selected = Organizer?.Selected ?? new HashSet<int>();
        int focused = Organizer?.FocusedPage ?? -1;
        bool canEdit = Organizer?.CanEdit == true;
        foreach (Cell cell in _cells)
        {
            cell.Update(selected.Contains(cell.Page), cell.Page == focused, canEdit);
        }

        foreach (Button button in _gapButtons)
        {
            button.IsEnabled = canEdit;
        }
    }

    private void UpdateCommands()
    {
        bool canEdit = Organizer?.CanEdit == true;
        bool any = canEdit && Organizer!.Selected.Count > 0;
        _rotateLeft.IsEnabled = _rotateRight.IsEnabled = _delete.IsEnabled = any;
        _insertBlank.IsEnabled = _insertFile.IsEnabled = canEdit;
    }

    // After the last selected page, or after the last page.
    private int InsertionIndex() =>
        Organizer is not { } organizer ? 0 : organizer.Selected.Count > 0 ? organizer.Selected.Max() + 1 : organizer.PageCount;

    private async Task InsertFromFileSafelyAsync(int atIndex)
    {
        try
        {
            await InsertFromFileAsync(atIndex).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // a file that cannot be read inserts nothing; the button's click has no caller to report to
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private void ScrollIntoView(int page)
    {
        if (page < 0 || page >= _grid.PageCount)
        {
            return;
        }

        LayoutRectangle cell = _grid.CellBounds(page);
        double top = _scroller.VerticalOffset;
        double height = _scroller.ViewportHeight;
        if (cell.Y < top)
        {
            _scroller.ChangeView(null, Math.Max(0, cell.Y - _grid.Gap), null, true);
        }
        else if (height > 0 && cell.Bottom > top + height)
        {
            _scroller.ChangeView(null, cell.Bottom + _grid.Gap - height, null, true);
        }
    }

    // ---- Pointer: select, and drag to move ----

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (Organizer is not { } organizer)
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(_canvas);
        int page = _grid.HitTest(point.Position.X, point.Position.Y);
        Focus(FocusState.Pointer);
        if (page < 0)
        {
            return;
        }

        InputModifiers modifiers = ModifiersOf(e.KeyModifiers);
        bool extend = (modifiers & (InputModifiers.Control | InputModifiers.Meta)) != 0;
        bool range = (modifiers & InputModifiers.Shift) != 0;
        _collapseOnRelease = false;
        if (extend || range)
        {
            organizer.Select(page, extend, range);
        }
        else if (!organizer.Selected.Contains(page))
        {
            organizer.Select(page);
        }
        else
        {
            _collapseOnRelease = true; // a click on a selected page selects it alone, unless it starts a drag of the selection
        }

        _pressing = true;
        _dragging = false;
        _pressPage = page;
        _pressPoint = point.Position;
        _canvas.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_pressing || Organizer is not { CanEdit: true })
        {
            return;
        }

        Point position = e.GetCurrentPoint(_canvas).Position;
        if (!_dragging && Math.Abs(position.X - _pressPoint.X) + Math.Abs(position.Y - _pressPoint.Y) > DragThreshold)
        {
            _dragging = true;
        }

        if (_dragging)
        {
            LayoutRectangle strip = _grid.GapBounds(_grid.GapAt(position.X, position.Y));
            Canvas.SetLeft(_dropIndicator, strip.X + ((strip.Width - _dropIndicator.Width) / 2));
            Canvas.SetTop(_dropIndicator, strip.Y);
            _dropIndicator.Height = strip.Height;
            _dropIndicator.Visibility = Visibility.Visible;
            e.Handled = true;
        }
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_pressing)
        {
            return;
        }

        Point position = e.GetCurrentPoint(_canvas).Position;
        bool dragged = _dragging;
        int pressed = _pressPage;
        EndPress();
        _canvas.ReleasePointerCapture(e.Pointer);
        if (Organizer is not { } organizer || pressed >= organizer.PageCount)
        {
            return;
        }

        if (dragged)
        {
            organizer.Move(OrganizerGrid.PagesToMove(organizer.Selected, pressed), _grid.GapAt(position.X, position.Y));
        }
        else if (_collapseOnRelease)
        {
            organizer.Select(pressed);
        }

        e.Handled = true;
    }

    private void OnPointerCanceled(object sender, PointerRoutedEventArgs e) => EndPress();

    private void EndPress()
    {
        _pressing = false;
        _dragging = false;
        _pressPage = -1;
        _dropIndicator.Visibility = Visibility.Collapsed;
    }

    // ---- Thumbnails ----

    // Draws the missing thumbnails of the rows on screen (again when the rows on screen change).
    private void RenderVisible()
    {
        if (!_onScreen || _session is not { IsClosed: false } || _images.Length == 0)
        {
            return;
        }

        double height = _scroller.ViewportHeight > 0 ? _scroller.ViewportHeight : ActualHeight;
        (int First, int Count) range = _grid.VisiblePages(_scroller.VerticalOffset, height);
        if (range == _rendering && _work is not null)
        {
            return;
        }

        _ = RenderAsync(range);
    }

    private async Task RenderAsync((int First, int Count) range)
    {
        Cancel();
        if (_session is not { } session)
        {
            return;
        }

        ImageSource?[] images = _images;
        int[] pages = [.. Enumerable.Range(range.First, range.Count).Where(page => page < images.Length && images[page] is null)];
        _rendering = range;
        if (pages.Length == 0)
        {
            return;
        }

        var work = new CancellationTokenSource();
        _work = work;
        var surface = new ThumbnailSurface(this, DispatcherQueue, images, work.Token);
        var thumbnails = new PageThumbnails(session, surface, new ThumbnailOptions().WithSize(ThumbnailPixels));
        try
        {
            await thumbnails.RenderAsync(pages, work.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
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

    private void ShowThumbnail(ImageSource?[] images, int page, int width, int height, byte[] bgra)
    {
        if (!ReferenceEquals(images, _images) || (uint)page >= (uint)images.Length)
        {
            return;
        }

        var bitmap = new WriteableBitmap(width, height);
        using (Stream stream = bitmap.PixelBuffer.AsStream())
        {
            stream.Write(bgra);
        }

        bitmap.Invalidate();
        images[page] = bitmap;
        if (page < _cells.Count)
        {
            _cells[page].Image.Source = bitmap;
        }
    }

    /// <summary>Receives finished thumbnails (on a worker in a background session) and hands copies of their pixels to the UI thread.</summary>
    private sealed class ThumbnailSurface(PdfPageOrganizer owner, DispatcherQueue? dispatcher, ImageSource?[] images, CancellationToken token) : IRenderSurface
    {
        public void Present(Tile tile, Bitmap pixels)
        {
            int width = pixels.Width;
            int height = pixels.Height;
            byte[] bgra = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                pixels.GetRow(y).CopyTo(bgra.AsSpan(y * width * 4));
            }

            void Apply()
            {
                if (!token.IsCancellationRequested)
                {
                    owner.ShowThumbnail(images, tile.PageIndex, width, height, bgra);
                }
            }

            if (dispatcher is { HasThreadAccess: false })
            {
                dispatcher.TryEnqueue(Apply);
            }
            else
            {
                Apply();
            }
        }
    }

    /// <summary>One page's thumbnail: the image, its label, a selection highlight, a focus ring and a rotate button under the pointer.</summary>
    private sealed class Cell
    {
        private readonly Border _ring;
        private readonly Border _frame;
        private readonly Button _rotate;
        private readonly PdfPageOrganizer _owner;

        public Cell(PdfPageOrganizer owner, int page)
        {
            Page = page;
            Image = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(4) };
            _rotate = new Button
            {
                Content = "↻",
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 6, 0),
                Visibility = Visibility.Collapsed,
            };
            AutomationProperties.SetAutomationId(_rotate, "organizer-rotate-page");
            _rotate.Click += (_, _) => owner.Organizer?.Rotate([page], 1);
            var picture = new Grid { Background = owner._paperBrush };
            picture.Children.Add(Image);
            _frame = new Border { BorderThickness = new Thickness(3), BorderBrush = ClearBrush, Child = picture };
            var label = new TextBlock { Text = (page + 1).ToString(owner.Viewer is IDocumentViewer viewer ? viewer.Culture : CultureInfo.CurrentCulture), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            var layout = new Grid { RowDefinitions = { new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }, new RowDefinition { Height = GridLength.Auto } } };
            layout.Children.Add(_frame);
            layout.Children.Add(_rotate);
            Grid.SetRow(label, 1);
            layout.Children.Add(label);
            _ring = new Border { BorderThickness = new Thickness(2), BorderBrush = ClearBrush, CornerRadius = new CornerRadius(4), Padding = new Thickness(2), Child = layout };
            Root = _ring;
            _owner = owner;
            Localize(owner);
            AutomationProperties.SetAutomationId(Root, "page-thumbnail");
            Root.PointerEntered += (_, _) => _rotate.Visibility = _rotate.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            Root.PointerExited += (_, _) => _rotate.Visibility = Visibility.Collapsed;
        }

        public int Page { get; }

        public FrameworkElement Root { get; }

        public void Localize(PdfPageOrganizer owner)
        {
            AutomationProperties.SetName(_rotate, owner.Text("organizer.rotatePage.name", Page + 1));
            AutomationProperties.SetName(Root, owner.Text("organizer.page.name", Page + 1));
        }

        public Image Image { get; }

        public void Update(bool selected, bool focused, bool canEdit)
        {
            _frame.BorderBrush = selected ? _owner._accentBrush : ClearBrush;
            _frame.Background = selected ? _owner._selectionBrush : null;
            _ring.BorderBrush = focused ? _owner._accentBrush : ClearBrush;
            _rotate.IsEnabled = canEdit;
            AutomationProperties.SetItemStatus(Root, selected ? _owner.Text("organizer.selected") : string.Empty);
        }
    }
}
