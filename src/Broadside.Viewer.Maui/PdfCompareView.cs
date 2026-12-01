using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using TileBitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Maui;

/// <summary>
/// A compare view (issue #680): two <see cref="PdfView"/>s showing an original and its revision side by side (stacked on a narrow
/// control), scrolled and zoomed together through the comparison's page pairs, with the changed text highlighted on both sides, a
/// list of the changes to step through, and an overlay mode that draws both pages of a pair in one image, the original red and the
/// revision cyan, with an opacity slider.
/// </summary>
/// <remarks>
/// Not a spec feature; the comparison is <see cref="DocumentComparison"/>'s. Call <see cref="CompareAsync"/> with two open sessions
/// (the view does not close them) or <see cref="CompareFilesAsync"/> with two paths (the view opens, owns and closes them, each with
/// half its usual concurrency, since two documents are open). Every text comes from <see cref="ViewerStrings"/> (keys
/// <c>compare.*</c>) and every color from the views' <see cref="ViewerTheme"/>.
/// </remarks>
public sealed class PdfCompareView : ContentView, IDisposable
{
    /// <summary>The width under which the two views are stacked instead of side by side, in device-independent units.</summary>
    public const double NarrowWidth = 640;

    private readonly Grid _views = [];
    private readonly Grid _originalCell = [];
    private readonly Grid _revisedCell = [];
    private readonly Label _originalPlaceholder;
    private readonly Label _revisedPlaceholder;
    private readonly Image _overlayImage = new() { Aspect = Aspect.AspectFit, AutomationId = "compare-overlay-image" };
    private readonly ScrollView _overlay;
    private readonly VerticalStackLayout _changes = new() { Spacing = 2 };
    private readonly Label _status = new() { VerticalOptions = LayoutOptions.Center, AutomationId = "compare-status" };
    private readonly Slider _opacity = new() { Minimum = 0, Maximum = 1, Value = 1, WidthRequest = 120, AutomationId = "compare-opacity" };
    private readonly Button _sideBySide;
    private readonly Button _overlayButton;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Label _opacityLabel = new() { VerticalOptions = LayoutOptions.Center };
    private readonly Label _changesHeading = new() { FontAttributes = FontAttributes.Bold, Margin = new Thickness(4) };
    private DocumentSession? _ownedOriginal;
    private DocumentSession? _ownedRevised;
    private CompareOverlay? _overlayRenderer;
    private CancellationTokenSource? _overlayRender;
    private int _listedChanges = -1;
    private bool _stacked;
    private bool _refreshPosted;
    private bool _disposed;
    private CompareMode _mode;
    private ViewerOptions? _options;
    private SynchronizationContext? _ui; // the UI thread the comparison started on, where its worker-raised changes are applied

    /// <summary>Creates an empty compare view; call <see cref="CompareAsync"/>.</summary>
    public PdfCompareView()
    {
        _originalPlaceholder = Placeholder("compare-original-placeholder");
        _revisedPlaceholder = Placeholder("compare-revised-placeholder");
        OriginalView.AutomationId = "compare-original";
        RevisedView.AutomationId = "compare-revised";
        _originalCell.Add(OriginalView);
        _originalCell.Add(_originalPlaceholder);
        _revisedCell.Add(RevisedView);
        _revisedCell.Add(_revisedPlaceholder);
        _overlay = new ScrollView { Content = _overlayImage, IsVisible = false };
        _views.Add(_originalCell);
        _views.Add(_revisedCell);
        _views.Add(_overlay);

        _sideBySide = PanelKit.Button(string.Empty, "compare-side-by-side", () => Mode = CompareMode.SideBySide);
        _overlayButton = PanelKit.Button(string.Empty, "compare-overlay", () => Mode = CompareMode.Overlay);
        _previous = PanelKit.Button(string.Empty, "compare-previous", () => PreviousChange());
        _next = PanelKit.Button(string.Empty, "compare-next", () => NextChange());
        _opacity.ValueChanged += (_, e) => OverlayOpacity = e.NewValue;
        var toolbar = new HorizontalStackLayout { Spacing = 6, Margin = new Thickness(4) };
        foreach (View item in new View[] { _sideBySide, _overlayButton, _previous, _next, _status, _opacityLabel, _opacity })
        {
            toolbar.Add(item);
        }

        var list = new Grid { WidthRequest = 260, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        var scroller = new ScrollView { Content = _changes };
        list.Add(_changesHeading, 0, 0);
        list.Add(scroller, 0, 1);

        var root = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
        };
        root.Add(toolbar, 0, 0);
        Grid.SetColumnSpan(toolbar, 2);
        root.Add(_views, 0, 1);
        root.Add(list, 1, 1);
        Content = root;
        OriginalView.StateChanged += (_, _) => UpdatePlaceholders();
        RevisedView.StateChanged += (_, _) => UpdatePlaceholders();
        SizeChanged += (_, _) =>
        {
            bool stacked = Width > 0 && Width < NarrowWidth;
            if (stacked != _stacked)
            {
                LayoutViews(stacked);
            }
        };
        LayoutViews(stacked: false);
        ApplyText();
    }

    /// <summary>Raised on the UI thread when the comparison starts, as changes arrive, and when the current change or the mode changes.</summary>
    public event EventHandler? ComparisonChanged;

    /// <summary>Gets the view showing the original.</summary>
    public PdfView OriginalView { get; } = new();

    /// <summary>Gets the view showing the revision.</summary>
    public PdfView RevisedView { get; } = new();

    /// <summary>Gets the comparison shown, or <see langword="null"/> before <see cref="CompareAsync"/>.</summary>
    public DocumentComparison? Comparison { get; private set; }

    /// <summary>Gets what keeps the two views on paired pages at the same zoom, or <see langword="null"/> before a comparison.</summary>
    public CompareViewSync? Sync { get; private set; }

    /// <summary>Gets the change last stepped to or picked from the list, or <see langword="null"/>.</summary>
    public CompareChange? CurrentChange { get; private set; }

    /// <summary>Gets or sets the options sessions opened from paths use, and the views' text, culture and theme.</summary>
    public ViewerOptions? Options
    {
        get => _options;
        set
        {
            _options = value;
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
            ShowMode();
            if (value == CompareMode.Overlay)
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
            if (_opacity.Value != opacity)
            {
                _opacity.Value = opacity;
            }

            if (_overlayRenderer is { } renderer && renderer.Opacity != opacity)
            {
                renderer.Opacity = opacity;
                _ = RenderOverlayAsync();
            }
        }
    }

    /// <summary>Gets the PNG overlay mode drew last; empty before the first.</summary>
    public ReadOnlyMemory<byte> OverlayPng { get; private set; }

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
        _ui = SynchronizationContext.Current;
        OriginalView.Session = original;
        RevisedView.Session = revised;
        DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, CompareOptions, cancellationToken).ConfigureAwait(true);
        Comparison = comparison;
        _overlayRenderer = new CompareOverlay(comparison) { Opacity = _opacity.Value };
        OriginalView.Controller.SetComparison(comparison, DocumentSide.Original, ViewTheme);
        RevisedView.Controller.SetComparison(comparison, DocumentSide.Revised, ViewTheme);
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

    /// <summary>Stops the comparison, closes the sessions the view opened and disposes both views.</summary>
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

    private ViewerTheme ViewTheme => ViewerTheme.Resolve(Options?.Theme, OriginalView.ColorFilter == Broadside.Rendering.ColorFilter.DarkMode);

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
        OriginalView.Controller.SetComparison(null, DocumentSide.Original, ViewTheme);
        RevisedView.Controller.SetComparison(null, DocumentSide.Revised, ViewTheme);
        _ownedOriginal?.Dispose();
        _ownedRevised?.Dispose();
        _ownedOriginal = null;
        _ownedRevised = null;
    }

    private void ShowMode()
    {
        bool overlay = _mode == CompareMode.Overlay;
        _originalCell.IsVisible = !overlay;
        _revisedCell.IsVisible = !overlay;
        _overlay.IsVisible = overlay;
        _opacity.IsVisible = overlay;
        _opacityLabel.IsVisible = overlay;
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
            void Run()
            {
                _refreshPosted = false;
                Refresh();
            }

            // Never inline: the event comes from a worker, and MAUI elements are touched on the UI thread only.
            if (_ui is { } ui)
            {
                ui.Post(static state => ((Action)state!)(), (Action)Run);
            }
            else if (Dispatcher is { } dispatcher)
            {
                dispatcher.Dispatch(Run);
            }
            else
            {
                _refreshPosted = false; // no UI thread to post to: the next refresh on the UI thread shows the changes
            }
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
        _changes.Clear();
        if (changes.Count == 0)
        {
            _changes.Add(new Label { Text = Text("compare.changes.empty"), Opacity = 0.7, AutomationId = "compare-changes-empty" });
            return;
        }

        ViewerTheme theme = ViewTheme;
        foreach (CompareChange change in changes)
        {
            CompareChange item = change;
            Button button = PanelKit.Button(comparison.Describe(change), "compare-change", () => GoTo(item));
            button.BorderColor = Color(ViewerTheme.WithAlpha(theme.GetCompareColor(change.Kind), 0xFF));
            button.BorderWidth = ReferenceEquals(change, CurrentChange) ? 3 : 1;
            _changes.Add(button);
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
            ? comparison.GetPairIndex(change.RevisedPage is not null ? DocumentSide.Revised : DocumentSide.Original, change.RevisedPage ?? change.OriginalPage ?? 0)
            : comparison.GetPairIndex(DocumentSide.Original, ((IDocumentViewer)OriginalView).PageIndex);
        pair = Math.Max(0, pair);
        PagePair pages = comparison.Pages[pair];
        DocumentSession session = pages.OriginalPage is null ? comparison.Revised : comparison.Original;
        try
        {
            PageMetrics metrics = await session.GetPageMetricsAsync(pages.OriginalPage ?? pages.RevisedPage ?? 0, render.Token).ConfigureAwait(true);
            double width = Math.Max(_views.Width, 200);
            double scale = Math.Clamp((width - 16) / Math.Max(metrics.Width, 1), 0.1, 4) * 2; // sharp on high-density screens
            var surface = new PngSurface();
            await renderer.RenderPageAsync(pair, scale, surface, render.Token).ConfigureAwait(true);
            if (!render.IsCancellationRequested && surface.Png is { } png)
            {
                OverlayPng = png;
                _overlayImage.Source = ImageSource.FromStream(() => new MemoryStream(png));
                ComparisonChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException) when (render.IsCancellationRequested)
        {
            // A newer render replaced this one.
        }
    }

    private void ApplyText()
    {
        _sideBySide.Text = Text("compare.sideBySide");
        _overlayButton.Text = Text("compare.overlay");
        _previous.Text = Text("compare.previous");
        _next.Text = Text("compare.next");
        _opacityLabel.Text = Text("compare.opacity");
        SemanticProperties.SetDescription(_opacity, Text("compare.opacity"));
        _changesHeading.Text = Text("compare.changes");
        _originalPlaceholder.Text = Text("compare.noPage");
        _revisedPlaceholder.Text = Text("compare.noPage");
        SemanticProperties.SetDescription(OriginalView, Text("compare.original"));
        SemanticProperties.SetDescription(RevisedView, Text("compare.revised"));
        ViewerTheme theme = ViewTheme;
        foreach (Label placeholder in new[] { _originalPlaceholder, _revisedPlaceholder })
        {
            placeholder.TextColor = Color(theme.ChromeText);
            placeholder.BackgroundColor = Color(theme.Chrome);
        }

        ShowMode();
        FlowDirection = ViewerStrings.IsRightToLeft(((IDocumentViewer)OriginalView).Culture) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        OriginalView.FlowDirection = FlowDirection.LeftToRight; // pages are never mirrored
        RevisedView.FlowDirection = FlowDirection.LeftToRight;
        RebuildList(force: true);
    }

    private string Text(string key, params ReadOnlySpan<object?> arguments) => ((IDocumentViewer)OriginalView).GetText(key, arguments);

    private static Color Color(uint argb) => Microsoft.Maui.Graphics.Color.FromUint(argb);

    private static Label Placeholder(string automationId) => new()
    {
        IsVisible = false,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Start,
        Margin = new Thickness(8),
        Padding = new Thickness(8, 4),
        AutomationId = automationId,
    };

    /// <summary>Takes an overlay render as a PNG an <see cref="Image"/> shows.</summary>
    private sealed class PngSurface : IRenderSurface
    {
        public byte[]? Png { get; private set; }

        public void Present(Tile tile, TileBitmap pixels)
        {
            using var stream = new MemoryStream();
            pixels.SavePng(stream);
            Png = stream.ToArray();
        }
    }
}
