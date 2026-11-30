using System.ComponentModel;
using Broadside.Rendering;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui;

/// <summary>
/// A page organizer for a <see cref="PdfView"/>'s document: its pages as a grid of thumbnails to reorder, rotate, insert and delete,
/// through the viewer core's <see cref="PageOrganizer"/> (<see cref="Organizer"/>). A tap selects a thumbnail (with Ctrl or Cmd it is
/// added to the selection, with Shift the range up to it is; "Select several" makes every tap add), dragging a thumbnail moves the
/// selected pages to the gap it is dropped on, the ⟳ button shown over a hovered or selected thumbnail rotates that page clockwise, and
/// the "+" before each thumbnail inserts a blank page there. The command row rotates and deletes the selection and inserts a blank page
/// or the pages of another file after it (<see cref="OpenRequested"/> asks the app for that file).
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.7.3 (the page tree: pages move, are removed and inserted in it) and §7.7.3.3, Table 31 (<c>Rotate</c>). Every change
/// is one undoable step in the view's edit history (<see cref="PdfView.Annotations"/>), so Ctrl+Z on the view undoes it, and the view
/// lays its pages out again, keeping the page in view. Thumbnails come from the viewer core's <see cref="PageThumbnails"/>, drawn only
/// while the control is on screen; after a change only the pages that are new or look different are drawn again.
/// </para>
/// <para>
/// MAUI has no cross-platform key events: an app that wants the organizer's keyboard behavior (arrows, Shift, Ctrl or Cmd with an
/// arrow to move, Delete) passes its keys to <see cref="HandleKey"/>. Issue #654.
/// </para>
/// <para>
/// Each thumbnail shows its page label (ISO 32000-2 §12.4.2). A drag held near the grid's top or bottom edge scrolls it a row at a
/// time. A change the organizer warns of (<see cref="PageOrganizer.Warning"/>: it invalidates the document's signatures, or deletes
/// pages of a tagged document) shows its message above the grid until it is dismissed. Issue #755.
/// </para>
/// </remarks>
#pragma warning disable CA1001 // the token source and the organizer are released when the control leaves the screen or the document changes
public sealed class PdfPageOrganizer : ContentView
#pragma warning restore CA1001
{
    /// <summary>The <see cref="Viewer"/> property.</summary>
    public static readonly BindableProperty ViewerProperty =
        BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfPageOrganizer), null, propertyChanged: (b, _, n) => ((PdfPageOrganizer)b).Attach((PdfView?)n));

    private const int MaxRendered = 500;
    private const int ThumbnailPixels = 220;
    private readonly ViewerFollower _follower;
    private readonly PanelText _text = new();
    private Color _accent = PdfView.ToColor(ViewerTheme.Light.Accent);
    private Color _selectedFill = PdfView.ToColor(ViewerTheme.WithAlpha(ViewerTheme.Light.Accent, 0x30));
    private SolidColorBrush _accentBrush = new(PdfView.ToColor(ViewerTheme.Light.Accent));
    private SolidColorBrush _selectedBrush = new(PdfView.ToColor(ViewerTheme.WithAlpha(ViewerTheme.Light.Accent, 0x30)));
    private readonly Label _status = PanelKit.Hint(string.Empty, "organizer-status");
    private readonly Label _warningText = new() { FontSize = 13, TextColor = PdfView.ToColor(ViewerTheme.Light.ChromeText), LineBreakMode = LineBreakMode.WordWrap, VerticalTextAlignment = TextAlignment.Center, AutomationId = "organizer-warning" };
    private readonly Border _warning;
    private readonly GridItemsLayout _grid = new(2, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 4, VerticalItemSpacing = 8 };
    private readonly CollectionView _pages;
    private readonly Button[] _selectionCommands;
    private readonly Button[] _editCommands;
    private readonly Button _several;
    private List<OrganizerItem> _items = [];
    private CancellationTokenSource? _work;
    private InputModifiers _pressed;
    private int[]? _dragged;
    private bool _onScreen;
    private bool _selectSeveral;

    /// <summary>Creates the control; set <see cref="Viewer"/> to the view whose pages it organizes.</summary>
    public PdfPageOrganizer()
    {
        _follower = new ViewerFollower(Rebind);
        _pages = new CollectionView { ItemsLayout = _grid, SelectionMode = SelectionMode.None, AutomationId = "organizer-pages" };
        _text.Describe(_pages, "organizer.pages.name");
        _pages.ItemTemplate = new DataTemplate(CreateCell);
        Button rotateLeft = _text.GlyphButton("⟲", "organizer-rotate-left", () => RotateSelected(-1), "organizer.rotateLeft.toolTip");
        Button rotateRight = _text.GlyphButton("⟳", "organizer-rotate-right", () => RotateSelected(1), "organizer.rotateRight.toolTip");
        Button delete = _text.Button("common.delete", "organizer-delete", () => DeleteSelected(), "organizer.delete.toolTip");
        Button blank = _text.Button("organizer.insertBlank.plus", "organizer-insert-blank", () => InsertBlank(InsertionPoint), "organizer.insertBlank.toolTip");
        Button file = _text.Button("organizer.insertFile.plus", "organizer-insert-file", () => _ = InsertFromFileAsync(InsertionPoint), "organizer.insertFile.toolTip");
        _several = _text.Button("organizer.selectSeveral", "organizer-select-several", ToggleSelectSeveral, "organizer.selectSeveral.name");
        _selectionCommands = [rotateLeft, rotateRight, delete];
        _editCommands = [blank, file];
        Loaded += (_, _) => _ = ShowAsync();
        Unloaded += (_, _) =>
        {
            _onScreen = false;
            Cancel();
        };
        Button dismiss = _text.GlyphButton("✕", "organizer-dismiss-warning", () => ShowWarning(null), "organizer.dismissWarning.name");
        var banner = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 6 };
        banner.Add(_warningText);
        banner.Add(dismiss, 1, 0);
        _warning = new Border
        {
            Content = banner,
            BackgroundColor = PdfView.ToColor(ViewerTheme.Light.Chrome),
            Stroke = new SolidColorBrush(PdfView.ToColor(ViewerTheme.Light.Accent)),
            StrokeThickness = 1,
            Padding = new Thickness(8, 4),
            IsVisible = false,
        };
        var root = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, RowSpacing = 4 };
        root.Add(PanelKit.Wrap(rotateLeft, rotateRight, delete, blank, file, _several));
        root.Add(_status, 0, 1);
        root.Add(_warning, 0, 2);
        root.Add(_pages, 0, 3);
        Content = root;
        UpdateCommands();
    }

    /// <summary>
    /// Raised by <see cref="InsertFromFileAsync"/> to ask the app for the file whose pages are inserted: set
    /// <see cref="PageOpenRequestedEventArgs.File"/> to a task that gives its stream (or <see langword="null"/> when the user cancels).
    /// </summary>
    public event EventHandler<PageOpenRequestedEventArgs>? OpenRequested;

    /// <summary>Gets or sets the view whose document's pages this control organizes.</summary>
    public PdfView? Viewer
    {
        get => (PdfView?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>Gets the organizer of the view's document, or <see langword="null"/> without one; a new one is made for each document.</summary>
    public PageOrganizer? Organizer { get; private set; }

    /// <summary>Gets how many pages the grid lists.</summary>
    public int PageCount => _items.Count;

    /// <summary>Gets how many thumbnails have been drawn.</summary>
    public int RenderedCount => _items.Count(item => item.Image is not null);

    /// <summary>Gets how many thumbnails a row of the grid shows (what the up and down keys move by).</summary>
    public int Columns => _grid.Span;

    // After the last selected page, or after the last page.
    private int InsertionPoint => Organizer is { Selected.Count: > 0 } organizer ? organizer.Selected.Max() + 1 : Organizer?.PageCount ?? 0;

    /// <summary>Selects a page, as a tap on its thumbnail does.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="modifiers">The modifier keys held: Ctrl or Cmd adds the page to the selection or takes it out, Shift selects the range up to it.</param>
    public void Select(int pageIndex, InputModifiers modifiers = InputModifiers.None)
    {
        if (Organizer is not { } organizer || (uint)pageIndex >= (uint)organizer.PageCount)
        {
            return;
        }

        bool extend = _selectSeveral || (modifiers & (InputModifiers.Control | InputModifiers.Meta)) != 0;
        organizer.Select(pageIndex, extend, range: (modifiers & InputModifiers.Shift) != 0);
    }

    /// <summary>
    /// Handles a key pressed while the grid has focus: the arrow keys move the selection (with Shift they extend it), Ctrl or Cmd with an
    /// arrow moves the selected pages, Delete and Backspace delete them, Home and End select the first and last page.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys held.</param>
    /// <returns>Whether the key was handled.</returns>
    public bool HandleKey(InputKey key, InputModifiers modifiers) => Organizer?.HandleKey(key, modifiers, Columns) ?? false;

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

    /// <inheritdoc/>
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        int span = Math.Max(2, (int)(width / 150));
        if (width > 0 && span != _grid.Span)
        {
            _grid.Span = span;
        }
    }

    /// <summary>Gets the grid's pages (for the tests).</summary>
    internal IReadOnlyList<OrganizerItem> Items => _items;

    /// <summary>Gets the warning shown above the grid, or <see langword="null"/>.</summary>
    internal string? WarningText => _warning.IsVisible ? _warningText.Text : null;

    /// <summary>
    /// Returns the page a drag held over <paramref name="pageIndex"/>'s thumbnail scrolls the grid to: a row up near its top edge, a
    /// row down near its bottom edge (<see cref="PageOrganizer.GetAutoScrollStep"/>), or -1 to stay.
    /// </summary>
    /// <param name="pageIndex">The page under the pointer.</param>
    /// <param name="y">The pointer's y in the grid.</param>
    /// <param name="height">The grid's height.</param>
    internal int AutoScrollTarget(int pageIndex, double y, double height)
    {
        double step = PageOrganizer.GetAutoScrollStep(y, height);
        int target = step < 0 ? pageIndex - Columns : step > 0 ? pageIndex + Columns : -1;
        return step == 0 || _items.Count == 0 ? -1 : Math.Clamp(target, 0, _items.Count - 1);
    }

    /// <summary>Creates the grid's cell of a page, as the grid does when it shows it (for the tests).</summary>
    internal View CreateCell(int pageIndex)
    {
        Grid cell = CreateCell();
        cell.BindingContext = _items[pageIndex];
        return cell;
    }

    /// <summary>Starts drawing the thumbnails, as the control does when it comes on screen.</summary>
    internal Task ShowAsync()
    {
        _onScreen = true;
        return RenderAsync();
    }

    /// <summary>A drag of a page's thumbnail starts: the pages that move are the selection, or the page alone when it is not selected.</summary>
    internal void BeginDrag(int pageIndex)
    {
        if (Organizer is not { } organizer || (uint)pageIndex >= (uint)organizer.PageCount)
        {
            _dragged = null;
            return;
        }

        if (!organizer.Selected.Contains(pageIndex))
        {
            organizer.Select(pageIndex);
        }

        _dragged = [.. organizer.Selected.Order()];
    }

    /// <summary>The dragged pages are dropped on a gap: before the page at <paramref name="gapIndex"/>, or after the last page.</summary>
    internal bool Drop(int gapIndex)
    {
        int[]? pages = _dragged;
        _dragged = null;
        ShowDropIndicator(-1);
        return pages is { Length: > 0 } && Organizer is { CanEdit: true } organizer && pages.All(page => page < organizer.PageCount)
            && organizer.Move(pages, Math.Clamp(gapIndex, 0, organizer.PageCount));
    }

    private static InputModifiers Modifiers(PointerEventArgs e)
    {
        var modifiers = InputModifiers.None;
#if WINDOWS
        if (e.PlatformArgs?.PointerRoutedEventArgs is { } args)
        {
            Windows.System.VirtualKeyModifiers keys = args.KeyModifiers;
            modifiers |= (keys & Windows.System.VirtualKeyModifiers.Shift) != 0 ? InputModifiers.Shift : 0;
            modifiers |= (keys & Windows.System.VirtualKeyModifiers.Control) != 0 ? InputModifiers.Control : 0;
            modifiers |= (keys & Windows.System.VirtualKeyModifiers.Menu) != 0 ? InputModifiers.Alt : 0;
        }
#elif IOS || MACCATALYST
        if (e.PlatformArgs?.GestureRecognizer is { } recognizer && (OperatingSystem.IsIOSVersionAtLeast(13, 4) || OperatingSystem.IsMacCatalystVersionAtLeast(13, 4)))
        {
            UIKit.UIKeyModifierFlags flags = recognizer.ModifierFlags;
            modifiers |= (flags & UIKit.UIKeyModifierFlags.Shift) != 0 ? InputModifiers.Shift : 0;
            modifiers |= (flags & UIKit.UIKeyModifierFlags.Control) != 0 ? InputModifiers.Control : 0;
            modifiers |= (flags & UIKit.UIKeyModifierFlags.Alternate) != 0 ? InputModifiers.Alt : 0;
            modifiers |= (flags & UIKit.UIKeyModifierFlags.Command) != 0 ? InputModifiers.Meta : 0;
        }
#elif ANDROID
        if (e.PlatformArgs?.MotionEvent is { } motion)
        {
            Android.Views.MetaKeyStates meta = motion.MetaState;
            modifiers |= (meta & Android.Views.MetaKeyStates.ShiftOn) != 0 ? InputModifiers.Shift : 0;
            modifiers |= (meta & Android.Views.MetaKeyStates.CtrlOn) != 0 ? InputModifiers.Control : 0;
            modifiers |= (meta & Android.Views.MetaKeyStates.AltOn) != 0 ? InputModifiers.Alt : 0;
            modifiers |= (meta & Android.Views.MetaKeyStates.MetaOn) != 0 ? InputModifiers.Meta : 0;
        }
#else
        _ = e;
#endif
        return modifiers;
    }

    // One thumbnail: a "+" insert gap before it, the page (selection fill, focus ring, a rotate button on hover) and its number.
    private Grid CreateCell()
    {
        var image = new Image { HeightRequest = 150, Aspect = Aspect.AspectFit, BackgroundColor = PdfView.ToColor(_text.Theme.Background), InputTransparent = true };
        image.SetBinding(Image.SourceProperty, static (OrganizerItem t) => t.Image);
        var rotate = new Button { Text = "⟳", AutomationId = "organizer-rotate", Padding = new Thickness(6, 2), MinimumHeightRequest = 32, MinimumWidthRequest = 32, HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.End, VerticalOptions = Microsoft.Maui.Controls.LayoutOptions.Start, Margin = new Thickness(4) };
        rotate.SetBinding(IsVisibleProperty, static (OrganizerItem t) => t.ShowRotate);
        rotate.SetBinding(SemanticProperties.DescriptionProperty, static (OrganizerItem t) => t.RotateDescription);
        rotate.Clicked += (sender, _) =>
        {
            if (((BindableObject)sender!).BindingContext is OrganizerItem item && Organizer is { CanEdit: true } organizer)
            {
                organizer.Rotate([item.PageIndex], 1);
            }
        };
        var face = new Grid { Children = { image, rotate } };
        var frame = new Border { Content = face, Padding = new Thickness(4), StrokeThickness = 2, AutomationId = "organizer-page" };
        frame.SetBinding(Border.StrokeProperty, static (OrganizerItem t) => t.Ring);
        frame.SetBinding(BackgroundColorProperty, static (OrganizerItem t) => t.Fill);
        frame.SetBinding(SemanticProperties.DescriptionProperty, static (OrganizerItem t) => t.Description);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (sender, _) =>
        {
            if (((BindableObject)sender!).BindingContext is OrganizerItem item)
            {
                Select(item.PageIndex, _pressed);
                _pressed = InputModifiers.None;
            }
        };
        var pointer = new PointerGestureRecognizer();
        pointer.PointerPressed += (_, e) => _pressed = Modifiers(e);
        pointer.PointerEntered += (sender, _) => SetHovered(sender, true);
        pointer.PointerExited += (sender, _) => SetHovered(sender, false);
        var drag = new DragGestureRecognizer();
        drag.DragStarting += (sender, e) =>
        {
            if (((BindableObject)sender!).BindingContext is OrganizerItem item && Organizer is { CanEdit: true })
            {
                BeginDrag(item.PageIndex);
                e.Data.Text = "broadside-pages";
            }
            else
            {
                e.Cancel = true;
            }
        };
        frame.GestureRecognizers.Add(tap);
        frame.GestureRecognizers.Add(pointer);
        frame.GestureRecognizers.Add(drag);

        var insert = new Button { Text = "+", AutomationId = "organizer-insert", Padding = new Thickness(0), WidthRequest = 22, MinimumWidthRequest = 22, MinimumHeightRequest = 44, VerticalOptions = Microsoft.Maui.Controls.LayoutOptions.Center, BackgroundColor = Colors.Transparent, TextColor = PanelKit.HintColorFor(_text.Theme) };
        insert.SetBinding(SemanticProperties.DescriptionProperty, static (OrganizerItem t) => t.InsertDescription);
        insert.Clicked += (sender, _) =>
        {
            if (((BindableObject)sender!).BindingContext is OrganizerItem item)
            {
                InsertBlank(item.PageIndex);
            }
        };

        var number = new Label { FontSize = 12, HorizontalTextAlignment = TextAlignment.Center, InputTransparent = true };
        number.SetBinding(Label.TextProperty, static (OrganizerItem t) => t.Label);
        var before = new BoxView { WidthRequest = 3, Color = _accent, HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.Start, InputTransparent = true };
        before.SetBinding(IsVisibleProperty, static (OrganizerItem t) => t.DropBefore);
        var after = new BoxView { WidthRequest = 3, Color = _accent, HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.End, InputTransparent = true };
        after.SetBinding(IsVisibleProperty, static (OrganizerItem t) => t.DropAfter);

        var cell = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 2,
        };
        cell.Add(insert, 0, 0);
        cell.Add(frame, 1, 0);
        cell.Add(number, 1, 1);
        cell.Add(before, 1, 0);
        cell.Add(after, 1, 0);

        // Dropped on the left half of a thumbnail, the pages go before it; on the right half, after it.
        var drop = new DropGestureRecognizer { AllowDrop = true };
        drop.DragOver += (sender, e) =>
        {
            if (_dragged is not null && ((BindableObject)sender!).BindingContext is OrganizerItem item)
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                ShowDropIndicator(Gap(cell, item, e.GetPosition(cell)));
                if (e.GetPosition(_pages) is { } inGrid && AutoScrollTarget(item.PageIndex, inGrid.Y, _pages.Height) is >= 0 and int target)
                {
                    _pages.ScrollTo(target, position: ScrollToPosition.MakeVisible, animate: false);
                }
            }
        };
        drop.DragLeave += (_, _) => ShowDropIndicator(-1);
        drop.Drop += (sender, e) =>
        {
            if (((BindableObject)sender!).BindingContext is OrganizerItem item)
            {
                e.Handled = Drop(Gap(cell, item, e.GetPosition(cell)));
            }
        };
        cell.GestureRecognizers.Add(drop);
        return cell;
    }

    private static int Gap(Grid cell, OrganizerItem item, Point? position) =>
        position is { } point && cell.Width > 0 && point.X > cell.Width / 2 ? item.PageIndex + 1 : item.PageIndex;

    private static void SetHovered(object? sender, bool hovered)
    {
        if (sender is BindableObject { BindingContext: OrganizerItem item })
        {
            item.IsHovered = hovered;
        }
    }

    private void ShowDropIndicator(int gap)
    {
        foreach (OrganizerItem item in _items)
        {
            item.DropBefore = gap == item.PageIndex;
            item.DropAfter = gap == item.PageIndex + 1 && (item.PageIndex == _items.Count - 1 || (item.PageIndex + 1) % Math.Max(1, Columns) == 0);
        }
    }

    private void ToggleSelectSeveral()
    {
        _selectSeveral = !_selectSeveral;
        PanelKit.Select([_several], _selectSeveral ? _several : null, _text.Theme);
    }

    // The view shows another document (or none): a new organizer over its session, recorded in the view's edit history.
    private void Attach(PdfView? view)
    {
        _text.Use(view, this);
        ViewerTheme theme = _text.Theme;
        _accent = PdfView.ToColor(theme.Accent);
        _selectedFill = PdfView.ToColor(ViewerTheme.WithAlpha(theme.Accent, 0x30));
        _accentBrush = new SolidColorBrush(_accent);
        _selectedBrush = new SolidColorBrush(_selectedFill);
        _warning.BackgroundColor = PdfView.ToColor(theme.Chrome); // the warning banner in the view's theme
        _warning.Stroke = new SolidColorBrush(PdfView.ToColor(theme.Accent));
        _warningText.TextColor = PdfView.ToColor(theme.ChromeText);
        _follower.Attach(view);
    }

    private void Rebind()
    {
        Cancel();
        if (Organizer is { } old)
        {
            old.PagesChanged -= OnPagesChanged;
            old.SelectionChanged -= OnSelectionChanged;
            old.LabelsChanged -= OnLabelsChanged;
            old.Warning -= OnWarning;
            old.Dispose();
            Organizer = null;
        }

        _dragged = null;
        ShowWarning(null);
        if (_follower.View is { CurrentSession: { } session } view)
        {
            var organizer = new PageOrganizer(session, view.Annotations?.History);
            organizer.PagesChanged += OnPagesChanged;
            organizer.SelectionChanged += OnSelectionChanged;
            organizer.LabelsChanged += OnLabelsChanged;
            organizer.Warning += OnWarning;
            Organizer = organizer;
        }

        SetItems([.. Enumerable.Range(0, Organizer?.PageCount ?? 0).Select(page => new OrganizerItem(page, LabelOf(page), this))]);
        _ = RenderAsync();
    }

    // Pages that only moved keep their thumbnails; inserted and rotated ones are drawn again.
    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, Organizer))
        {
            return;
        }

        Cancel();
        var items = new List<OrganizerItem>(e.PageCount);
        for (int page = 0; page < e.PageCount; page++)
        {
            items.Add(new OrganizerItem(page, LabelOf(page), this));
        }

        for (int old = 0; old < e.OldToNew.Count && old < _items.Count; old++)
        {
            if (e.OldToNew[old] is >= 0 and int now && now < items.Count && _items[old] is { Image: not null, Rotation: int rotation } previous
                && rotation == RotationOf(now))
            {
                items[now].Image = previous.Image;
                items[now].Rotation = rotation;
            }
        }

        SetItems(items);
        _ = RenderAsync();
    }

    private int? RotationOf(int pageIndex)
    {
        if (Organizer is not { CanEdit: true, Session: var session } || (uint)pageIndex >= (uint)session.Document.Pages.Count)
        {
            return null;
        }

        return session.Document.Pages[pageIndex].Rotation;
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        MarkSelection();
        UpdateCommands();
    }

    private string LabelOf(int pageIndex) => Organizer?.GetPageLabel(pageIndex) ?? (pageIndex + 1).ToString(_text.Culture);

    // The labels were read (again): every thumbnail shows and names its page by its label.
    private void OnLabelsChanged(object? sender, EventArgs e)
    {
        foreach (OrganizerItem item in _items)
        {
            item.Label = LabelOf(item.PageIndex);
        }
    }

    private void OnWarning(object? sender, PageOrganizerWarningEventArgs e) => ShowWarning(e.Message);

    private void ShowWarning(string? message)
    {
        _warningText.Text = message;
        _warning.IsVisible = message is not null;
        SemanticProperties.SetDescription(_warning, message);
    }

    private void SetItems(List<OrganizerItem> items)
    {
        _items = items;
        MarkSelection();
        _status.Text = Organizer is null
            ? _text.Get("sidebar.noDocument")
            : Organizer.CanEdit
                ? _text.Get("thumbnails.pageCount", items.Count)
                : _text.Get("organizer.countReadOnly", items.Count);
        _pages.ItemsSource = items;
        UpdateCommands();
    }

    private void MarkSelection()
    {
        IReadOnlySet<int>? selected = Organizer?.Selected;
        int focused = Organizer?.FocusedPage ?? -1;
        foreach (OrganizerItem item in _items)
        {
            item.SetSelection(selected?.Contains(item.PageIndex) == true, item.PageIndex == focused);
        }
    }

    private void UpdateCommands()
    {
        bool editable = Organizer is { CanEdit: true };
        bool selection = editable && Organizer!.Selected.Count > 0;
        foreach (Button button in _selectionCommands)
        {
            button.IsEnabled = selection;
        }

        foreach (Button button in _editCommands)
        {
            button.IsEnabled = editable;
        }
    }

    // Draws the missing thumbnails, nearest the page in view first, while the control is on screen.
    private async Task RenderAsync()
    {
        Cancel();
        if (!_onScreen || Organizer?.Session is not { IsClosed: false } session || _items.Count == 0)
        {
            return;
        }

        var work = new CancellationTokenSource();
        _work = work;
        List<OrganizerItem> items = _items;
        int first = Math.Min(_follower.CurrentPage, items.Count - 1);
        int[] order = [.. Enumerable.Range(0, items.Count).Select(n => (first + n) % items.Count).Where(page => items[page].Image is null).Take(MaxRendered)];
        foreach (int page in order)
        {
            items[page].Rotation = RotationOf(page); // what the thumbnail shows, to tell a rotated page from one that only moved
        }

        var surface = new OrganizerSurface(this, items);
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

    /// <summary>Receives finished thumbnails (on a worker in a background session) and hands PNG copies to the UI thread.</summary>
    private sealed class OrganizerSurface(PdfPageOrganizer owner, List<OrganizerItem> items) : IRenderSurface
    {
        public void Present(Tile tile, Bitmap pixels)
        {
            using var stream = new MemoryStream();
            pixels.SavePng(stream);
            byte[] png = stream.ToArray();
            void Apply()
            {
                if ((uint)tile.PageIndex < (uint)items.Count)
                {
                    items[tile.PageIndex].Image = ImageSource.FromStream(() => new MemoryStream(png));
                }
            }

            if (owner.Dispatcher is { } dispatcher && dispatcher.IsDispatchRequired)
            {
                dispatcher.Dispatch(Apply);
            }
            else
            {
                Apply();
            }
        }
    }

    /// <summary>One page of the grid.</summary>
    internal sealed class OrganizerItem(int pageIndex, string label, PdfPageOrganizer owner) : INotifyPropertyChanged
    {
        private ImageSource? _image;
        private string _label = label;
        private bool _selected;
        private bool _focused;
        private bool _hovered;
        private bool _dropBefore;
        private bool _dropAfter;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int PageIndex { get; } = pageIndex;

        /// <summary>Gets or sets the page's label (its number when the document has none).</summary>
        public string Label
        {
            get => _label;
            set
            {
                if (_label != value)
                {
                    _label = value;
                    Changed(nameof(Label));
                    Changed(nameof(Description));
                    Changed(nameof(RotateDescription));
                    Changed(nameof(InsertDescription));
                }
            }
        }

        public string Description => owner._text.Get(_selected ? "organizer.pageSelected.name" : "organizer.page.name", _label);

        public string RotateDescription => owner._text.Get("organizer.rotatePage.name", _label);

        public string InsertDescription => owner._text.Get("organizer.insertBefore.name", _label);

        /// <summary>The page's rotation when its thumbnail was drawn, or null when unknown.</summary>
        public int? Rotation { get; set; }

        public ImageSource? Image
        {
            get => _image;
            set
            {
                _image = value;
                Changed(nameof(Image));
            }
        }

        public bool IsSelected => _selected;

        public bool IsFocused => _focused;

        public bool IsHovered
        {
            get => _hovered;
            set
            {
                if (_hovered != value)
                {
                    _hovered = value;
                    Changed(nameof(ShowRotate));
                }
            }
        }

        public bool ShowRotate => _hovered || _selected;

        public Brush Ring => _focused ? owner._accentBrush : _selected ? owner._selectedBrush : Brush.Transparent;

        public Color Fill => _selected ? owner._selectedFill : Colors.Transparent;

        public bool DropBefore
        {
            get => _dropBefore;
            set
            {
                if (_dropBefore != value)
                {
                    _dropBefore = value;
                    Changed(nameof(DropBefore));
                }
            }
        }

        public bool DropAfter
        {
            get => _dropAfter;
            set
            {
                if (_dropAfter != value)
                {
                    _dropAfter = value;
                    Changed(nameof(DropAfter));
                }
            }
        }

        public void SetSelection(bool selected, bool focused)
        {
            if (selected == _selected && focused == _focused)
            {
                return;
            }

            _selected = selected;
            _focused = focused;
            Changed(nameof(Ring));
            Changed(nameof(Fill));
            Changed(nameof(ShowRotate));
            Changed(nameof(Description));
        }

        private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
