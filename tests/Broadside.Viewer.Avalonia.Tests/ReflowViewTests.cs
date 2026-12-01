using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>
/// The Avalonia view's reading mode (issue #693), headless: the switch reads the page in view into a virtualized list of selectable text
/// blocks, headings carry their automation heading level and list items their depth, the text follows the reflow text scale, and
/// switching back keeps the page.
/// </summary>
public sealed class ReflowViewTests
{
    [Fact]
    public Task The_reading_mode_shows_the_page_as_text_blocks_with_heading_levels_and_list_depths() => Ui.RunAsync(async () =>
    {
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("layout-headings-lists.pdf"));
        using var toolbar = new ViewerToolbar(viewer.Viewer, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Reading]));
        var reading = (ViewerToggleCommand)toolbar.Find(ViewerCommandIds.ReadingMode)!;

        reading.IsChecked = true;
        for (int i = 0; i < 3000 && !viewer.Viewer.ReflowItems.Any(item => item.Block is not null); i++)
        {
            viewer.Tick();
            await Task.Delay(5);
        }

        await viewer.SettleAsync();
        Assert.Equal(ViewMode.Reflow, viewer.Viewer.ViewMode);
        ListBox list = viewer.Viewer.ReflowList!;
        Assert.True(list.IsVisible);

        // The list realized the first rows: the heading row of page 1 and its title.
        SelectableTextBlock title = list.GetRealizedContainers().SelectMany(container => container.GetLogicalDescendants()).OfType<SelectableTextBlock>().First();
        Assert.Equal("Headings and Lists", Text(title));
        Assert.Equal(1, AutomationProperties.GetHeadingLevel(title));
        Assert.Equal(FontWeight.Bold, title.FontWeight);

        ReflowItem nested = viewer.Viewer.ReflowItems.First(item => item.Block is { Kind: ReflowBlockKind.ListItem, Level: 3 });
        var item = (SelectableTextBlock)viewer.Viewer.BuildReflowRow(nested);
        Assert.Equal("i. a roman item at the third level", Text(item));
        Assert.Equal(16 + 40, item.Margin.Left);

        // The zoom commands scale the text in the reading mode.
        ReflowItem first = viewer.Viewer.ReflowItems.First(row => row.Block is { Kind: ReflowBlockKind.Heading });
        double size = ((SelectableTextBlock)viewer.Viewer.BuildReflowRow(first)).FontSize;
        viewer.Viewer.ZoomBy(2);
        Assert.Equal(2, viewer.Viewer.ReflowTextScale);
        Assert.Equal(size * 2, ((SelectableTextBlock)viewer.Viewer.BuildReflowRow(first)).FontSize, 3);

        reading.IsChecked = false;
        await viewer.SettleAsync();
        Assert.Equal(ViewMode.Pages, viewer.Viewer.ViewMode);
        Assert.False(list.IsVisible);
        Assert.Equal(0, viewer.Viewer.State.PageIndex);
    });

    private static string Text(SelectableTextBlock block) => string.Concat(block.Inlines!.Select(Flatten));

    private static string Flatten(Inline inline) => inline switch
    {
        Run run => run.Text ?? string.Empty,
        Span span => string.Concat(span.Inlines.Select(Flatten)),
        _ => string.Empty,
    };
}
