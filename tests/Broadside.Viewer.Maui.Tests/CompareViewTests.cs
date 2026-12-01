using Broadside.TestSupport;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>The compare view (#680) with real <see cref="PdfView"/>s and no platform: synced scrolling, the changes list and the overlay mode.</summary>
[Collection(HeavyTestCollection.Name)] // installs a process-wide dispatcher for its views: nothing runs beside it
public sealed class CompareViewTests
{
    [Fact]
    public void Scrolling_one_view_brings_the_other_to_the_paired_page_and_the_list_steps_through_the_changes() => UiThread.Run(async () =>
    {
        PdfToolbarTests.ManualDispatcher.Install();
        using var compare = new PdfCompareView { Options = Shell.Options() };
#pragma warning disable CS0618 // sizes the views without a platform: Layout raises SizeAllocated, which each view resizes from
        compare.OriginalView.Layout(new Rect(0, 0, 400, 600));
        compare.RevisedView.Layout(new Rect(0, 0, 400, 600));
#pragma warning restore CS0618
        await using DocumentSession original = DocumentSession.Open(Corpus.Path("compare-original.pdf"), Shell.Options());
        await using DocumentSession revised = DocumentSession.Open(Corpus.Path("compare-revised.pdf"), Shell.Options());
        await compare.CompareAsync(original, revised, TestContext.Current.CancellationToken);
        await compare.Comparison!.Completion.WaitAsync(TestContext.Current.CancellationToken);
        await SettleAsync(compare);

        // The original's second page pairs with the revision's third: the revision inserted its second.
        compare.OriginalView.GoToPage(1);
        await SettleAsync(compare);
        Assert.Equal(2, compare.RevisedView.State.PageIndex);

        // The revision's inserted page: the original stays on the page before it, under the no-matching-page placeholder.
        compare.RevisedView.GoToPage(1);
        await SettleAsync(compare);
        Assert.Equal(0, compare.OriginalView.State.PageIndex);
        Assert.True(Find<Label>(compare, "compare-original-placeholder").Single().IsVisible);

        // The list holds the changes in page order; the next button steps to the first.
        List<Button> items = Find<Button>(compare, "compare-change");
        Assert.Equal(3, items.Count);
        Assert.Equal("Page 1: \"delivery.\" replaced by \"acceptance.\"", items[0].Text);
        Click(Find<Button>(compare, "compare-next").Single());
        Assert.Equal(CompareChangeKind.Replaced, compare.CurrentChange!.Kind);

        // Overlay mode draws the first pair into one image.
        Click(Find<Button>(compare, "compare-overlay").Single());
        for (int i = 0; i < 500 && compare.OverlayPng.IsEmpty; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.Equal(CompareMode.Overlay, compare.Mode);
        Assert.False(compare.OverlayPng.IsEmpty);
    });

    private static async Task SettleAsync(PdfCompareView compare)
    {
        for (int i = 0; i < 3; i++)
        {
            await PdfToolbarTests.SettleAsync(compare.OriginalView);
            await PdfToolbarTests.SettleAsync(compare.RevisedView);
        }
    }

    private static void Click(Button button) => ((IButtonController)button).SendClicked();

    private static List<T> Find<T>(Element root, string automationId)
        where T : Element =>
        [.. ((Microsoft.Maui.IVisualTreeElement)root).GetVisualTreeDescendants().OfType<T>().Where(element => element.AutomationId == automationId)];
}
