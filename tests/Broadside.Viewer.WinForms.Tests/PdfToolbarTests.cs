using Broadside.TestSupport;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>The toolbar strip bound to a real <see cref="PdfView"/> on an STA thread (#632 in the Windows Forms shell): page and zoom round trips.</summary>
public sealed class PdfToolbarTests
{
    [Fact]
    public void The_page_commands_and_the_page_box_move_the_view() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(6), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var bar = new PdfToolbar { Viewer = host.View, Dock = DockStyle.Top };
        host.Form.Controls.Add(bar);
        ViewerToolbar toolbar = bar.Toolbar!;
        var page = (ViewerPageCommand)toolbar.Find(ViewerCommandIds.PageNumber)!;
        Assert.Equal(("1", 6), (page.Text, page.PageCount));
        Assert.Equal("1", Item(bar, ViewerCommandIds.PageNumber).Text);

        // A click on the default "next page" button.
        ((ToolStripButton)Item(bar, ViewerCommandIds.PageNext)).PerformClick();
        await host.SettleAsync();
        Assert.Equal(1, host.View.State.PageIndex);
        Assert.Equal("2", page.Text);
        Assert.Equal("2", Item(bar, ViewerCommandIds.PageNumber).Text);

        Assert.True(page.TrySubmit("5"));
        await host.SettleAsync();
        Assert.Equal(4, host.View.State.PageIndex);
        Assert.False(page.TrySubmit("7"));
        await host.SettleAsync();
        Assert.Equal(4, host.View.State.PageIndex);
        Assert.NotNull(page.Error);

        ((ViewerButtonCommand)toolbar.Find(ViewerCommandIds.PagePrevious)!).Execute();
        await host.SettleAsync();
        Assert.Equal(3, host.View.State.PageIndex);
    });

    [Fact]
    public void The_zoom_commands_zoom_the_view_and_the_picker_shows_the_zoom() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var bar = new PdfToolbar { Options = new ViewerToolbarOptions().WithZoomPresets(1, 2), Viewer = host.View };
        host.Form.Controls.Add(bar);
        ViewerToolbar toolbar = bar.Toolbar!;
        var picker = (ViewerChoiceCommand)toolbar.Find(ViewerCommandIds.ZoomMode)!;
        double start = host.View.State.Zoom;

        ((ViewerButtonCommand)toolbar.Find(ViewerCommandIds.ZoomIn)!).Execute();
        await host.SettleAsync();
        Assert.Equal(start * 1.25, host.View.State.Zoom, 3);

        picker.Selected = 4; // 200 %
        await host.SettleAsync();
        Assert.Equal(2, host.View.State.Zoom, 3);
        Assert.Equal((4, "200%"), (picker.Selected, picker.Text));
        Assert.Equal(4, ((ToolStripComboBox)Item(bar, ViewerCommandIds.ZoomMode)).SelectedIndex);

        picker.Selected = 2; // actual size
        await host.SettleAsync();
        Assert.Equal(1, host.View.State.Zoom, 3);
    });

    [Fact]
    public void Compact_options_send_commands_to_the_overflow_and_hidden_ones_have_no_item() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var bar = new PdfToolbar { Viewer = host.View, Options = new ViewerToolbarOptions().WithCompact(true) };
        host.Form.Controls.Add(bar);
        ViewerToolbar toolbar = bar.Toolbar!;

        Assert.Equal(ToolStripItemOverflow.Always, Item(bar, ViewerCommandIds.Rotate).Overflow);
        Assert.Equal(ToolStripItemOverflow.AsNeeded, Item(bar, ViewerCommandIds.PageNext).Overflow);

        toolbar.Find(ViewerCommandIds.Rotate)!.Placement = ViewerCommandPlacement.Hidden;
        Assert.DoesNotContain(bar.Items.Cast<ToolStripItem>(), item => item.Name == ViewerCommandIds.Rotate);

        int shared = 0;
        toolbar.Insert(0, new ViewerButtonCommand("app.share", "Share", () => shared++));
        ((ToolStripButton)Item(bar, "app.share")).PerformClick();
        Assert.Equal(1, shared);

        ((ViewerToggleCommand)toolbar.Find(ViewerCommandIds.DarkMode)!).IsChecked = true;
        await host.SettleAsync();
        Assert.Equal(Rendering.ColorFilter.DarkMode, host.View.ColorFilter);
        Assert.True(((ToolStripButton)Item(bar, ViewerCommandIds.DarkMode)).Checked);
    });

    [Fact]
    public void An_item_factory_replaces_the_default_item_of_a_command() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var bar = new PdfToolbar
        {
            ItemFactory = command => command.Id == ViewerCommandIds.PageNext ? new ToolStripLabel("custom") { Name = command.Id } : null,
            Viewer = host.View,
        };
        host.Form.Controls.Add(bar);

        Assert.IsType<ToolStripLabel>(Item(bar, ViewerCommandIds.PageNext));
        Assert.IsType<ToolStripButton>(Item(bar, ViewerCommandIds.PagePrevious));
    });

    private static ToolStripItem Item(PdfToolbar bar, string id) => bar.Items.Cast<ToolStripItem>().Single(item => item.Name == id);
}
