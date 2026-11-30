// CA1849: the tests build small in-memory files synchronously.
#pragma warning disable CA1849
using Broadside.Graphics;
using Broadside.TestSupport;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>
/// The WinUI shell's side of the page organizer (#654): the controller lays the pages out again after each organizer edit and its undo,
/// with the page in view kept in view, and the grid geometry the <c>PdfPageOrganizer</c> control hit-tests, drops and draws with.
/// The control itself runs only on Windows; it is verified by building, which works on every host.
/// </summary>
public sealed class PageOrganizerViewTests
{
    // Three pages 300 points wide, 400, 500 and 600 tall, filled red, green and blue: a page's height and color name it.
    private static readonly (float R, float G, float B)[] Colors = [(1, 0, 0), (0, 1, 0), (0, 0, 1)];

    [Fact]
    public void Moving_a_page_relayouts_the_view_keeps_the_page_in_view_and_undo_puts_it_back() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ColoredPages());
        EditHistory history = shell.Controller.Annotations!.History!;
        using var organizer = new PageOrganizer(shell.Controller.Session!, history);
        Assert.Equal(0, shell.Controller.State.PageIndex);

        Assert.True(organizer.Move([2], 0)); // blue first; red, in view, is now page 2
        await shell.SettleAsync();

        Assert.Equal([600, 400, 500], Heights(shell));
        Assert.Equal(3, shell.Controller.State.PageCount);
        Assert.Equal(1, shell.Controller.State.PageIndex);
        Assert.Equal('R', ColorOf(shell, 1));

        shell.Controller.GoToPage(0);
        await shell.SettleAsync();
        Assert.Equal('B', ColorOf(shell, 0));

        Assert.True(history.Undo()); // blue goes back to the end and stays in view
        await shell.SettleAsync();
        Assert.Equal([400, 500, 600], Heights(shell));
        Assert.Equal(2, shell.Controller.State.PageIndex);
        Assert.Equal('B', ColorOf(shell, 2));
        Assert.Empty(shell.Errors);
    });

    [Fact]
    public void Deleting_and_inserting_pages_update_the_page_count_and_layout_and_undo_restores_them() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ColoredPages());
        EditHistory history = shell.Controller.Annotations!.History!;
        using var organizer = new PageOrganizer(shell.Controller.Session!, history);

        Assert.True(organizer.Delete([1]));
        await shell.SettleAsync();
        Assert.Equal([400, 600], Heights(shell));
        Assert.Equal(2, shell.Controller.State.PageCount);
        Assert.Contains(shell.States, state => state.PageCount == 2);

        Assert.Equal(2, organizer.InsertBlank(2)); // the size of the page before it
        await shell.SettleAsync();
        Assert.Equal([400, 600, 600], Heights(shell));
        Assert.Equal(3, shell.Controller.State.PageCount);

        Assert.True(history.Undo());
        Assert.True(history.Undo());
        await shell.SettleAsync();
        Assert.Equal([400, 500, 600], Heights(shell));
        Assert.Equal(3, shell.Controller.State.PageCount);
        shell.Controller.GoToPage(1);
        await shell.SettleAsync();
        Assert.Equal('G', ColorOf(shell, 1));
    });

    [Fact]
    public void Rotating_a_page_lays_it_out_quarter_turned_and_undo_turns_it_back() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ColoredPages());
        EditHistory history = shell.Controller.Annotations!.History!;
        using var organizer = new PageOrganizer(shell.Controller.Session!, history);

        Assert.True(organizer.Rotate([0], 1));
        await shell.SettleAsync();
        PageMetrics first = shell.Layout.GetPageMetrics(0);
        Assert.Equal((400, 300), ((int)first.Width, (int)first.Height));
        Assert.Equal('R', ColorOf(shell, 0));

        Assert.True(history.Undo());
        await shell.SettleAsync();
        first = shell.Layout.GetPageMetrics(0);
        Assert.Equal((300, 400), ((int)first.Width, (int)first.Height));
    });

    [Fact]
    public void The_organizer_keys_move_the_selection_and_the_selected_pages_in_a_grid_of_columns() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ColoredPages());
        using var organizer = new PageOrganizer(shell.Controller.Session!, shell.Controller.Annotations!.History);
        var grid = new OrganizerGrid(100, 140, 20, 20);
        grid.Update(400, organizer.PageCount); // three columns
        Assert.Equal(3, grid.Columns);

        Assert.True(organizer.HandleKey(InputKey.ArrowRight, InputModifiers.None, grid.Columns));
        Assert.Equal([0], organizer.Selected.Order());
        Assert.True(organizer.HandleKey(InputKey.ArrowRight, InputModifiers.Shift, grid.Columns));
        Assert.Equal([0, 1], organizer.Selected.Order());

        Assert.True(organizer.HandleKey(InputKey.ArrowRight, InputModifiers.Control, grid.Columns)); // red and green after blue
        await shell.SettleAsync();
        Assert.Equal([600, 400, 500], Heights(shell));
        Assert.Equal([1, 2], organizer.Selected.Order());

        Assert.True(organizer.HandleKey(InputKey.Delete, InputModifiers.None, grid.Columns));
        await shell.SettleAsync();
        Assert.Equal([600], Heights(shell));
        Assert.Equal(1, shell.Controller.State.PageCount);
    });

    [Fact]
    public void The_grid_fits_columns_to_its_width_and_places_cells_and_gaps()
    {
        var grid = new OrganizerGrid(100, 140, 20, 20);
        Assert.True(grid.Update(390, 7)); // 20 + 100 + 20 + 100 + 20 + 100 + 20 = 380: three columns
        Assert.Equal(3, grid.Columns);
        Assert.Equal(3, grid.Rows);
        Assert.Equal(380, grid.ContentWidth);
        Assert.Equal(20 + (3 * 140) + (2 * 20) + 20, grid.ContentHeight);
        Assert.False(grid.Update(390, 7));

        Assert.Equal(new LayoutRectangle(20, 20, 100, 140), grid.CellBounds(0));
        Assert.Equal(new LayoutRectangle(260, 180, 100, 140), grid.CellBounds(5));
        Assert.Equal(new LayoutRectangle(0, 20, 20, 140), grid.GapBounds(0));
        Assert.Equal(new LayoutRectangle(120, 180, 20, 140), grid.GapBounds(4)); // before page 5, the second of row 2
        Assert.Equal(new LayoutRectangle(120, 340, 20, 140), grid.GapBounds(7)); // after the last page (the first of row 3)

        grid.Update(10, 7); // never fewer than one column
        Assert.Equal(1, grid.Columns);
        grid.Update(double.NaN, 7); // no width yet: the columns stay
        Assert.Equal(1, grid.Columns);
    }

    [Fact]
    public void The_grid_hit_tests_pages_and_finds_the_gap_a_drop_goes_to()
    {
        var grid = new OrganizerGrid(100, 140, 20, 20);
        grid.Update(390, 7);

        Assert.Equal(0, grid.HitTest(30, 30));
        Assert.Equal(4, grid.HitTest(150, 200));
        Assert.Equal(-1, grid.HitTest(130, 30)); // between cells
        Assert.Equal(-1, grid.HitTest(10, 10)); // the padding
        Assert.Equal(-1, grid.HitTest(150, 360)); // past the last page

        Assert.Equal(0, grid.GapAt(25, 60)); // the left half of page 1
        Assert.Equal(1, grid.GapAt(100, 60)); // the right half of page 1
        Assert.Equal(1, grid.GapAt(130, 60)); // the space between pages 1 and 2
        Assert.Equal(3, grid.GapAt(370, 60)); // past the end of row 1: after page 3
        Assert.Equal(4, grid.GapAt(130, 250)); // between pages 4 and 5
        Assert.Equal(7, grid.GapAt(300, 400)); // past the last page
        Assert.Equal(7, grid.GapAt(300, 2000)); // below the grid: the last row
        Assert.Equal(0, grid.GapAt(-50, -50));

        var empty = new OrganizerGrid(100, 140, 20, 20);
        empty.Update(390, 0);
        Assert.Equal(0, empty.GapAt(100, 100));
        Assert.Equal(0, empty.ContentHeight);
        Assert.Equal((0, 0), empty.VisiblePages(0, 500));
    }

    [Fact]
    public void The_grid_lists_the_pages_on_screen_with_a_row_of_margin()
    {
        var grid = new OrganizerGrid(100, 140, 20, 20);
        grid.Update(390, 30); // ten rows, 160 apart from y = 20

        Assert.Equal((0, 9), grid.VisiblePages(0, 200)); // rows 1 and 2 on screen, and row 3
        Assert.Equal((9, 12), grid.VisiblePages(660, 300)); // rows 5 to 6 on screen, rows 4 and 7 around them
        Assert.Equal((27, 3), grid.VisiblePages(5000, 300)); // scrolled past the end: the last row
    }

    [Fact]
    public void A_drag_moves_the_selection_when_it_starts_on_a_selected_page_and_the_page_alone_otherwise()
    {
        HashSet<int> selected = [4, 1, 2];
        Assert.Equal([1, 2, 4], OrganizerGrid.PagesToMove(selected, 2));
        Assert.Equal([3], OrganizerGrid.PagesToMove(selected, 3));
    }

    [Fact]
    public void Thumbnails_follow_their_pages_through_a_move_and_a_delete_and_a_rotation_draws_them_again() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ColoredPages());
        EditHistory history = shell.Controller.Annotations!.History!;
        using var organizer = new PageOrganizer(shell.Controller.Session!, history);
        var changes = new List<PagesChangedEventArgs>();
        organizer.PagesChanged += (_, e) => changes.Add(e);
        string?[] images = ["red", "green", "blue"];

        organizer.Move([2], 0);
        images = OrganizerGrid.Remap(images, changes[^1]);
        Assert.Equal(["blue", "red", "green"], images);

        organizer.InsertBlank(1);
        images = OrganizerGrid.Remap(images, changes[^1]);
        Assert.Equal(["blue", null, "red", "green"], images);

        organizer.Delete([0]);
        images = OrganizerGrid.Remap(images, changes[^1]);
        Assert.Equal([null, "red", "green"], images);

        organizer.Rotate([1], 1); // every page stays where it was: which one turned is not said, so all are drawn again
        images = OrganizerGrid.Remap(images, changes[^1]);
        Assert.Equal([null, null, null], images);
        await shell.SettleAsync();
    });

    [Fact]
    public void A_drag_near_an_edge_scrolls_the_grid_a_step_toward_it_within_its_content()
    {
        Assert.Equal(100, OrganizerGrid.AutoScroll(100, 200, 400, 1000)); // the middle
        Assert.Equal(80, OrganizerGrid.AutoScroll(100, -10, 400, 1000)); // past the top edge: full speed up
        Assert.Equal(110, OrganizerGrid.AutoScroll(100, 376, 400, 1000)); // half way into the bottom zone
        Assert.Equal(0, OrganizerGrid.AutoScroll(5, 0, 400, 1000)); // not above the top
        Assert.Equal(1000, OrganizerGrid.AutoScroll(995, 400, 400, 1000)); // nor past the end
        Assert.Equal(0, OrganizerGrid.AutoScroll(0, 400, 400, 0)); // content that fits does not scroll
    }

    [Fact]
    public void Thumbnails_and_gaps_name_pages_by_their_labels() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Corpus.Bytes("page-labels.pdf"));
        using var organizer = new PageOrganizer(shell.Controller.Session!);
        Assert.Equal("1", OrganizerGrid.Label(null, 0));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (organizer.Labels is null)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromMinutes(1), "The labels were not read.");
            await shell.SettleAsync();
        }

        Assert.Equal("iii", OrganizerGrid.Label(organizer, 2));
        Assert.Equal("Insert a blank page before page IV", OrganizerGrid.GapName(organizer, 5, 12));
        Assert.Equal("Insert a blank page after page Cover", OrganizerGrid.GapName(organizer, 12, 12));
    });

    private static byte[] ColoredPages()
    {
        using PdfDocument document = PdfDocument.Create();
        for (int i = 0; i < Colors.Length; i++)
        {
            PdfPage page = document.Pages.Add(new PdfRectangle(0, 0, 300, 400 + (i * 100)));
            using PdfCanvas canvas = page.CreateCanvas();
            canvas.SetFillColor(PdfColor.FromRgb(Colors[i].R, Colors[i].G, Colors[i].B));
            canvas.Rectangle(0, 0, 300, 400 + (i * 100));
            canvas.Fill();
        }

        document.Pages.RemoveAt(0); // the page a new document starts with
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static int[] Heights(Shell shell) =>
        [.. Enumerable.Range(0, shell.Layout.PageCount).Select(page => (int)Math.Round(shell.Layout.GetPageMetrics(page).Height))];

    // The color at the center of a page as the view draws it: R, G or B for a saturated red, green or blue, '?' otherwise.
    private static char ColorOf(Shell shell, int page)
    {
        Shell.Pixels frame = shell.Draw();
        LayoutRectangle bounds = shell.Layout.PageToViewport(shell.Viewport, page, shell.Layout.GetPageMetrics(page).CropBox);
        double top = Math.Max(bounds.Y, 0);
        double bottom = Math.Min(bounds.Bottom, frame.Height);
        Assert.True(bottom - top > 4, $"page {page} is not on screen");
        int x = Math.Clamp((int)(bounds.X + (bounds.Width / 2)), 0, frame.Width - 1);
        int y = (int)((top + bottom) / 2);
        uint pixel = frame[x, y];
        (uint r, uint g, uint b) = ((pixel >> 16) & 0xFF, (pixel >> 8) & 0xFF, pixel & 0xFF);
        return r > 180 && g < 80 && b < 80 ? 'R' : g > 150 && r < 80 && b < 80 ? 'G' : b > 180 && r < 80 && g < 80 ? 'B' : '?';
    }
}
