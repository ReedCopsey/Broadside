using Broadside.TestSupport;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>The side panels (#636 in the Windows Forms shell) bound to a real <see cref="PdfView"/> on an STA thread.</summary>
public sealed class SidebarPanelTests
{
    [Fact]
    public void The_layers_panel_hides_a_layer_in_the_view_and_reset_shows_it_again() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("optional-content-pages.pdf"), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var panel = new PdfLayersPanel { Viewer = host.View, Dock = DockStyle.Left, Width = 240 };
        host.Form.Controls.Add(panel);
        await panel.Sidebar!.Loading;
        await host.SettleAsync();
        List<CheckBox> boxes = [.. Find<CheckBox>(panel, "layer")];
        Assert.Equal(4, boxes.Count);
        Assert.False(boxes[2].Enabled); // Draft is locked

        boxes[0].Checked = false;
        await host.SettleAsync();
        Assert.NotNull(session.OptionalContentState);

        Find<Button>(panel, "layers-reset").Single().PerformClick();
        Assert.Null(session.OptionalContentState);
    });

    [Fact]
    public void The_thumbnails_panel_shows_a_page_on_click() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(4), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var panel = new PdfThumbnailsPanel { Viewer = host.View, Dock = DockStyle.Left, Width = 200 };
        host.Form.Controls.Add(panel);
        await panel.Sidebar!.Loading;
        await host.SettleAsync();
        Assert.Equal(4, panel.PageCount);

        Find<Button>(panel, "thumbnail").ElementAt(2).PerformClick();
        await host.SettleAsync();
        Assert.Equal(2, host.View.State.PageIndex);
    });

    [Fact]
    public void The_sidebar_hands_an_attachment_to_the_app_and_switches_tabs() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("embedded-files.pdf"), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var sidebar = new PdfSidebar { Viewer = host.View, SelectedPanel = SidebarPanels.Attachments, Dock = DockStyle.Left, Width = 260 };
        host.Form.Controls.Add(sidebar);
        await sidebar.Sidebar!.Loading;
        await host.SettleAsync();
        var opened = new TaskCompletionSource<AttachmentOpeningEventArgs>();
        sidebar.AttachmentOpening += (_, e) => opened.TrySetResult(e);

        Find<Button>(sidebar, "attachment-save").First().PerformClick();

        AttachmentOpeningEventArgs args = await opened.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal((AttachmentAction.Save, "dätä.csv"), (args.Action, args.Item.FileName));

        // The tab buttons switch the panel shown.
        Find<CheckBox>(sidebar, "sidebar-tab-outline").Single().PerformClickForTests();
        Assert.Equal(SidebarPanels.Outline, sidebar.SelectedPanel);
        Assert.Empty(Find<Button>(sidebar, "attachment-save"));
    });

    private static IEnumerable<T> Find<T>(Control root, string name)
        where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T match && child.Name == name)
            {
                yield return match;
            }

            foreach (T inner in Find<T>(child, name))
            {
                yield return inner;
            }
        }
    }
}

/// <summary>Clicks a check box as the mouse does (Windows Forms gives check boxes no PerformClick).</summary>
internal static class CheckBoxClicks
{
    public static void PerformClickForTests(this CheckBox box) =>
        typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(box, [EventArgs.Empty]);
}
