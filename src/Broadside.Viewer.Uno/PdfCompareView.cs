using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;
using TileBitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Uno;

/// <summary>
/// A compare view (issue #680): two <see cref="PdfView"/>s showing an original and its revision side by side (stacked on a narrow
/// control), scrolled and zoomed together through the comparison's page pairs, with the changed text highlighted on both sides, a
/// list of the changes to step through, and an overlay mode that draws both pages of a pair in one image, the original red and the
/// revision cyan, with an opacity slider.
/// </summary>
/// <remarks>
/// Not a spec feature; the comparison is <see cref="DocumentComparison"/>'s. Call <see cref="CompareAsync"/> with two open sessions
/// (the view does not close them) or <see cref="CompareFilesAsync"/> with two paths (the view opens, owns and closes them, each with
/// half its usual concurrency, since two documents are open). <see cref="Close"/> releases everything. Every text comes from <see cref="ViewerStrings"/> (keys
/// <c>compare.*</c>) and every color from the views' <see cref="ViewerTheme"/>.
/// </remarks>
#pragma warning disable CA1010 // Uno's UIElement enumerates its children; the view adds no collection of its own
public sealed partial class PdfCompareView : UserControl
#pragma warning restore CA1010
{
    /// <summary>The width under which the two views are stacked instead of side by side, in device-independent pixels.</summary>
    public const double NarrowWidth = 640;

    private readonly Grid _views = new();
    private readonly Grid _originalCell = new();
    private readonly Grid _revisedCell = new();
    private readonly TextBlock _originalPlaceholder;
    private readonly TextBlock _revisedPlaceholder;
    private readonly Image _overlayImage = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ScrollViewer _overlay;
    private readonly StackPanel _changes = new() { Spacing = 2 };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _opacity = new() { Minimum = 0, Maximum = 1, StepFrequency = 0.05, Value = 1, Width = 120, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _sideBySide;
    private readonly Button _overlayButton;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly TextBlock _opacityLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _changesHeading = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(4) };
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

    /// <summary>Creates an empty compare view; call <see cref="CompareAsync"/>.</summary>
    public PdfCompareView()
    {
        _originalPlaceholder = Placeholder("compare-original-placeholder");
        _revisedPlaceholder = Placeholder("compare-revised-placeholder");
        _originalCell.Children.Add(OriginalView);
        _originalCell.Children.Add(_originalPlaceholder);
        _revisedCell.Children.Add(RevisedView);
        _revisedCell.Children.Add(_revisedPlaceholder);
        AutomationProperties.SetAutomationId(OriginalView, "compare-original");
        AutomationProperties.SetAutomationId(RevisedView, "compare-revised");
        _overlay = new ScrollViewer { Content = _overlayImage, Visibility = Visibility.Collapsed, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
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
        _opacity.ValueChanged += (_, e) => OverlayOpacity = e.NewValue;
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(4) };
        foreach (UIElement item in new UIElement[] { _sideBySide, _overlayButton, _previous, _next, _status, _opacityLabel, _opacity })
        {
            toolbar.Children.Add(item);
        }

        var list = new Grid { Width = 260 };
        list.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        list.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var scroller = new ScrollViewer { Content = _changes };
        Grid.SetRow(scroller, 1);
        list.Children.Add(_changesHeading);
        list.Children.Add(scroller);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumnSpan(toolbar, 2);
        Grid.SetRow(_views, 1);
        Grid.SetRow(list, 1);
        Grid.SetColumn(list, 1);
        root.Children.Add(toolbar);
        root.Children.Add(_views);
        root.Children.Add(list);
        Content = root;
        OriginalView.StateChanged += (_, _) => UpdatePlaceholders();
        RevisedView.StateChanged += (_, _) => UpdatePlaceholders();
        SizeChanged += (_, e) =>
        {
            bool stacked = e.NewSize.Width < NarrowWidth;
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

    /// <summary>Stops the comparison, closes the sessions the view opened and closes both views for good.</summary>
    public void Close()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Reset();
        _overlayRender?.Dispose();
        CloseView(OriginalView);
        CloseView(RevisedView);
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
        _originalCell.Visibility = overlay ? Visibility.Collapsed : Visibility.Visible;
        _revisedCell.Visibility = overlay ? Visibility.Collapsed : Visibility.Visible;
        _overlay.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
        _opacity.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
        _opacityLabel.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LayoutViews(bool stacked)
    {
        _stacked = stacked;
        _views.RowDefinitions.Clear();
        _views.ColumnDefinitions.Clear();
        if (stacked)
        {
            _views.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _views.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }
        else
        {
            _views.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _views.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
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
            DispatcherQueue.TryEnqueue(() =>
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
            var empty = new TextBlock { Text = Text("compare.changes.empty"), Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(empty, "compare-changes-empty");
            _changes.Children.Add(empty);
            return;
        }

        ViewerTheme theme = ViewTheme;
        foreach (CompareChange change in changes)
        {
            CompareChange item = change;
            string label = comparison.Describe(change);
            var button = new Button
            {
                Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                FontWeight = ReferenceEquals(change, CurrentChange) ? FontWeights.SemiBold : FontWeights.Normal,
                BorderBrush = Brush(ViewerTheme.WithAlpha(theme.GetCompareColor(change.Kind), 0xFF)),
                BorderThickness = new Thickness(4, 0, 0, 0),
            };
            AutomationProperties.SetAutomationId(button, "compare-change");
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) => GoTo(item);
            _changes.Children.Add(button);
        }
    }

    private void UpdatePlaceholders()
    {
        _originalPlaceholder.Visibility = Unpaired(DocumentSide.Revised, RevisedView) ? Visibility.Visible : Visibility.Collapsed;
        _revisedPlaceholder.Visibility = Unpaired(DocumentSide.Original, OriginalView) ? Visibility.Visible : Visibility.Collapsed;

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
            double width = Math.Max(_views.ActualWidth, 200);
            double scale = Math.Clamp((width - 16) / Math.Max(metrics.Width, 1), 0.1, 4) * (XamlRoot?.RasterizationScale ?? 1);
            var surface = new ImageSurface();
            await renderer.RenderPageAsync(pair, scale, surface, render.Token).ConfigureAwait(true);
            if (!render.IsCancellationRequested && surface.Image is { } image)
            {
                _overlayImage.Source = image;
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
        foreach (TextBlock placeholder in new[] { _originalPlaceholder, _revisedPlaceholder })
        {
            placeholder.Foreground = Brush(theme.ChromeText);
        }

        ShowMode();
        FlowDirection = ViewerStrings.IsRightToLeft(((IDocumentViewer)OriginalView).Culture) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        OriginalView.FlowDirection = FlowDirection.LeftToRight; // pages are never mirrored
        RevisedView.FlowDirection = FlowDirection.LeftToRight;
        RebuildList(force: true);
    }

    private string Text(string key, params ReadOnlySpan<object?> arguments) => ((IDocumentViewer)OriginalView).GetText(key, arguments);

    private void SetLabel(Button button, string key)
    {
        button.Content = Text(key);
        AutomationProperties.SetName(button, Text(key));
    }

    private static SolidColorBrush Brush(uint argb) =>
        new(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

    private static void CloseView(PdfView view) => view.Close();

    private static Button ToolButton(string automationId, Action click)
    {
        var button = new Button { Padding = new Thickness(8, 4, 8, 4) };
        AutomationProperties.SetAutomationId(button, automationId);
        button.Click += (_, _) => click();
        return button;
    }

    private static TextBlock Placeholder(string automationId)
    {
        var text = new TextBlock
        {
            Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
        };
        AutomationProperties.SetAutomationId(text, automationId);
        return text;
    }

    /// <summary>Takes an overlay render on the UI thread into a XAML bitmap.</summary>
    private sealed class ImageSurface : IRenderSurface
    {
        public WriteableBitmap? Image { get; private set; }

        public void Present(Tile tile, TileBitmap pixels)
        {
            var image = new WriteableBitmap(pixels.Width, pixels.Height);
            using (Stream stream = image.PixelBuffer.AsStream())
            {
                int rowBytes = pixels.Width * 4;
                for (int y = 0; y < pixels.Height; y++)
                {
                    stream.Write(pixels.GetRow(y)[..rowBytes]);
                }
            }

            image.Invalidate();
            Image = image;
        }
    }
}
