using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using AvaloniaPixelSize = Avalonia.PixelSize;
using TileBitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Avalonia;

/// <summary>
/// A compare view (issue #680): two <see cref="PdfView"/>s showing an original and its revision side by side (stacked on a narrow
/// control), scrolled and zoomed together through the comparison's page pairs, with the changed text highlighted on both sides, a
/// list of the changes to step through, and an overlay mode that draws both pages of a pair in one image, the original red and the
/// revision cyan, with an opacity slider.
/// </summary>
/// <remarks>
/// Not a spec feature; the comparison is <see cref="DocumentComparison"/>'s. Call <see cref="CompareAsync(DocumentSession, DocumentSession, System.Threading.CancellationToken)"/>
/// with two open sessions (the view does not close them) or <see cref="CompareFilesAsync"/>
/// with two paths (the view opens, owns and closes them, each with half its usual concurrency, since two documents are open). Every
/// text comes from <see cref="ViewerStrings"/> (keys <c>compare.*</c>) and every color from the views' <see cref="ViewerTheme"/>.
/// </remarks>
public sealed class PdfCompareView : ContentControl, IDisposable
{
    /// <summary>The width under which the two views are stacked instead of side by side, in device-independent pixels.</summary>
    public const double NarrowWidth = 640;

    private readonly Grid _views = new();
    private readonly Border _originalCell;
    private readonly Border _revisedCell;
    private readonly TextBlock _originalPlaceholder;
    private readonly TextBlock _revisedPlaceholder;
    private readonly Image _overlayImage = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ScrollViewer _overlay;
    private readonly StackPanel _changes = new() { Spacing = 2 };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _opacity = new() { Minimum = 0, Maximum = 1, Value = 1, Width = 120, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _sideBySide;
    private readonly Button _overlayButton;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly TextBlock _opacityLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _changesHeading = new() { FontWeight = FontWeight.SemiBold, Margin = new Thickness(4) };
    private DocumentSession? _ownedOriginal;
    private DocumentSession? _ownedRevised;
    private CompareOverlay? _overlayRenderer;
    private CancellationTokenSource? _overlayRender;
    private int _listedChanges = -1;
    private bool _stacked;
    private bool _refreshPosted;
    private bool _disposed;
    private CompareMode _mode;

    /// <summary>Creates an empty compare view; call <see cref="CompareAsync(DocumentSession, DocumentSession, System.Threading.CancellationToken)"/>.</summary>
    public PdfCompareView()
    {
        _originalPlaceholder = Placeholder("compare-original-placeholder");
        _revisedPlaceholder = Placeholder("compare-revised-placeholder");
        _originalCell = new Border { Child = new Panel { Children = { OriginalView, _originalPlaceholder } } };
        _revisedCell = new Border { Child = new Panel { Children = { RevisedView, _revisedPlaceholder } } };
        AutomationProperties.SetAutomationId(OriginalView, "compare-original");
        AutomationProperties.SetAutomationId(RevisedView, "compare-revised");
        _overlay = new ScrollViewer { Content = _overlayImage, IsVisible = false, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        AutomationProperties.SetAutomationId(_overlayImage, "compare-overlay-image");
        _views.Children.Add(_originalCell);
        _views.Children.Add(_revisedCell);
        _views.Children.Add(_overlay);

        _sideBySide = ToolButton("compare-side-by-side", () => Mode = CompareMode.SideBySide);
        _overlayButton = ToolButton("compare-overlay", () => Mode = CompareMode.Overlay);
        _previous = ToolButton("compare-previous", () => PreviousChange());
        _next = ToolButton("compare-next", () => NextChange());
        AutomationProperties.SetAutomationId(_status, "compare-status");
        AutomationProperties.SetAutomationId(_opacity, "compare-opacity");
        _opacity.PropertyChanged += (_, e) =>
        {
            if (e.Property == global::Avalonia.Controls.Primitives.RangeBase.ValueProperty)
            {
                OverlayOpacity = _opacity.Value;
            }
        };
        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(4),
            Children = { _sideBySide, _overlayButton, _previous, _next, _status, _opacityLabel, _opacity },
        };
        var list = new DockPanel { Width = 260 };
        DockPanel.SetDock(_changesHeading, Dock.Top);
        list.Children.Add(_changesHeading);
        list.Children.Add(new ScrollViewer { Content = _changes });
        var body = new DockPanel();
        DockPanel.SetDock(list, Dock.Right);
        body.Children.Add(list);
        body.Children.Add(_views);
        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(body);
        Content = root;
        OriginalView.StateChanged += (_, _) => UpdatePlaceholders();
        RevisedView.StateChanged += (_, _) => UpdatePlaceholders();
        LayoutViews(stacked: false);
        ApplyText();
    }

    /// <summary>Raised on the UI thread when the comparison starts, as changes arrive, and when the current change or the mode changes.</summary>
    public event EventHandler? ComparisonChanged;

    /// <summary>Gets the view showing the original.</summary>
    public PdfView OriginalView { get; } = new();

    /// <summary>Gets the view showing the revision.</summary>
    public PdfView RevisedView { get; } = new();

    /// <summary>Gets the comparison shown, or <see langword="null"/> before <see cref="CompareAsync(DocumentSession, DocumentSession, System.Threading.CancellationToken)"/>.</summary>
    public DocumentComparison? Comparison { get; private set; }

    /// <summary>Gets what keeps the two views on paired pages at the same zoom, or <see langword="null"/> before a comparison.</summary>
    public CompareViewSync? Sync { get; private set; }

    /// <summary>Gets the change last stepped to or picked from the list, or <see langword="null"/>.</summary>
    public CompareChange? CurrentChange { get; private set; }

    /// <summary>Gets or sets the options sessions opened from paths use, and the views' text, culture and theme.</summary>
    public ViewerOptions? Options
    {
        get => OriginalView.Options;
        set
        {
            OriginalView.Options = value;
            RevisedView.Options = value;
            ApplyText();
        }
    }

    /// <summary>Gets or sets what the next comparison compares; <see langword="null"/> for the defaults.</summary>
    public CompareOptions? CompareOptions { get; set; }

    /// <summary>Gets or sets how the documents are shown. Default <see cref="CompareMode.SideBySide"/>.</summary>
    public CompareMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value)
            {
                return;
            }

            _mode = value;
            bool overlay = value == CompareMode.Overlay;
            _originalCell.IsVisible = !overlay;
            _revisedCell.IsVisible = !overlay;
            _overlay.IsVisible = overlay;
            _opacity.IsVisible = overlay;
            _opacityLabel.IsVisible = overlay;
            if (overlay)
            {
                _ = RenderOverlayAsync();
            }

            ComparisonChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets or sets how strongly the revision shows in overlay mode, from 0 to 1. Default 1.</summary>
    public double OverlayOpacity
    {
        get => _overlayRenderer?.Opacity ?? _opacity.Value;
        set
        {
            double opacity = Math.Clamp(value, 0, 1);
            _opacity.Value = opacity;
            if (_overlayRenderer is { } renderer && renderer.Opacity != opacity)
            {
                renderer.Opacity = opacity;
                _ = RenderOverlayAsync();
            }
        }
    }

    /// <summary>Gets the position in <see cref="DocumentComparison.Pages"/> of the page pair overlay mode shows: the original view's page's pair.</summary>
    public int OverlayPair => Comparison?.GetPairIndex(DocumentSide.Original, ((IDocumentViewer)OriginalView).PageIndex) is { } pair and >= 0 ? pair : 0;

    /// <summary>Gets the image overlay mode drew last, or <see langword="null"/>.</summary>
    public WriteableBitmap? OverlayImage => _overlayImage.Source as WriteableBitmap;

    /// <summary>Compares two open documents and shows them; the view leaves the sessions open.</summary>
    /// <param name="original">The original.</param>
    /// <param name="revised">The revision.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    /// <returns>A task that completes once the pages are aligned (the changes keep arriving).</returns>
    public async Task CompareAsync(DocumentSession original, DocumentSession revised, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(revised);
        Reset();
        OriginalView.Session = original;
        RevisedView.Session = revised;
        DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, CompareOptions, cancellationToken).ConfigureAwait(true);
        Comparison = comparison;
        _overlayRenderer = new CompareOverlay(comparison) { Opacity = _opacity.Value };
        OriginalView.Controller.SetComparison(comparison, DocumentSide.Original);
        RevisedView.Controller.SetComparison(comparison, DocumentSide.Revised);
        Sync = new CompareViewSync(comparison, OriginalView, RevisedView);
        comparison.Changed += OnComparisonChanged;
        Refresh();
        if (_mode == CompareMode.Overlay)
        {
            await RenderOverlayAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Opens two documents, compares them and shows them; the view closes them when it compares again or is disposed.</summary>
    /// <param name="originalPath">The original's file.</param>
    /// <param name="revisedPath">The revision's file.</param>
    /// <param name="cancellationToken">Stops the opening and the comparison.</param>
    /// <returns>A task that completes once the pages are aligned.</returns>
    public async Task CompareFilesAsync(string originalPath, string revisedPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(originalPath);
        ArgumentNullException.ThrowIfNull(revisedPath);
        ViewerOptions options = Options ?? new ViewerOptions();
        int concurrency = options.MaxConcurrency;
        options.WithMaxConcurrency(Math.Max(1, concurrency / 2)); // two documents open at once: half the tile budget each
        DocumentSession original, revised;
        try
        {
            original = await DocumentSession.OpenAsync(originalPath, options, cancellationToken).ConfigureAwait(true);
            try
            {
                revised = await DocumentSession.OpenAsync(revisedPath, options, cancellationToken).ConfigureAwait(true);
            }
            catch
            {
                await original.DisposeAsync().ConfigureAwait(true);
                throw;
            }
        }
        finally
        {
            options.WithMaxConcurrency(concurrency);
        }

        await CompareAsync(original, revised, cancellationToken).ConfigureAwait(true);
        _ownedOriginal = original;
        _ownedRevised = revised;
    }

    /// <summary>Steps to the next change and shows it in both views.</summary>
    /// <returns>The change, or <see langword="null"/> when there is none after the current one.</returns>
    public CompareChange? NextChange() => GoTo(Comparison?.Next(CurrentChange));

    /// <summary>Steps to the previous change and shows it in both views.</summary>
    /// <returns>The change, or <see langword="null"/> when there is none before the current one.</returns>
    public CompareChange? PreviousChange() => GoTo(Comparison?.Previous(CurrentChange));

    /// <summary>Shows a change in both views and makes it current.</summary>
    /// <param name="change">The change; <see langword="null"/> does nothing.</param>
    /// <returns><paramref name="change"/>.</returns>
    public CompareChange? GoTo(CompareChange? change)
    {
        if (change is null || Sync is null)
        {
            return null;
        }

        CurrentChange = change;
        Sync.Reveal(change);
        UpdatePlaceholders();
        RebuildList(force: true);
        if (_mode == CompareMode.Overlay)
        {
            _ = RenderOverlayAsync();
        }

        ComparisonChanged?.Invoke(this, EventArgs.Empty);
        return change;
    }

    /// <summary>Stops the comparison and closes the sessions the view opened.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Reset();
        _overlayRender?.Dispose();
        OriginalView.Dispose();
        RevisedView.Dispose();
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        bool stacked = e.NewSize.Width < NarrowWidth;
        if (stacked != _stacked)
        {
            LayoutViews(stacked);
        }
    }

    /// <inheritdoc/>
    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        _overlayRender?.Cancel();
    }

    private void Reset()
    {
        _overlayRender?.Cancel();
        if (Comparison is { } old)
        {
            old.Changed -= OnComparisonChanged;
            old.Dispose();
        }

        Sync?.Dispose();
        Sync = null;
        Comparison = null;
        CurrentChange = null;
        _overlayRenderer = null;
        _listedChanges = -1;
        OriginalView.Controller.SetComparison(null, DocumentSide.Original);
        RevisedView.Controller.SetComparison(null, DocumentSide.Revised);
        _ownedOriginal?.Dispose();
        _ownedRevised?.Dispose();
        _ownedOriginal = null;
        _ownedRevised = null;
    }

    private void LayoutViews(bool stacked)
    {
        _stacked = stacked;
        _views.RowDefinitions.Clear();
        _views.ColumnDefinitions.Clear();
        if (stacked)
        {
            _views.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            _views.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        }
        else
        {
            _views.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _views.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        Grid.SetRow(_originalCell, 0);
        Grid.SetColumn(_originalCell, 0);
        Grid.SetRow(_revisedCell, stacked ? 1 : 0);
        Grid.SetColumn(_revisedCell, stacked ? 0 : 1);
        Grid.SetRowSpan(_overlay, stacked ? 2 : 1);
        Grid.SetColumnSpan(_overlay, stacked ? 1 : 2);
    }

    private void OnComparisonChanged(object? sender, EventArgs e)
    {
        // Raised on a worker: repaint the highlights now (any thread), and refresh the list once on the UI thread.
        OriginalView.Controller.RepaintOverlays();
        RevisedView.Controller.RepaintOverlays();
        if (!_refreshPosted)
        {
            _refreshPosted = true;
            Dispatcher.UIThread.Post(() =>
            {
                _refreshPosted = false;
                Refresh();
            });
        }
    }

    private void Refresh()
    {
        if (_disposed || Comparison is not { } comparison)
        {
            return;
        }

        int count = comparison.Changes.Count;
        _status.Text = comparison.IsComplete ? Text("compare.status.done", count) : Text("compare.status.comparing", count);
        RebuildList(force: false);
        UpdatePlaceholders();
        ComparisonChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RebuildList(bool force)
    {
        if (Comparison is not { } comparison)
        {
            return;
        }

        IReadOnlyList<CompareChange> changes = comparison.Changes;
        if (!force && changes.Count == _listedChanges)
        {
            return;
        }

        _listedChanges = changes.Count;
        _changes.Children.Clear();
        if (changes.Count == 0)
        {
            _changes.Children.Add(SidebarKit.Text(Text("compare.changes.empty"), SidebarTextStyle.Hint, automationId: "compare-changes-empty"));
            return;
        }

        ViewerTheme theme = ViewTheme;
        foreach (CompareChange change in changes)
        {
            CompareChange item = change;
            var button = (Button)SidebarKit.Button(comparison.Describe(change), "compare-change", () => GoTo(item), selected: ReferenceEquals(change, CurrentChange));
            button.BorderBrush = new SolidColorBrush(Color.FromUInt32(ViewerTheme.WithAlpha(theme.GetCompareColor(change.Kind), 0xFF)));
            button.BorderThickness = new Thickness(4, 0, 0, 0);
            _changes.Children.Add(button);
        }
    }

    private void UpdatePlaceholders()
    {
        _originalPlaceholder.IsVisible = Unpaired(DocumentSide.Revised, RevisedView);
        _revisedPlaceholder.IsVisible = Unpaired(DocumentSide.Original, OriginalView);

        // A page the other side does not have: the other view shows the nearest pair before it, under a placeholder.
        bool Unpaired(DocumentSide side, IDocumentViewer view)
        {
            if (Comparison is not { } comparison || view.PageCount == 0)
            {
                return false;
            }

            int pair = comparison.GetPairIndex(side, view.PageIndex);
            return pair >= 0 && pair < comparison.Pages.Count
                && (side == DocumentSide.Original ? comparison.Pages[pair].RevisedPage : comparison.Pages[pair].OriginalPage) is null;
        }
    }

    private async Task RenderOverlayAsync()
    {
        if (_overlayRenderer is not { } renderer || Comparison is not { } comparison || comparison.Pages.Count == 0)
        {
            return;
        }

        if (_overlayRender is { } previous)
        {
            await previous.CancelAsync().ConfigureAwait(true);
        }

        var render = new CancellationTokenSource();
        _overlayRender = render;
        int pair = CurrentChange is { } change
            ? comparison.GetPairIndex(change.RevisedPage is { } r ? DocumentSide.Revised : DocumentSide.Original, change.RevisedPage ?? change.OriginalPage ?? 0)
            : OverlayPair;
        double width = Math.Max(_overlay.Bounds.Width, 200);
        PagePair pages = comparison.Pages[Math.Max(0, pair)];
        DocumentSession session = pages.OriginalPage is null ? comparison.Revised : comparison.Original;
        PageMetrics metrics = await session.GetPageMetricsAsync(pages.OriginalPage ?? pages.RevisedPage ?? 0, render.Token).ConfigureAwait(true);
        double scale = Math.Clamp((width - 16) / Math.Max(metrics.Width, 1), 0.1, 4) * ((TopLevel.GetTopLevel(this)?.RenderScaling) ?? 1);
        var surface = new ImageSurface();
        try
        {
            await renderer.RenderPageAsync(Math.Max(0, pair), scale, surface, render.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (render.IsCancellationRequested)
        {
            return;
        }

        if (!render.IsCancellationRequested && surface.Image is { } image)
        {
            (_overlayImage.Source as IDisposable)?.Dispose();
            _overlayImage.Source = image;
            ComparisonChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyText()
    {
        SetLabel(_sideBySide, "compare.sideBySide");
        SetLabel(_overlayButton, "compare.overlay");
        SetLabel(_previous, "compare.previous");
        SetLabel(_next, "compare.next");
        _opacityLabel.Text = Text("compare.opacity");
        AutomationProperties.SetName(_opacity, Text("compare.opacity"));
        _changesHeading.Text = Text("compare.changes");
        _originalPlaceholder.Text = Text("compare.noPage");
        _revisedPlaceholder.Text = Text("compare.noPage");
        AutomationProperties.SetName(OriginalView, Text("compare.original"));
        AutomationProperties.SetName(RevisedView, Text("compare.revised"));
        ViewerTheme theme = ViewTheme;
        var chrome = new SolidColorBrush(Color.FromUInt32(theme.Chrome));
        var chromeText = new SolidColorBrush(Color.FromUInt32(theme.ChromeText));
        foreach (TextBlock placeholder in new[] { _originalPlaceholder, _revisedPlaceholder })
        {
            placeholder.Background = chrome;
            placeholder.Foreground = chromeText;
        }

        _opacity.IsVisible = _mode == CompareMode.Overlay;
        _opacityLabel.IsVisible = _mode == CompareMode.Overlay;
        FlowDirection = ShellText.IsRightToLeft(OriginalView) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        OriginalView.FlowDirection = FlowDirection.LeftToRight; // pages are never mirrored
        RevisedView.FlowDirection = FlowDirection.LeftToRight;
        _listedChanges = -1;
        RebuildList(force: true);
    }

    private ViewerTheme ViewTheme => ViewerThemeKeys.Resolve(Options?.Theme, OriginalView);

    private string Text(string key, params ReadOnlySpan<object?> arguments) => ShellText.Get(OriginalView, key, arguments);

    private void SetLabel(Button button, string key)
    {
        button.Content = Text(key);
        AutomationProperties.SetName(button, Text(key));
    }

    private static Button ToolButton(string automationId, Action click)
    {
        var button = new Button { Padding = new Thickness(8, 4) };
        AutomationProperties.SetAutomationId(button, automationId);
        button.Click += (_, _) => click();
        return button;
    }

    private static TextBlock Placeholder(string automationId)
    {
        var text = new TextBlock
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
            Padding = new Thickness(8, 4),
        };
        AutomationProperties.SetAutomationId(text, automationId);
        return text;
    }

    /// <summary>Takes an overlay render on the UI thread into an Avalonia bitmap.</summary>
    private sealed class ImageSurface : IRenderSurface
    {
        public WriteableBitmap? Image { get; private set; }

        public unsafe void Present(Tile tile, TileBitmap pixels)
        {
            var image = new WriteableBitmap(new AvaloniaPixelSize(pixels.Width, pixels.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (ILockedFramebuffer target = image.Lock())
            {
                int rowBytes = pixels.Width * 4;
                for (int y = 0; y < pixels.Height; y++)
                {
                    pixels.GetRow(y)[..rowBytes].CopyTo(new Span<byte>((byte*)target.Address + ((long)y * target.RowBytes), rowBytes));
                }
            }

            Image?.Dispose();
            Image = image;
        }
    }
}
