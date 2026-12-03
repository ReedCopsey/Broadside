using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>
/// The WPF view's reading mode (issue #693) on an STA thread: the switch reads the page in view into rows of native text blocks, headings
/// carry their UI Automation heading level, list items their depth, the text follows the reflow text scale, and switching back keeps
/// the page.
/// </summary>
public sealed class ReflowViewTests
{
    [Fact]
    public void The_reading_mode_shows_the_page_as_text_blocks_with_heading_levels_and_list_depths() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Shell.CorpusFile("layout-headings-lists.pdf"), Shell.Options());
        using PdfView view = await PdfViewTests.ShowAsync(session);
        using var toolbar = new ViewerToolbar(view, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Reading]));
        var reading = (ViewerToggleCommand)toolbar.Find(ViewerCommandIds.ReadingMode)!;

        reading.IsChecked = true;
        await WaitForAsync(() => view.ReflowItems.Any(item => item.Block is not null));
        Assert.Equal(ViewMode.Reflow, view.ViewMode);
        Assert.True(view.ReflowHost.IsVisible || view.ReflowHost.Visibility == System.Windows.Visibility.Visible);

        ReflowItem title = view.ReflowItems.First(item => item.Block is { Kind: ReflowBlockKind.Heading });
        var heading = (TextBlock)view.BuildReflowRow(title);
        Assert.Equal("Headings and Lists", new TextRange(heading.ContentStart, heading.ContentEnd).Text);
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(heading));
        double size = heading.FontSize;

        ReflowItem nested = view.ReflowItems.First(item => item.Block is { Kind: ReflowBlockKind.ListItem, Level: 3 });
        var item = (TextBlock)view.BuildReflowRow(nested);
        Assert.Equal("i. a roman item at the third level", new TextRange(item.ContentStart, item.ContentEnd).Text);
        Assert.Equal(16 + 40, item.Margin.Left);

        // The zoom commands scale the text in the reading mode.
        view.ZoomBy(2);
        Assert.Equal(2, view.ReflowTextScale);
        Assert.Equal(size * 2, ((TextBlock)view.BuildReflowRow(title)).FontSize, 3);

        reading.IsChecked = false;
        await PdfViewTests.SettleAsync(view);
        Assert.Equal(ViewMode.Pages, view.ViewMode);
        Assert.Equal(System.Windows.Visibility.Collapsed, view.ReflowHost.Visibility);
        Assert.Equal(0, view.State.PageIndex);
    });

    [Fact]
    public void A_click_on_a_reading_mode_link_raises_ActionRequested_with_its_address() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Shell.CorpusFile("layout-tagged.pdf"), Shell.Options());
        using PdfView view = await PdfViewTests.ShowAsync(session);
        var raised = new List<ViewerActionEventArgs>();
        view.ActionRequested += (_, e) => raised.Add(e);

        view.ViewMode = ViewMode.Reflow;
        await WaitForAsync(() => view.ReflowItems.Any(item => item.Block is not null));

        ReflowItem row = view.ReflowItems.First(item => item.Block?.Spans.Any(span => span.Link is not null) == true);
        var text = (TextBlock)view.BuildReflowRow(row);
        Hyperlink link = Assert.Single(text.Inlines.OfType<Hyperlink>());
        Assert.Equal("report", new TextRange(link.ContentStart, link.ContentEnd).Text);
        Assert.Equal("Open https://example.com/report", link.ToolTip);

        link.RaiseEvent(new System.Windows.RoutedEventArgs(Hyperlink.ClickEvent, link));

        ViewerActionEventArgs action = Assert.Single(raised);
        Assert.Equal(new Uri("https://example.com/report"), action.Uri);
        Assert.Equal(PdfActionKind.Uri, action.Kind);
    });

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int i = 0; i < 3000 && !condition(); i++)
        {
            await Sta.YieldAsync();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.True(condition(), "the reading mode did not read the page");
    }
}
