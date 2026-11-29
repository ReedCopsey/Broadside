// CA1849: the tests build and save small in-memory files synchronously. CA2025: the organizer, not the test, disposes the file it is handed.
#pragma warning disable CA1849, CA2025
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>
/// The page organizer control (#654) over a real <see cref="PdfView"/> in the headless harness: its thumbnails, selection by click and
/// keyboard, drag reorder, the hover rotate button, the "+" gaps, the commands, "Insert from file", and the view laying its pages out
/// again after each change and after undo.
/// </summary>
public sealed class PageOrganizerViewTests
{
    [Fact]
    public Task The_organizer_lists_the_pages_draws_their_thumbnails_and_follows_the_views_document() => Ui.RunAsync(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), ViewerHarness.Options(ViewerThreading.Cooperative));
        using ViewerHarness viewer = await OpenAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        Window window = Show(organizer);
        try
        {
            Assert.NotNull(organizer.Organizer);
            Assert.Same(session, organizer.Organizer.Session);
            Assert.Equal(["Page 1", "Page 2", "Page 3"], organizer.Thumbnails.Select(AutomationProperties.GetName));
            Assert.Equal(4, organizer.Gaps.Count);
            Assert.Equal(3, organizer.Columns);
            await UntilAsync(viewer, () => organizer.RenderedCount == 3);

            // Another document: a new organizer over it.
            PageOrganizer first = organizer.Organizer;
            viewer.Viewer.Session = null;
            viewer.Viewer.Source = ViewerHarness.CorpusFile("page-tree-inherited.pdf");
            await viewer.SettleAsync();
            Assert.NotSame(first, organizer.Organizer);
            Assert.Equal(2, organizer.Organizer!.PageCount);
            Assert.Equal(2, organizer.Thumbnails.Count);
            Assert.False(first.CanEdit); // disposed
            await UntilAsync(viewer, () => organizer.RenderedCount == 2);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Clicks_select_and_keys_move_and_delete_pages_and_the_view_follows_and_undo_restores() => Ui.RunAsync(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), ViewerHarness.Options(ViewerThreading.Cooperative));
        using ViewerHarness viewer = await OpenAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        Window window = Show(organizer);
        try
        {
            PageOrganizer model = organizer.Organizer!;
            Click(window, organizer, 0);
            Assert.Equal([0], model.Selected.Order());
            Click(window, organizer, 2, RawInputModifiers.Control);
            Assert.Equal([0, 2], model.Selected.Order());
            Click(window, organizer, 1, RawInputModifiers.Shift);
            Assert.Equal([1, 2], model.Selected.Order());
            Assert.Equal(1, model.FocusedPage);

            // Right arrow: the next page alone. Ctrl+Left: that page one place back.
            Key(window, global::Avalonia.Input.Key.Right);
            Assert.Equal([2], model.Selected.Order());
            Key(window, global::Avalonia.Input.Key.Left, RawInputModifiers.Control);
            Assert.Equal([1, 3, 2], Widths(session));
            await viewer.SettleAsync();
            Assert.Equal(3, viewer.Viewer.State.PageCount);
            Assert.Equal(3, viewer.Layout.PageCount);

            // Delete: the selected page goes, from the document, the grid and the view's layout.
            Assert.Single(model.Selected);
            Key(window, global::Avalonia.Input.Key.Delete);
            Assert.Equal(2, session.PageCount);
            await viewer.SettleAsync();
            Assert.Equal(2, organizer.Thumbnails.Count);
            Assert.Equal(2, viewer.Viewer.State.PageCount);
            Assert.Equal(2, viewer.Layout.PageCount);

            // The view's edit history undoes both steps.
            EditHistory history = viewer.Viewer.Annotations!.History!;
            Assert.True(history.Undo());
            Assert.True(history.Undo());
            await viewer.SettleAsync();
            Assert.Equal([1, 2, 3], Widths(session));
            Assert.Equal(3, organizer.Thumbnails.Count);
            Assert.Equal(3, viewer.Viewer.State.PageCount);
            Assert.Equal(3, viewer.Layout.PageCount);
            await UntilAsync(viewer, () => organizer.RenderedCount == 3);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Dragging_a_thumbnail_moves_the_page_to_the_gap_under_the_pointer() => Ui.RunAsync(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), ViewerHarness.Options(ViewerThreading.Cooperative));
        using ViewerHarness viewer = await OpenAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        Window window = Show(organizer);
        try
        {
            Point from = Center(window, organizer, 0);
            Rect last = FrameIn(window, organizer, 2);
            var to = new Point(last.Right - 4, last.Center.Y);
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(new Point((from.X + to.X) / 2, from.Y), RawInputModifiers.LeftMouseButton);
            window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Assert.Equal(3, organizer.DropGap); // after the last page
            window.MouseUp(to, MouseButton.Left);
            Assert.Equal(-1, organizer.DropGap);

            Assert.Equal([2, 3, 1], Widths(session));
            await viewer.SettleAsync();
            Assert.Equal(3, viewer.Layout.PageCount);
            Assert.Equal([200, 300, 100], Enumerable.Range(0, 3).Select(page => (int)viewer.Layout.GetPageMetrics(page).Width));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task The_rotate_button_the_gaps_and_the_commands_edit_pages_and_undo_restores_them() => Ui.RunAsync(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), ViewerHarness.Options(ViewerThreading.Cooperative));
        using ViewerHarness viewer = await OpenAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        Window window = Show(organizer);
        try
        {
            await UntilAsync(viewer, () => organizer.RenderedCount == 3);

            // The rotate button shows while the pointer is over its thumbnail.
            Button rotate = organizer.RotateButtons[0];
            window.MouseMove(new Point(590, 490)); // off every thumbnail
            Assert.False(rotate.IsVisible);
            window.MouseMove(Center(window, organizer, 0));
            Assert.True(rotate.IsVisible);
            Assert.Equal("Rotate page 1 clockwise", AutomationProperties.GetName(rotate));
            rotate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(90, session.Document.Pages[0].Rotation);
            await UntilAsync(viewer, () => organizer.RenderedCount == 3); // drawn again, turned

            // The "+" after the last page inserts a blank page there.
            Button gap = organizer.Gaps[3];
            Assert.Equal("Insert a blank page at the end", AutomationProperties.GetName(gap));
            gap.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(4, session.PageCount);
            await viewer.SettleAsync();
            Assert.Equal(4, organizer.Thumbnails.Count);
            Assert.Equal(4, viewer.Viewer.State.PageCount);
            Assert.Equal(4, viewer.Layout.PageCount);

            // The commands act on the selection.
            PageOrganizer model = organizer.Organizer!;
            Assert.Equal([3], model.Selected); // the inserted page
            model.ClearSelection();
            Assert.False(organizer.RotateSelected(1)); // nothing selected
            model.Select(1);
            Assert.True(organizer.RotateSelected(-1));
            Assert.Equal(270, session.Document.Pages[1].Rotation);
            Assert.True(organizer.DeleteSelected());
            Assert.Equal([1, 3, 3], Widths(session)); // the blank page takes the size of the page before it
            Assert.Equal(1, organizer.InsertBlank(1));
            Assert.Equal(4, session.PageCount);
            await viewer.SettleAsync();
            Assert.Equal(4, viewer.Layout.PageCount);

            EditHistory history = viewer.Viewer.Annotations!.History!;
            while (history.Undo())
            {
            }

            await viewer.SettleAsync();
            Assert.Equal([1, 2, 3], Widths(session));
            Assert.All(session.Document.Pages, page => Assert.Equal(0, page.Rotation));
            Assert.Equal(3, organizer.Thumbnails.Count);
            Assert.Equal(3, viewer.Layout.PageCount);
            await UntilAsync(viewer, () => organizer.RenderedCount == 3);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Insert_from_file_asks_the_app_for_a_stream_inserts_its_pages_and_disposes_it() => Ui.RunAsync(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Numbered(3), ViewerHarness.Options(ViewerThreading.Cooperative));
        using ViewerHarness viewer = await OpenAsync(session);
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        Window window = Show(organizer);
        try
        {
            // Without a handler, or with one that supplies nothing (a canceled picker), nothing changes.
            await organizer.InsertFromFileAsync(1);
            Stream? file = null;
            var requests = new List<int>();
            organizer.OpenRequested += (_, e) =>
            {
                requests.Add(e.InsertIndex);
                e.File = Task.FromResult(file);
            };
            await organizer.InsertFromFileAsync(1);
            Assert.Equal(3, session.PageCount);

            file = new MemoryStream(Numbered(2, scale: 5));
            await organizer.InsertFromFileAsync(1);
            Assert.Equal([1, 1], requests);
            Assert.Equal([1, 5, 10, 2, 3], Widths(session));
            Assert.False(file.CanRead); // disposed
            await viewer.SettleAsync();
            Assert.Equal(5, organizer.Thumbnails.Count);
            Assert.Equal(5, viewer.Viewer.State.PageCount);
            Assert.Equal(5, viewer.Layout.PageCount);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task<ViewerHarness> OpenAsync(DocumentSession session)
    {
        ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("page-tree-inherited.pdf"));
        viewer.Viewer.Session = session;
        await viewer.SettleAsync();
        Assert.Same(session, viewer.Viewer.CurrentSession);
        return viewer;
    }

    private static Window Show(PdfPageOrganizer organizer)
    {
        var window = new Window { Width = 600, Height = 500, Content = organizer };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    // Lets frames run (the view's tiles first, the thumbnails behind them) until the condition holds.
    private static async Task UntilAsync(ViewerHarness viewer, Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromMinutes(1), "The organizer did not draw its thumbnails.");
            viewer.Tick();
            await Task.Delay(1);
        }
    }

    private static Rect FrameIn(Window window, PdfPageOrganizer organizer, int page)
    {
        Border frame = organizer.Thumbnails[page];
        Point origin = frame.TranslatePoint(default, window) ?? throw new InvalidOperationException("The thumbnail is not in the window.");
        return new Rect(origin, frame.Bounds.Size);
    }

    private static Point Center(Window window, PdfPageOrganizer organizer, int page) => FrameIn(window, organizer, page).Center;

    private static void Click(Window window, PdfPageOrganizer organizer, int page, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Point at = Center(window, organizer, page);
        window.MouseDown(at, MouseButton.Left, modifiers);
        window.MouseUp(at, MouseButton.Left, modifiers);
    }

    private static void Key(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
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
