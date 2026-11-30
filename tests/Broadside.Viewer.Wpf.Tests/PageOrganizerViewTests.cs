// CA1849: the tests build and save small in-memory files synchronously. CA2025: the organizer, not the test, disposes the file it is handed.
#pragma warning disable CA1849, CA2025
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Broadside.TestSupport;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>
/// The page organizer control (#654) over a real <see cref="PdfView"/> on an STA thread: its thumbnails, selection, keys and drag
/// reorder (through the handlers its mouse and key events call), the rotate button, the "+" gaps, the commands, "Insert from file",
/// and the view laying its pages out again after each change and after undo.
/// </summary>
public sealed class PageOrganizerViewTests
{
    [Fact]
    public void The_organizer_lists_the_pages_and_draws_their_thumbnails() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = view };
        Window window = Show(organizer);
        try
        {
            Assert.NotNull(organizer.Organizer);
            Assert.Same(session, organizer.Organizer.Session);
            Assert.Equal(["Page 1", "Page 2", "Page 3"], organizer.Thumbnails.Select(AutomationProperties.GetName));
            Assert.Equal(4, organizer.Gaps.Count);
            Assert.Equal("Insert a blank page at the end", AutomationProperties.GetName(organizer.Gaps[3]));
            await UntilAsync(view, () => organizer.RenderedCount == 3);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void Clicks_keys_and_drags_select_and_move_pages_and_the_view_follows_and_undo_restores() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = view };
        Window window = Show(organizer);
        try
        {
            PageOrganizer model = organizer.Organizer!;
            Click(organizer, 0, ModifierKeys.None);
            Assert.Equal([0], model.Selected.Order());
            Click(organizer, 2, ModifierKeys.Control);
            Assert.Equal([0, 2], model.Selected.Order());
            Click(organizer, 1, ModifierKeys.Shift);
            Assert.Equal([1, 2], model.Selected.Order());

            // Right arrow: the next page alone. Ctrl+Left: that page one place back.
            Assert.True(organizer.HandleKey(Key.Right, ModifierKeys.None));
            Assert.Equal([2], model.Selected.Order());
            Assert.True(organizer.HandleKey(Key.Left, ModifierKeys.Control));
            Assert.Equal([1, 3, 2], Widths(session));
            await SettleAsync(view);
            Assert.Equal(3, view.State.PageCount);

            // A drag of the first page past the last one's center drops it at the end.
            window.UpdateLayout();
            Rect first = organizer.FrameBounds(0);
            Rect last = organizer.FrameBounds(2);
            var from = new Point(first.Left + (first.Width / 2), first.Top + (first.Height / 2));
            var to = new Point(last.Right - 4, from.Y);
            organizer.PressThumbnail(0, from, ModifierKeys.None);
            organizer.DragThumbnail(to);
            Assert.Equal(3, organizer.DropGap);
            organizer.ReleaseThumbnail(to);
            Assert.Equal(-1, organizer.DropGap);
            Assert.Equal([3, 2, 1], Widths(session));
            await SettleAsync(view);
            Assert.Equal([300, 200, 100], Enumerable.Range(0, 3).Select(page => (int)view.Controller.Zoom!.Layout.GetPageMetrics(page).Width));

            // Delete removes the selected page from the document, the grid and the view's layout.
            model.Select(0);
            Assert.True(organizer.HandleKey(Key.Delete, ModifierKeys.None));
            await SettleAsync(view);
            Assert.Equal(2, organizer.Thumbnails.Count);
            Assert.Equal(2, view.State.PageCount);
            Assert.Equal(2, view.Controller.Zoom!.Layout.PageCount);

            EditHistory history = view.Annotations!.History!;
            while (history.Undo())
            {
            }

            await SettleAsync(view);
            Assert.Equal([1, 2, 3], Widths(session));
            Assert.Equal(3, organizer.Thumbnails.Count);
            Assert.Equal(3, view.State.PageCount);
            Assert.Equal(3, view.Controller.Zoom!.Layout.PageCount);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void The_rotate_button_the_gaps_the_commands_and_insert_from_file_edit_pages() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), Shell.Options());
        using PdfView view = await ShowAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = view };
        Window window = Show(organizer);
        try
        {
            organizer.RotateButtons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(90, session.Document.Pages[0].Rotation);

            organizer.Gaps[3].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(4, session.PageCount);
            await SettleAsync(view);
            Assert.Equal(4, organizer.Thumbnails.Count);
            Assert.Equal(4, view.State.PageCount);

            PageOrganizer model = organizer.Organizer!;
            model.ClearSelection();
            Assert.False(organizer.RotateSelected(1)); // nothing selected
            model.Select(1);
            Assert.True(organizer.RotateSelected(-1));
            Assert.Equal(270, session.Document.Pages[1].Rotation);
            Assert.True(organizer.DeleteSelected());
            Assert.Equal([1, 3, 3], Widths(session)); // the blank page takes the size of the page before it
            Assert.Equal(1, organizer.InsertBlank(1));
            Assert.Equal(4, session.PageCount);

            // Insert from file: the app supplies the stream; the organizer inserts its pages and disposes it.
            var file = new MemoryStream(Numbered(2, scale: 5));
            organizer.OpenRequested += (_, e) => e.File = Task.FromResult<Stream?>(file);
            await organizer.InsertFromFileAsync(4);
            Assert.Equal(6, session.PageCount);
            Assert.Equal([5, 10], Widths(session)[4..]);
            Assert.False(file.CanRead);
            await SettleAsync(view);
            Assert.Equal(6, organizer.Thumbnails.Count);
            Assert.Equal(6, view.State.PageCount);
            Assert.Equal(6, view.Controller.Zoom!.Layout.PageCount);

            EditHistory history = view.Annotations!.History!;
            while (history.Undo())
            {
            }

            await SettleAsync(view);
            Assert.Equal([1, 2, 3], Widths(session));
            Assert.All(session.Document.Pages, page => Assert.Equal(0, page.Rotation));
            Assert.Equal(3, view.State.PageCount);
            Assert.Equal(3, organizer.Thumbnails.Count);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void Thumbnails_show_and_are_named_by_their_page_labels() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("page-labels.pdf"), Shell.Options());
        using PdfView view = await ShowAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = view };
        Window window = Show(organizer);
        try
        {
            await UntilAsync(view, () => organizer.Labels[0] == "i");
            Assert.Equal(["i", "ii", "iii", "1", "2", "IV"], organizer.Labels.Take(6));
            Assert.Equal("Page IV", AutomationProperties.GetName(organizer.Thumbnails[5]));
            Assert.Equal("Rotate page Cover clockwise", AutomationProperties.GetName(organizer.RotateButtons[11]));
            Assert.Equal("Insert a blank page before page ii", AutomationProperties.GetName(organizer.Gaps[1]));

            Assert.Equal(0, organizer.InsertBlank(0));
            await UntilAsync(view, () => organizer.Labels.Count == 13 && organizer.Labels[12] == "Cover");
            Assert.Equal("i", organizer.Labels[0]);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void A_drag_near_the_bottom_edge_scrolls_the_grid_and_the_drop_follows() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(30), Shell.Options());
        using PdfView view = await ShowAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = view };
        Window window = Show(organizer);
        try
        {
            window.UpdateLayout();
            ScrollViewer scroller = organizer.Scroller;
            Assert.True(scroller.ScrollableHeight > 0);
            Rect first = organizer.FrameBounds(0);
            var from = new Point(first.Left + (first.Width / 2), first.Top + (first.Height / 2));
            organizer.PressThumbnail(0, from, ModifierKeys.None);
            organizer.DragThumbnail(new Point(from.X, from.Y + 20));
            Assert.False(organizer.AutoScrolling); // not near an edge
            var bottom = new Point(scroller.ViewportWidth / 2, scroller.ViewportHeight - 2); // the grid starts at the viewport's top
            organizer.DragThumbnail(bottom);
            Assert.True(organizer.AutoScrolling);
            int gap = organizer.DropGap;

            Assert.True(organizer.AutoScrollTick());
            Assert.True(scroller.VerticalOffset > 0);
            while (organizer.AutoScrollTick())
            {
            }

            Assert.False(organizer.AutoScrolling); // stopped at the end
            Assert.Equal(scroller.ScrollableHeight, scroller.VerticalOffset, 3);
            Assert.True(organizer.DropGap > gap);
            organizer.ReleaseThumbnail(new Point(bottom.X, bottom.Y + scroller.VerticalOffset));
            Assert.NotEqual(1, Widths(session)[0]);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void A_warning_of_the_organizer_shows_above_the_grid_until_dismissed() => Sta.Run(async () =>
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
        using var organizer = new PdfPageOrganizer { Viewer = view };
        Window window = Show(organizer);
        try
        {
            Assert.Null(organizer.WarningText);
            organizer.Organizer!.Select(0);
            Assert.True(organizer.RotateSelected(1));
            Assert.Null(organizer.WarningText); // a rotation leaves the structure as it is
            Assert.True(organizer.DeleteSelected());
            Assert.StartsWith("This document is tagged", organizer.WarningText, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    });

    private static Window Show(PdfPageOrganizer organizer)
    {
        var window = new Window
        {
            Content = organizer,
            Width = 600,
            Height = 500,
            Left = 0,
            Top = 0,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
        };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static void Click(PdfPageOrganizer organizer, int page, ModifierKeys modifiers)
    {
        Rect frame = organizer.FrameBounds(page);
        var at = new Point(frame.Left + (frame.Width / 2), frame.Top + (frame.Height / 2));
        organizer.PressThumbnail(page, at, modifiers);
        organizer.ReleaseThumbnail(at);
    }

    private static async Task<PdfView> ShowAsync(DocumentSession session)
    {
        var view = new PdfView();
        view.Measure(new Size(400, 600));
        view.Arrange(new Rect(0, 0, 400, 600));
        view.UpdateLayout();
        view.Session = session;
        await SettleAsync(view);
        Assert.True(view.State.PageCount > 0);
        return view;
    }

    private static async Task SettleAsync(PdfView view)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int quiet = 0;
        while (watch.Elapsed < TimeSpan.FromMinutes(1))
        {
            await Sta.YieldAsync();
            bool more = view.RunFrame();
            bool loading = view.State.IsLoading || view.State.PageCount == 0 || view.Controller.IsLoadingPages;
            quiet = more || loading ? 0 : quiet + 1;
            if (quiet >= 3)
            {
                view.UpdateLayout();
                return;
            }
        }

        Assert.Fail("The view did not settle.");
    }

    // Runs the view's frames (its tiles go first, the thumbnails behind them) until the condition holds.
    private static async Task UntilAsync(PdfView view, Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromMinutes(1), "The organizer did not draw its thumbnails.");
            view.RunFrame();
            await Task.Delay(1);
        }
    }

    private static int[] Widths(DocumentSession session) => [.. session.Document.Pages.Select(page => (int)Math.Round(page.MediaBox.Width / 100))];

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
}
