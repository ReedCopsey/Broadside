using Broadside.TestSupport;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>
/// The MAUI view's reading mode (issue #693) without a platform: the switch reads the page in view into rows of native labels, headings
/// carry their semantic level, list items their depth, the text follows the reflow text scale, and switching back keeps the page.
/// </summary>
[Collection(HeavyTestCollection.Name)] // installs a process-wide dispatcher for its view: nothing runs beside it
public sealed class ReflowViewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_reading_mode_shows_the_page_as_labels_with_heading_levels_and_list_depths() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("layout-headings-lists.pdf"), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        using var toolbar = new ViewerToolbar(view, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Reading]));
        var reading = (ViewerToggleCommand)toolbar.Find(ViewerCommandIds.ReadingMode)!;
        Assert.True(reading.IsEnabled);

        reading.IsChecked = true;
        await WaitForAsync(() => view.ReflowItems.Any(item => item.Block is not null));
        Assert.Equal(ViewMode.Reflow, view.ViewMode);
        Assert.True(view.ReflowList!.IsVisible);

        ReflowItem title = view.ReflowItems.First(item => item.Block is { Kind: ReflowBlockKind.Heading });
        var heading = (Label)view.BuildReflowRow(title);
        Assert.Equal("Headings and Lists", heading.FormattedText.ToString());
        Assert.Equal(SemanticHeadingLevel.Level1, SemanticProperties.GetHeadingLevel(heading));
        Assert.Equal(FontAttributes.Bold, heading.FormattedText.Spans[0].FontAttributes);
        double size = heading.FormattedText.Spans[0].FontSize;

        ReflowItem nested = view.ReflowItems.First(item => item.Block is { Kind: ReflowBlockKind.ListItem, Level: 3 });
        var item = (Label)view.BuildReflowRow(nested);
        Assert.Equal("i. a roman item at the third level", item.FormattedText.ToString());
        Assert.Equal(16 + 40, item.Margin.Left); // two levels in

        // The zoom commands scale the text in the reading mode.
        view.ZoomBy(2);
        Assert.Equal(2, view.ReflowTextScale);
        Assert.Equal(size * 2, ((Label)view.BuildReflowRow(title)).FormattedText.Spans[0].FontSize, 3);

        reading.IsChecked = false;
        await PdfToolbarTests.SettleAsync(view);
        Assert.Equal(ViewMode.Pages, view.ViewMode);
        Assert.False(view.ReflowList.IsVisible);
        Assert.Equal(0, view.State.PageIndex);
    });

    [Fact]
    public void A_scan_page_is_shown_as_its_image_with_a_note() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("dct-baseline.pdf"), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);

        view.ViewMode = ViewMode.Reflow;
        await WaitForAsync(() => view.ReflowItems.Any(item => item.Block is not null));

        ReflowItem page = Assert.Single(view.ReflowItems, item => item.Block is not null);
        Assert.Equal(ReflowBlockKind.PageImage, page.Block!.Kind);
        var figure = (VerticalStackLayout)view.BuildReflowRow(page);
        Assert.Equal("Page 1", SemanticProperties.GetDescription((Image)figure[0]));
        Assert.Equal("This page has no text to reflow, so it is shown as an image.", ((Label)figure[1]).Text);
    });

    [Fact]
    public void A_tap_on_a_reading_mode_link_raises_ActionRequested_with_its_address() => UiThread.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Corpus.Bytes("layout-tagged.pdf"), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        var raised = new List<ViewerActionEventArgs>();
        view.ActionRequested += (_, e) => raised.Add(e);

        view.ViewMode = ViewMode.Reflow;
        await WaitForAsync(() => view.ReflowItems.Any(item => item.Block is not null));

        ReflowItem row = view.ReflowItems.First(item => item.Block?.Spans.Any(span => span.Link is not null) == true);
        var label = (Label)view.BuildReflowRow(row);
        Span link = Assert.Single(label.FormattedText.Spans, span => span.GestureRecognizers.Count > 0);
        Assert.Equal("report", link.Text);
        Assert.Equal(TextDecorations.Underline, link.TextDecorations);

        var tap = (TapGestureRecognizer)link.GestureRecognizers[0];
        tap.Command!.Execute(null);

        ViewerActionEventArgs action = Assert.Single(raised);
        Assert.Equal(new Uri("https://example.com/report"), action.Uri);
        Assert.Equal(PdfActionKind.Uri, action.Kind);
        Assert.NotNull(action.Annotation);
    });

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int i = 0; i < 3000 && !condition(); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(condition(), "the reading mode did not read the page");
    }
}
