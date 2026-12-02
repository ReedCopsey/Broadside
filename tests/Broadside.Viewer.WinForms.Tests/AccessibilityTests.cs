using FormsRole = System.Windows.Forms.AccessibleRole;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>The view's accessible objects on an STA thread (#676's acceptance: page text in reading order, the tagged structure).</summary>
public sealed class AccessibilityTests
{
    [Fact]
    public void The_accessible_objects_expose_each_loaded_page_with_its_text_in_reading_order() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Shell.CorpusFile("tagged-structure.pdf"), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);

        AccessibleObject root = host.View.AccessibilityObject;
        Assert.Equal(FormsRole.Document, root.Role);
        Assert.Equal("Document", root.Name);
        AccessibleObject page = Assert.Single(Children(root), child => child.Name == "Page 1");
        Assert.Equal(FormsRole.Pane, page.Role);
        Assert.Equal("Page1", page.Help);
        Assert.Equal(ReadingOrderTests.TaggedStructureText, page.Value);
        Assert.Same(root, page.Parent);
        Assert.False(page.Bounds.IsEmpty);

        // The tree under the page mirrors the structure in reading order: a section holding a level-1 heading, a paragraph, a list and a table.
        AccessibleObject section = Assert.Single(Children(page));
        AccessibleObject[] blocks = Children(section);
        Assert.Equal("Broadside", blocks[0].Name);
        Assert.Equal(FormsRole.StaticText, blocks[0].Role);
        Assert.Equal("A paragraph with a link.", blocks[1].Name);
        Assert.Equal(FormsRole.List, blocks[2].Role);
        Assert.Equal(FormsRole.Table, blocks[3].Role);
        Assert.Equal(["Name", "Value"], Children(Children(blocks[3])[0]).Select(cell => cell.Name));
        Assert.Same(section, blocks[0].Parent);
        Assert.Same(blocks[1], blocks[0].Navigate(System.Windows.Forms.AccessibleNavigation.Next));

        // Objects are kept while their page stays loaded, so a client's references stay valid across frames.
        host.View.RunFrame();
        Assert.Same(page, Assert.Single(Children(root), child => child.Name == "Page 1"));
    });

    [Fact]
    public void Selecting_a_node_with_focus_moves_the_bridges_focus_and_the_view_reports_it_focused() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Shell.CorpusFile("tagged-structure.pdf"), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        AccessibleObject page = Assert.Single(Children(host.View.AccessibilityObject), child => child.Name == "Page 1");
        AccessibleObject heading = Children(Assert.Single(Children(page)))[0];

        heading.Select(AccessibleSelection.TakeFocus);
        await host.SettleAsync();

        Assert.Same(((PdfViewAccessibleObject.NodeAccessibleObject)heading).Node, host.View.Accessibility!.Focus);
        Assert.True((heading.State & System.Windows.Forms.AccessibleStates.Focused) != 0);
        Assert.Same(heading, host.View.AccessibilityObject.GetFocused());
    });

    private static AccessibleObject[] Children(AccessibleObject parent) =>
        [.. Enumerable.Range(0, parent.GetChildCount()).Select(i => parent.GetChild(i)!)];
}
