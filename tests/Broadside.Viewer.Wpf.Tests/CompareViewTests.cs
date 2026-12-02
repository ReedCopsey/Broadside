namespace Broadside.Viewer.Wpf.Tests;

/// <summary>
/// The compare view (#680) over this shell's controllers: the views follow each other's page through the comparison's page pairs, and
/// each draws its side's changes over its tiles in the theme's compare colors.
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
        Assert.Contains(left.Frame.Items.ToArray(), item => item.Kind == ViewerFrame.ItemKind.ToolStroke && item.Image is uint color && color == ViewerTheme.Light.CompareReplaced);
        Assert.Contains(right.Frame.Items.ToArray(), item => item.Kind == ViewerFrame.ItemKind.ToolStroke && item.Image is uint color && color == ViewerTheme.Light.CompareInserted);

        left.Controller.SetComparison(null, DocumentSide.Original, ViewerTheme.Light);
        await left.SettleAsync();
        Assert.Equal(0, left.Count(ViewerFrame.ItemKind.ToolStroke));
    });

    private static async Task SettleAsync(Shell shell, ControllerViewer viewer)
    {
        await shell.SettleAsync();
        viewer.Raise();
    }

    /// <summary>What the shell's <c>PdfView</c> does for <see cref="IDocumentViewer"/> page and zoom, over the controller the test hosts.</summary>
    private sealed class ControllerViewer(Shell shell) : IDocumentViewer
    {
        public event EventHandler? ViewChanged;

        public event EventHandler? ViewportChanged
        {
            add => shell.Controller.ViewportChanged += value;
            remove => shell.Controller.ViewportChanged -= value;
        }

        public bool TryGetPagePoint(double x, double y, out PagePoint point) => shell.Controller.TryGetPagePoint(x, y, out point);

        public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform) => shell.Controller.TryGetPageTransform(pageIndex, out transform);

        public DocumentSession? Session => shell.Controller.Session;

        public int PageIndex => shell.Controller.State.PageIndex;

        public int PageCount => shell.Controller.State.PageCount;

        public double Zoom => shell.Controller.State.Zoom;

        public TextSelection? Selection => null;

        public DocumentSearch? Search => null;

        public AnnotationLayer? Annotations => null;

        public PageLabelTable? PageLabels => null;

        public PageLayoutOptions? LayoutOptions => null;

        public Broadside.Rendering.ColorFilter? ColorFilter { get; set; }

        public void Raise() => ViewChanged?.Invoke(this, EventArgs.Empty);

        public void GoToPage(int pageIndex) => shell.Controller.GoToPage(pageIndex);

        public void NextPage() => GoToPage(PageIndex + 1);

        public void PreviousPage() => GoToPage(PageIndex - 1);

        public void GoTo(ViewTarget target) => shell.Controller.GoTo(target);

        public void ZoomTo(ZoomMode mode) => shell.Controller.ZoomTo(mode);

        public void ZoomBy(double factor) => shell.Controller.ZoomBy(factor);

        public void SetLayout(PageLayoutOptions options) => shell.Controller.SetLayoutOptions(options);

        public void Reveal(int pageIndex, PdfRectangle area) => shell.Controller.Reveal(pageIndex, area);
    }
}
