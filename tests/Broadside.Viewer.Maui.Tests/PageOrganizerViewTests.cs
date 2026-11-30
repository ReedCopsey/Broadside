// CA1849: the tests build and save small in-memory files synchronously. CA2025: the organizer, not the test, disposes the file it is handed.
#pragma warning disable CA1849, CA2025
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>
/// The page organizer control (#654) over a real <see cref="PdfView"/> without a platform: it lists the view's pages and draws their
/// thumbnails, taps (with modifiers) and keys drive the selection and the organizer, the cell's rotate and "+" buttons, the drag and drop
/// path and the commands edit pages, and the view lays its pages out again after each change and after undo. The controller's relayout
/// is also checked on the test shell: page count, layout and the viewport anchored to the page in view.
/// </summary>
[Collection(HeavyTestCollection.Name)] // installs a process-wide dispatcher for its view: nothing runs beside it
public sealed class PageOrganizerViewTests
{
    [Fact]
    public void The_controller_lays_the_pages_out_again_after_a_move_a_delete_an_insert_and_undo() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Numbered(4));
        EditHistory history = shell.Controller.Annotations!.History!;
        using var organizer = new PageOrganizer(shell.Controller.Session!, history);
        shell.Controller.GoToPage(2);
        await shell.SettleAsync();
        Assert.Equal(2, shell.Controller.State.PageIndex);
        (double _, double before) = shell.ToView(2, 0, 150);

        // The page in view (page 3, 300 wide) moves to the front: the view follows it there.
        Assert.True(organizer.Move([2], 0));
        await shell.SettleAsync();
        Assert.Equal([300, 100, 200, 400], LayoutWidths(shell));
        Assert.Equal(before, shell.ToView(0, 0, 150).Y, 3); // the page stays where it was on screen

        Assert.True(organizer.Delete([3]));
        await shell.SettleAsync();
        Assert.Equal(3, shell.Controller.State.PageCount);
        Assert.Equal(3, shell.Layout.PageCount);

        Assert.Equal(3, organizer.InsertBlank(3));
        await shell.SettleAsync();
        Assert.Equal(4, shell.Controller.State.PageCount);
        Assert.Equal([300, 100, 200, 200], LayoutWidths(shell));

        while (history.Undo())
        {
        }

        await shell.SettleAsync();
        Assert.Equal(4, shell.Controller.State.PageCount);
        Assert.Equal([100, 200, 300, 400], LayoutWidths(shell));
    });

    [Fact]
    public void The_organizer_lists_the_pages_draws_their_thumbnails_and_follows_the_views_document() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        Assert.NotNull(control.Organizer);
        Assert.Same(session, control.Organizer.Session);
        Assert.Equal(3, control.PageCount);
        Assert.Equal(["Page 1", "Page 2", "Page 3"], control.Items.Select(item => item.Description));
        await control.ShowAsync();
        await UntilAsync(view, () => control.RenderedCount == 3);

        // Another document: a new organizer over it; the old one is disposed.
        PageOrganizer first = control.Organizer;
        await using DocumentSession other = DocumentSession.Open(Numbered(2), Shell.Options());
        view.Session = other;
        await SettleAsync(view);
        Assert.NotSame(first, control.Organizer);
        Assert.False(first.CanEdit);
        Assert.Equal(2, control.PageCount);
        await UntilAsync(view, () => control.RenderedCount == 2);

        control.Viewer = null;
        Assert.Null(control.Organizer);
        Assert.Equal(0, control.PageCount);
        view.Session = null;
        await SettleAsync(view);
    });

    [Fact]
    public void Taps_and_keys_select_move_and_delete_pages_and_the_view_follows_and_undo_restores() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        PageOrganizer model = control.Organizer!;

        control.Select(0);
        Assert.Equal([0], model.Selected.Order());
        control.Select(2, InputModifiers.Control);
        Assert.Equal([0, 2], model.Selected.Order());
        control.Select(1, InputModifiers.Shift);
        Assert.Equal([1, 2], model.Selected.Order());
        Assert.Equal(1, model.FocusedPage);
        Assert.True(control.Items[1].IsSelected);
        Assert.True(control.Items[1].IsFocused);
        Assert.False(control.Items[0].IsSelected);
        Assert.Equal("Page 2, selected", control.Items[1].Description);

        // Right arrow: the next page alone. Ctrl+Left: that page one place back.
        Assert.True(control.HandleKey(InputKey.ArrowRight, InputModifiers.None));
        Assert.Equal([2], model.Selected.Order());
        Assert.True(control.HandleKey(InputKey.ArrowLeft, InputModifiers.Control));
        Assert.Equal([1, 3, 2], Widths(session));
        await SettleAsync(view);
        Assert.Equal(3, view.State.PageCount);

        // Delete: the selected page goes, from the document, the grid and the view.
        Assert.True(control.HandleKey(InputKey.Delete, InputModifiers.None));
        Assert.Equal(2, session.PageCount);
        Assert.Equal(2, control.PageCount);
        await SettleAsync(view);
        Assert.Equal(2, view.State.PageCount);

        // The view's edit history undoes both steps.
        EditHistory history = view.Annotations!.History!;
        Assert.True(history.Undo());
        Assert.True(history.Undo());
        await SettleAsync(view);
        Assert.Equal([1, 2, 3], Widths(session));
        Assert.Equal(3, control.PageCount);
        Assert.Equal(3, view.State.PageCount);
    });

    [Fact]
    public void A_drop_moves_the_dragged_pages_to_the_gap_and_moved_pages_keep_their_thumbnails() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        await control.ShowAsync();
        await UntilAsync(view, () => control.RenderedCount == 3);
        ImageSource first = control.Items[0].Image!;

        // Dragging an unselected thumbnail moves that page alone, here after the last page.
        control.BeginDrag(0);
        Assert.Equal([0], control.Organizer!.Selected.Order());
        Assert.True(control.Drop(3));
        Assert.Equal([2, 3, 1], Widths(session));
        Assert.Same(first, control.Items[2].Image); // only moved: not drawn again
        Assert.Equal([2], control.Organizer.Selected.Order()); // the selection follows the page
        await SettleAsync(view);
        Assert.Equal(3, view.State.PageCount);

        // A drop without a drag does nothing.
        Assert.False(control.Drop(0));
        Assert.Equal([2, 3, 1], Widths(session));
    });

    [Fact]
    public void The_rotate_button_the_gaps_and_the_commands_edit_pages_and_undo_restores_them() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        await control.ShowAsync();
        await UntilAsync(view, () => control.RenderedCount == 3);

        // The cell's rotate button turns its page clockwise; it shows while hovered or selected.
        View cell = control.CreateCell(0);
        Button rotate = Find<Button>(cell, "organizer-rotate");
        Assert.False(rotate.IsVisible);
        control.Items[0].IsHovered = true;
        Assert.True(rotate.IsVisible);
        Assert.Equal("Rotate page 1 clockwise", SemanticProperties.GetDescription(rotate));
        Assert.Equal("Page 1", SemanticProperties.GetDescription(Find<Border>(cell, "organizer-page")));
        ((IButtonController)rotate).SendClicked();
        Assert.Equal(90, session.Document.Pages[0].Rotation);
        Assert.Null(control.Items[0].Image); // rotated: drawn again
        Assert.NotNull(control.Items[1].Image);
        await UntilAsync(view, () => control.RenderedCount == 3);

        // The "+" before page 2 inserts a blank page there.
        Button insert = Find<Button>(control.CreateCell(1), "organizer-insert");
        Assert.Equal("Insert a blank page before page 2", SemanticProperties.GetDescription(insert));
        ((IButtonController)insert).SendClicked();
        Assert.Equal([1, 1, 2, 3], Widths(session)); // the blank page takes the size of the page before it
        Assert.Equal([1], control.Organizer!.Selected.Order()); // and is selected
        Assert.True(control.Items[1].IsSelected);
        await SettleAsync(view);
        Assert.Equal(4, view.State.PageCount);

        // The command row acts on the selection: disabled without one.
        Button rotateLeft = Find<Button>(control, "organizer-rotate-left");
        Button delete = Find<Button>(control, "organizer-delete");
        control.Organizer.ClearSelection();
        Assert.False(rotateLeft.IsEnabled);
        Assert.False(control.RotateSelected(1));
        control.Select(2);
        Assert.True(rotateLeft.IsEnabled);
        ((IButtonController)rotateLeft).SendClicked();
        Assert.Equal(270, session.Document.Pages[2].Rotation);
        ((IButtonController)delete).SendClicked();
        Assert.Equal([1, 1, 3], Widths(session));
        Assert.Equal(3, control.InsertBlank(99)); // clamped to the end
        ((IButtonController)Find<Button>(control, "organizer-insert-blank")).SendClicked(); // after the selection (the page just inserted)
        Assert.Equal([4], control.Organizer.Selected.Order());
        Assert.Equal(5, session.PageCount);
        await SettleAsync(view);
        Assert.Equal(5, view.State.PageCount);

        // "Select several": taps add pages.
        ((IButtonController)Find<Button>(control, "organizer-select-several")).SendClicked();
        control.Select(0);
        control.Select(1);
        Assert.Equal([0, 1, 4], control.Organizer.Selected.Order());

        EditHistory history = view.Annotations!.History!;
        while (history.Undo())
        {
        }

        await SettleAsync(view);
        Assert.Equal([1, 2, 3], Widths(session));
        Assert.All(session.Document.Pages, page => Assert.Equal(0, page.Rotation));
        Assert.Equal(3, control.PageCount);
        Assert.Equal(3, view.State.PageCount);
        await UntilAsync(view, () => control.RenderedCount == 3);
    });

    [Fact]
    public void Insert_from_file_asks_the_app_for_a_stream_inserts_its_pages_and_disposes_it() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };

        // Without a handler, or with one that supplies nothing (a canceled picker), nothing changes.
        await control.InsertFromFileAsync(1);
        Stream? file = null;
        var requests = new List<int>();
        control.OpenRequested += (_, e) =>
        {
            requests.Add(e.InsertIndex);
            e.File = Task.FromResult(file);
        };
        await control.InsertFromFileAsync(1);
        Assert.Equal(3, session.PageCount);

        file = new MemoryStream(Numbered(2, scale: 5));
        await control.InsertFromFileAsync(1);
        Assert.Equal([1, 1], requests);
        Assert.Equal([1, 5, 10, 2, 3], Widths(session));
        Assert.False(file.CanRead); // disposed
        Assert.Equal(5, control.PageCount);
        await SettleAsync(view);
        Assert.Equal(5, view.State.PageCount);
    });

    private static int[] Widths(DocumentSession session) => [.. session.Document.Pages.Select(page => (int)Math.Round(page.MediaBox.Width / 100))];

    private static int[] LayoutWidths(Shell shell) =>
        [.. Enumerable.Range(0, shell.Layout.PageCount).Select(page => (int)Math.Round(shell.Layout.GetPageMetrics(page).Width))];

    [Fact]
    public void Thumbnails_show_and_are_described_by_their_page_labels() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(File.ReadAllBytes(Shell.CorpusFile("page-labels.pdf")), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        await UntilAsync(view, () => control.Items[0].Label == "i");
        Assert.Equal(["i", "ii", "iii", "1", "2", "IV"], control.Items.Take(6).Select(item => item.Label));
        Assert.Equal("Page IV", control.Items[5].Description);
        Assert.Equal("Rotate page Cover clockwise", control.Items[11].RotateDescription);
        Assert.Equal("Insert a blank page before page ii", control.Items[1].InsertDescription);
        Label number = ((IVisualTreeElement)control.CreateCell(3)).GetVisualTreeDescendants().OfType<Label>().Single();
        Assert.Equal("1", number.Text);

        Assert.Equal(0, control.InsertBlank(0));
        await UntilAsync(view, () => control.Items.Count == 13 && control.Items[12].Label == "Cover");
        Assert.Equal("i", control.Items[0].Label);
    });

    [Fact]
    public void A_drag_held_near_an_edge_scrolls_the_grid_a_row_toward_it() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(20), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        int columns = control.Columns;

        Assert.Equal(-1, control.AutoScrollTarget(8, 300, 600)); // the middle
        Assert.Equal(8 + columns, control.AutoScrollTarget(8, 590, 600)); // near the bottom: a row down
        Assert.Equal(8 - columns, control.AutoScrollTarget(8, 5, 600)); // near the top: a row up
        Assert.Equal(0, control.AutoScrollTarget(0, 5, 600)); // not before the first page
        Assert.Equal(19, control.AutoScrollTarget(19, 590, 600)); // nor past the last
    });

    [Fact]
    public void A_warning_of_the_organizer_shows_above_the_grid_until_dismissed() => UiThread.Run(async () =>
    {
        byte[] bytes;
        using (PdfDocument tagged = PdfDocument.Open(Numbered(3)))
        {
            tagged.CreateStructureTree();
            using var file = new MemoryStream();
            tagged.Save(file);
            bytes = file.ToArray();
        }

        await using DocumentSession session = DocumentSession.Open(bytes, Shell.Options());
        using PdfView view = await ShowAsync(session);
        var control = new PdfPageOrganizer { Viewer = view };
        Assert.Null(control.WarningText);
        control.Select(0);
        Assert.True(control.RotateSelected(1));
        Assert.Null(control.WarningText); // a rotation leaves the structure as it is
        Assert.True(control.DeleteSelected());
        Assert.StartsWith("This document is tagged", control.WarningText, StringComparison.Ordinal);

        Find<Button>(control, "organizer-dismiss-warning").SendClicked();
        Assert.Null(control.WarningText);
        await SettleAsync(view);
    });

    [Fact]
    public void The_thumbnails_panel_follows_page_changes_and_keeps_the_thumbnails_of_pages_that_only_moved() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        var panel = new PdfThumbnailsPanel { Viewer = view };
        await panel.ShowAsync();
        await UntilAsync(view, () => panel.RenderedCount == 3);
        EditHistory history = view.Annotations!.History!;
        using var organizer = new PageOrganizer(session, history);
        ImageSource first = panel.Items[0].Image!;

        // A move: the panel lists the pages in their new order; the moved page keeps its thumbnail.
        Assert.True(organizer.Move([0], 3));
        Assert.Same(first, panel.Items[2].Image);
        Assert.Equal(3, panel.PageCount);

        // A rotation draws the page again.
        Assert.True(organizer.Rotate([2], 1));
        Assert.NotSame(first, panel.Items[2].Image);
        await UntilAsync(view, () => panel.RenderedCount == 3);

        Assert.True(organizer.Delete([1]));
        await UntilAsync(view, () => panel.PageCount == 2);
        Assert.Equal(["1", "2"], panel.Items.Select(item => item.Label));

        Assert.Equal(2, organizer.InsertBlank(2));
        await UntilAsync(view, () => panel.PageCount == 3);

        while (history.Undo())
        {
        }

        await UntilAsync(view, () => panel.PageCount == 3 && panel.RenderedCount == 3);
        Assert.Equal([1, 2, 3], Widths(session));
        await SettleAsync(view);
    });

    /// <summary>A document of <paramref name="count"/> pages, page n being n × 100 (× scale) points wide, so a page's width names it.</summary>
    private static byte[] Numbered(int count, int scale = 1)
    {
        using PdfDocument document = PdfDocument.Create();
        for (int i = 1; i <= count; i++)
        {
            document.Pages.Add(new PdfRectangle(0, 0, i * 100 * scale, 300));
        }

        document.Pages.RemoveAt(0); // the page a new document starts with
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static T Find<T>(Element root, string automationId)
        where T : Element =>
        ((IVisualTreeElement)root).GetVisualTreeDescendants().OfType<T>().First(e => e.AutomationId == automationId);

    private static async Task<PdfView> ShowAsync(DocumentSession session)
    {
        ManualDispatcher.Install();
        var view = new PdfView();
#pragma warning disable CS0618 // sizes the view without a platform: Layout raises SizeAllocated, which the view resizes from
        view.Layout(new Rect(0, 0, 400, 600));
#pragma warning restore CS0618
        view.Session = session;
        await SettleAsync(view);
        Assert.True(view.State.PageCount > 0, "the view did not open the document");
        return view;
    }

    private static async Task SettleAsync(PdfView view)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int quiet = 0;
        while (watch.Elapsed < TimeSpan.FromMinutes(1))
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
            bool more = view.RunFrame();
            bool loading = view.State.IsLoading || view.IsLoadingPages;
            quiet = more || loading ? 0 : quiet + 1;
            if (quiet >= 3)
            {
                return;
            }
        }

        Assert.Fail("The view did not settle.");
    }

    // Runs frames (the view's tiles first, the thumbnails behind them) until the condition holds.
    private static async Task UntilAsync(PdfView view, Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromMinutes(1), "The organizer did not draw its thumbnails.");
            view.RunFrame();
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>A dispatcher for a view without a platform: work runs inline and the frame timer never ticks by itself.</summary>
    private sealed class ManualDispatcher : IDispatcher, IDispatcherProvider
    {
        private static readonly ManualDispatcher Instance = new();
        private static int _installed;

        public bool IsDispatchRequired => false;

        public static void Install()
        {
            if (Interlocked.Exchange(ref _installed, 1) == 0 && DispatcherProvider.Current.GetForCurrentThread() is null)
            {
                DispatcherProvider.SetCurrent(Instance);
            }
        }

        public IDispatcher? GetForCurrentThread() => this;

        public bool Dispatch(Action action)
        {
            action();
            return true;
        }

        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);

        public IDispatcherTimer CreateTimer() => new Timer();

        private sealed class Timer : IDispatcherTimer
        {
            public event EventHandler? Tick
            {
                add { }
                remove { }
            }

            public TimeSpan Interval { get; set; }

            public bool IsRepeating { get; set; }

            public bool IsRunning { get; private set; }

            public void Start() => IsRunning = true;

            public void Stop() => IsRunning = false;
        }
    }
}
