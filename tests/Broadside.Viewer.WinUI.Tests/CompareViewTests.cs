using static Broadside.Viewer.WinUI.Tests.PdfToolbarTests;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>
/// The compare view (#680) over this shell's controllers: the views follow each other's page through the comparison's page pairs, and
/// each draws its side's changes over its tiles in the theme's compare colors. The control itself needs the platform; this project
/// compiles the shell's platform-free sources only.
/// </summary>
public sealed class CompareViewTests
{
    [Fact]
    public void Scrolling_one_view_brings_the_other_to_the_paired_page_and_each_draws_its_changes() => UiThread.Run(async () =>
    {
        using Shell left = await Shell.OpenAsync(Shell.CorpusFile("compare-original.pdf"));
        using Shell right = await Shell.OpenAsync(Shell.CorpusFile("compare-revised.pdf"));
        var original = new ControllerViewer(left);
        var revised = new ControllerViewer(right);
        using DocumentComparison comparison = await DocumentComparison.CreateAsync(left.Controller.Session!, right.Controller.Session!, cancellationToken: TestContext.Current.CancellationToken);
        await comparison.Completion.WaitAsync(TestContext.Current.CancellationToken);
        using var sync = new CompareViewSync(comparison, original, revised);

        // The original's second page pairs with the revision's third: the revision inserted its second.
        original.GoToPage(1);
        await SettleAsync(left, original);
        await SettleAsync(right, revised);
        Assert.Equal(2, right.Controller.State.PageIndex);

        // Back to the first pair: each view draws its side's change over its first page, in the theme's compare colors.
        original.GoToPage(0);
        await SettleAsync(left, original);
        await SettleAsync(right, revised);
        Assert.Equal(0, right.Controller.State.PageIndex);
        left.Controller.SetComparison(comparison, DocumentSide.Original, ViewerTheme.Light);
        right.Controller.SetComparison(comparison, DocumentSide.Revised, ViewerTheme.Light);
        await left.SettleAsync();
        await right.SettleAsync();
        Assert.Contains(left.Controller.LatestFrame.Items.ToArray(), item => item.Kind == ViewerFrame.ItemKind.ToolStroke && item.Color == ViewerTheme.Light.CompareReplaced);
        Assert.Contains(right.Controller.LatestFrame.Items.ToArray(), item => item.Kind == ViewerFrame.ItemKind.ToolStroke && item.Color == ViewerTheme.Light.CompareInserted);

        left.Controller.SetComparison(null, DocumentSide.Original, ViewerTheme.Light);
        await left.SettleAsync();
        Assert.DoesNotContain(left.Controller.LatestFrame.Items.ToArray(), item => item.Kind == ViewerFrame.ItemKind.ToolStroke);
    });
}
