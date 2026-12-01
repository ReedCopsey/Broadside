using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Broadside.TestSupport;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The compare view (#680): two views scrolled together, the changes list, and the overlay mode.</summary>
public sealed class CompareViewTests
{
    [Fact]
    public Task Scrolling_one_view_brings_the_other_to_the_paired_page_and_the_list_steps_through_the_changes() => Ui.RunAsync(async () =>
    {
        using var compare = new PdfCompareView { Options = ViewerHarness.Options(ViewerThreading.Cooperative) };
        var window = new Window { Width = 1000, Height = 700, Content = compare };
        window.Show();
        try
        {
            await using DocumentSession original = DocumentSession.Open(Corpus.Path("compare-original.pdf"), ViewerHarness.Options(ViewerThreading.Cooperative));
            await using DocumentSession revised = DocumentSession.Open(Corpus.Path("compare-revised.pdf"), ViewerHarness.Options(ViewerThreading.Cooperative));
            await compare.CompareAsync(original, revised, TestContext.Current.CancellationToken);
            await UntilAsync(() => compare.Comparison!.IsComplete && Find<Button>(compare, "compare-change").Count == 3);
            await UntilAsync(() => ((IDocumentViewer)compare.RevisedView).PageCount == 3 && ((IDocumentViewer)compare.OriginalView).PageCount == 2);

            // The original's second page pairs with the revision's third (the revision inserted its second).
            compare.OriginalView.GoToPage(1);
            await UntilAsync(() => ((IDocumentViewer)compare.RevisedView).PageIndex == 2);

            // The revision's inserted page: the original stays on the page before it, under the no-matching-page placeholder.
            compare.RevisedView.GoToPage(1);
            await UntilAsync(() => ((IDocumentViewer)compare.OriginalView).PageIndex == 0);
            await UntilAsync(() => ((IDocumentViewer)compare.RevisedView).PageIndex == 1);
            Assert.True(Find<TextBlock>(compare, "compare-original-placeholder").Single().IsVisible);

            // Zoom follows too.
            compare.OriginalView.ZoomBy(1.5);
            await UntilAsync(() => Math.Abs(((IDocumentViewer)compare.RevisedView).Zoom - ((IDocumentViewer)compare.OriginalView).Zoom) < 1e-3);

            // The list and the next button step through the changes in page order.
            Assert.Equal("Page 1: \"delivery.\" replaced by \"acceptance.\"", Label(Find<Button>(compare, "compare-change")[0]));
            Click(Find<Button>(compare, "compare-next").Single());
            Assert.Equal(CompareChangeKind.Replaced, compare.CurrentChange!.Kind);
            Click(Find<Button>(compare, "compare-change")[2]);
            Assert.Equal(CompareChangeKind.PageInserted, compare.CurrentChange!.Kind);
            await UntilAsync(() => ((IDocumentViewer)compare.RevisedView).PageIndex == 1);
            Assert.Equal("3 changes", Find<TextBlock>(compare, "compare-status").Single().Text);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Overlay_mode_draws_both_pages_of_a_pair_in_one_image_and_the_slider_fades_the_revision() => Ui.RunAsync(async () =>
    {
        using var compare = new PdfCompareView { Options = ViewerHarness.Options(ViewerThreading.Cooperative) };
        var window = new Window { Width = 500, Height = 700, Content = compare };
        window.Show();
        try
        {
            await using DocumentSession original = DocumentSession.Open(Corpus.Path("compare-original.pdf"), ViewerHarness.Options(ViewerThreading.Cooperative));
            await using DocumentSession revised = DocumentSession.Open(Corpus.Path("compare-revised.pdf"), ViewerHarness.Options(ViewerThreading.Cooperative));
            await compare.CompareAsync(original, revised, TestContext.Current.CancellationToken);
            Click(Find<Button>(compare, "compare-overlay").Single());
            await UntilAsync(() => compare.OverlayImage is not null);
            Assert.Equal(CompareMode.Overlay, compare.Mode);
            Assert.False(compare.OriginalView.IsEffectivelyVisible);
            Assert.True(Find<Slider>(compare, "compare-opacity").Single().IsVisible);

            var first = compare.OverlayImage;
            compare.OverlayOpacity = 0;
            await UntilAsync(() => !ReferenceEquals(first, compare.OverlayImage));
            Click(Find<Button>(compare, "compare-side-by-side").Single());
            Assert.True(compare.OriginalView.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "The compare view did not get there in time.");
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private static string? Label(Button button) => AutomationProperties.GetName(button);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static List<T> Find<T>(ILogical root, string automationId)
        where T : Control =>
        root.GetLogicalDescendants().OfType<T>().Where(control => AutomationProperties.GetAutomationId(control) == automationId).ToList();
}
