using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using TileBitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// A compare view (issue #680): two <see cref="PdfViewer"/>s showing an original and its revision side by side (they wrap one above
/// the other on a narrow screen), scrolled and zoomed together through the comparison's page pairs, with the changed text highlighted
/// on both sides, a list of the changes to step through (<c>data-compare-change</c>), and an overlay mode that draws both pages of a
/// pair in one image, the original red and the revision cyan, with an opacity slider.
/// </summary>
/// <remarks>
/// Not a spec feature; the comparison is <see cref="DocumentComparison"/>'s. Give it two open sessions (<see cref="Original"/>,
/// <see cref="Revised"/>); the component does not close them. Every text comes from <see cref="ViewerStrings"/> (keys
/// <c>compare.*</c>) and every color from <see cref="ViewerOptions.Theme"/>. Runs in the browser only, as <see cref="PdfViewer"/> does.
/// </remarks>
[SupportedOSPlatform("browser")]
public sealed class PdfCompareView : ComponentBase, IDisposable
{
    private PdfViewer? _originalView;
    private PdfViewer? _revisedView;
    private DocumentSession? _comparedOriginal;
    private DocumentSession? _comparedRevised;
    private CompareOverlay? _overlay;
    private CancellationTokenSource? _work;
    private string? _overlayImage;
    private CompareMode _mode;
    private double _opacity = 1;
    private bool _disposed;

    /// <summary>Gets or sets the original, the older version.</summary>
    [Parameter]
    public DocumentSession? Original { get; set; }

    /// <summary>Gets or sets the revision, the newer version.</summary>
    [Parameter]
    public DocumentSession? Revised { get; set; }

    /// <summary>Gets or sets the views' options: their text, culture and theme.</summary>
    [Parameter]
    public ViewerOptions? Options { get; set; }

    /// <summary>Gets or sets what is compared; <see langword="null"/> for the defaults.</summary>
    [Parameter]
    public CompareOptions? CompareOptions { get; set; }

    /// <summary>Gets or sets the CSS class added to the component's root element.</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets the comparison shown, or <see langword="null"/> until both sessions are set and the views are shown.</summary>
    public DocumentComparison? Comparison { get; private set; }

    /// <summary>Gets what keeps the two views on paired pages at the same zoom, or <see langword="null"/> before a comparison.</summary>
    public CompareViewSync? Sync { get; private set; }

    /// <summary>Gets the change last stepped to or picked from the list, or <see langword="null"/>.</summary>
    public CompareChange? CurrentChange { get; private set; }

    /// <summary>Gets the view showing the original, once rendered.</summary>
    public PdfViewer? OriginalView => _originalView;

    /// <summary>Gets the view showing the revision, once rendered.</summary>
    public PdfViewer? RevisedView => _revisedView;

    /// <summary>Gets or sets how the documents are shown. Default <see cref="CompareMode.SideBySide"/>.</summary>
    public CompareMode Mode
    {
        get => _mode;
        set
        {
            if (_mode != value)
            {
                _mode = value;
                _ = RenderOverlayAsync();
                StateHasChanged();
            }
        }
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
        _ = RenderOverlayAsync();
        StateHasChanged();
        return change;
    }

    /// <summary>Stops the comparison; the sessions stay open.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (Original is not { } original || Revised is not { } revised || _originalView is null || _revisedView is null
            || (ReferenceEquals(original, _comparedOriginal) && ReferenceEquals(revised, _comparedRevised)))
        {
            return;
        }

        Stop();
        _comparedOriginal = original;
        _comparedRevised = revised;
        var work = new CancellationTokenSource();
        _work = work;
        try
        {
            DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised, CompareOptions, work.Token).ConfigureAwait(true);
            Comparison = comparison;
            _overlay = new CompareOverlay(comparison) { Opacity = _opacity };
            ViewerTheme theme = Theme;
            _originalView.Controller?.SetComparison(comparison, DocumentSide.Original, theme);
            _revisedView.Controller?.SetComparison(comparison, DocumentSide.Revised, theme);
            Sync = new CompareViewSync(comparison, _originalView, _revisedView);
            comparison.Changed += OnComparisonChanged;
            StateHasChanged();
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
            // Replaced by a newer comparison, or the component went away.
        }
    }

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ViewerTheme theme = Theme;
        bool overlay = _mode == CompareMode.Overlay;
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", Class is null ? "bs-compare" : "bs-compare " + Class);
        builder.AddAttribute(2, "dir", ViewerStrings.IsRightToLeft(Culture) ? "rtl" : "ltr");
        builder.AddAttribute(3, "data-compare-mode", overlay ? "overlay" : "side-by-side");
        builder.AddAttribute(4, "style", "display:flex;flex-direction:column;height:100%;" + Css("background", theme.Chrome) + Css("color", theme.ChromeText));

        // The toolbar.
        builder.OpenElement(10, "div");
        builder.AddAttribute(11, "class", "bs-compare-toolbar");
        builder.AddAttribute(12, "role", "toolbar");
        builder.AddAttribute(13, "style", "display:flex;flex-wrap:wrap;gap:6px;padding:4px;align-items:center");
        ToolButton(builder, 20, "side-by-side", "compare.sideBySide", () => Mode = CompareMode.SideBySide, !overlay);
        ToolButton(builder, 30, "overlay", "compare.overlay", () => Mode = CompareMode.Overlay, overlay);
        ToolButton(builder, 40, "previous", "compare.previous", () => PreviousChange(), null);
        ToolButton(builder, 50, "next", "compare.next", () => NextChange(), null);
        builder.OpenElement(60, "span");
        builder.AddAttribute(61, "role", "status");
        builder.AddAttribute(62, "data-compare-status", "");
        builder.AddContent(63, Comparison is { } shown
            ? Text(shown.IsComplete ? "compare.status.done" : "compare.status.comparing", shown.Changes.Count)
            : string.Empty);
        builder.CloseElement();
        if (overlay)
        {
            builder.OpenElement(70, "label");
            builder.AddContent(71, Text("compare.opacity"));
            builder.OpenElement(72, "input");
            builder.AddAttribute(73, "type", "range");
            builder.AddAttribute(74, "min", "0");
            builder.AddAttribute(75, "max", "1");
            builder.AddAttribute(76, "step", "0.05");
            builder.AddAttribute(77, "value", _opacity.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(78, "data-compare-opacity", "");
            builder.AddAttribute(79, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, OnOpacity));
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();

        // The body: the views (or the overlay image) and the list of changes.
        builder.OpenElement(100, "div");
        builder.AddAttribute(101, "style", "display:flex;flex:1;min-height:0");
        builder.OpenElement(110, "div");
        builder.AddAttribute(111, "class", "bs-compare-views");
        builder.AddAttribute(112, "style", "display:" + (overlay ? "none" : "flex") + ";flex-wrap:wrap;flex:1;min-width:0;" + Css("background", theme.Background));
        View(builder, 120, DocumentSide.Original);
        View(builder, 140, DocumentSide.Revised);
        builder.CloseElement();
        if (overlay)
        {
            builder.OpenElement(160, "div");
            builder.AddAttribute(161, "class", "bs-compare-overlay");
            builder.AddAttribute(162, "style", "flex:1;overflow:auto;text-align:center;" + Css("background", theme.Background));
            if (_overlayImage is not null)
            {
                builder.OpenElement(163, "img");
                builder.AddAttribute(164, "src", _overlayImage);
                builder.AddAttribute(165, "alt", Text("compare.overlay"));
                builder.AddAttribute(166, "data-compare-overlay-image", "");
                builder.AddAttribute(167, "style", "max-width:100%");
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.OpenElement(170, "nav");
        builder.AddAttribute(171, "class", "bs-compare-changes");
        builder.AddAttribute(172, "aria-label", Text("compare.changes"));
        builder.AddAttribute(173, "style", "width:260px;overflow:auto;padding:4px");
        builder.OpenElement(174, "strong");
        builder.AddContent(175, Text("compare.changes"));
        builder.CloseElement();
        if (Comparison is { } comparison)
        {
            IReadOnlyList<CompareChange> changes = comparison.Changes;
            if (changes.Count == 0 && comparison.IsComplete)
            {
                builder.OpenElement(176, "p");
                builder.AddAttribute(177, "data-compare-changes-empty", "");
                builder.AddContent(178, Text("compare.changes.empty"));
                builder.CloseElement();
            }

            for (int i = 0; i < changes.Count; i++)
            {
                CompareChange change = changes[i];
                builder.OpenElement(180, "button");
                builder.SetKey(change);
                builder.AddAttribute(181, "type", "button");
                builder.AddAttribute(182, "data-compare-change", change.Kind.ToString());
                builder.AddAttribute(183, "aria-current", ReferenceEquals(change, CurrentChange) ? "true" : "false");
                builder.AddAttribute(184, "style", "display:block;width:100%;text-align:start;margin:2px 0;border:0;"
                    + Css("border-inline-start", ViewerTheme.WithAlpha(theme.GetCompareColor(change.Kind), 0xFF), "4px solid ")
                    + Css("background", ReferenceEquals(change, CurrentChange) ? theme.Selection : theme.Chrome) + Css("color", theme.ChromeText));
                builder.AddAttribute(185, "onclick", EventCallback.Factory.Create(this, () => GoTo(change)));
                builder.AddContent(186, comparison.Describe(change));
                builder.CloseElement();
            }
        }

        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }

    private CultureInfo Culture => Options?.Culture ?? CultureInfo.CurrentUICulture;

    private ViewerTheme Theme => ViewerTheme.Resolve(Options?.Theme, Options?.ColorFilter == Broadside.Rendering.ColorFilter.DarkMode);

    private string Text(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(Options?.Strings, key, Options?.Culture, arguments);

    private static string Css(string property, uint argb, string prefix = "") =>
        string.Create(CultureInfo.InvariantCulture, $"{property}:{prefix}rgba({(argb >> 16) & 0xFF},{(argb >> 8) & 0xFF},{argb & 0xFF},{((argb >> 24) & 0xFF) / 255.0:0.###});");

    private void View(RenderTreeBuilder builder, int sequence, DocumentSide side)
    {
        DocumentSession? session = side == DocumentSide.Original ? Original : Revised;
        builder.OpenElement(sequence, "div");
        builder.AddAttribute(sequence + 1, "style", "position:relative;flex:1 1 320px;min-height:240px");
        builder.AddAttribute(sequence + 2, "data-compare-side", side == DocumentSide.Original ? "original" : "revised");
        builder.OpenComponent<PdfViewer>(sequence + 3);
        builder.AddComponentParameter(sequence + 4, nameof(PdfViewer.Session), session);
        builder.AddComponentParameter(sequence + 5, nameof(PdfViewer.Options), Options);
        builder.AddComponentParameter(sequence + 6, nameof(PdfViewer.Label), Text(side == DocumentSide.Original ? "compare.original" : "compare.revised"));
        builder.AddComponentParameter(sequence + 7, nameof(PdfViewer.OnStateChanged), EventCallback.Factory.Create<PdfViewerState>(this, () => StateHasChanged()));
        builder.AddComponentReferenceCapture(sequence + 8, view =>
        {
            if (side == DocumentSide.Original)
            {
                _originalView = (PdfViewer)view;
            }
            else
            {
                _revisedView = (PdfViewer)view;
            }
        });
        builder.CloseComponent();
        if (Unpaired(side == DocumentSide.Original ? DocumentSide.Revised : DocumentSide.Original))
        {
            builder.OpenElement(sequence + 10, "div");
            builder.AddAttribute(sequence + 11, "role", "note");
            builder.AddAttribute(sequence + 12, "data-compare-placeholder", side == DocumentSide.Original ? "original" : "revised");
            builder.AddAttribute(sequence + 13, "style", "position:absolute;top:8px;left:50%;transform:translateX(-50%);padding:4px 8px;"
                + Css("background", Theme.Chrome) + Css("color", Theme.ChromeText));
            builder.AddContent(sequence + 14, Text("compare.noPage"));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    // A page the other side does not have: this side's view shows the nearest pair before it, under a placeholder.
    private bool Unpaired(DocumentSide leading)
    {
        IDocumentViewer? view = leading == DocumentSide.Original ? _originalView : _revisedView;
        if (Comparison is not { } comparison || view is null || view.PageCount == 0)
        {
            return false;
        }

        int pair = comparison.GetPairIndex(leading, view.PageIndex);
        return pair >= 0 && pair < comparison.Pages.Count
            && (leading == DocumentSide.Original ? comparison.Pages[pair].RevisedPage : comparison.Pages[pair].OriginalPage) is null;
    }

    private void ToolButton(RenderTreeBuilder builder, int sequence, string name, string key, Action click, bool? pressed)
    {
        builder.OpenElement(sequence, "button");
        builder.AddAttribute(sequence + 1, "type", "button");
        builder.AddAttribute(sequence + 2, "data-compare-" + name, "");
        if (pressed is { } on)
        {
            builder.AddAttribute(sequence + 3, "aria-pressed", on ? "true" : "false");
        }

        builder.AddAttribute(sequence + 4, "onclick", EventCallback.Factory.Create(this, click));
        builder.AddContent(sequence + 5, Text(key));
        builder.CloseElement();
    }

    private void OnOpacity(ChangeEventArgs e)
    {
        if (double.TryParse(e.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double opacity))
        {
            _opacity = Math.Clamp(opacity, 0, 1);
            _overlay?.Opacity = _opacity;
            _ = RenderOverlayAsync();
        }
    }

    private void OnComparisonChanged(object? sender, EventArgs e)
    {
        _originalView?.Controller?.RepaintOverlays();
        _revisedView?.Controller?.RepaintOverlays();
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task RenderOverlayAsync()
    {
        if (_mode != CompareMode.Overlay || _overlay is not { } renderer || Comparison is not { } comparison || comparison.Pages.Count == 0)
        {
            return;
        }

        int pair = CurrentChange is { } change
            ? comparison.GetPairIndex(change.RevisedPage is not null ? DocumentSide.Revised : DocumentSide.Original, change.RevisedPage ?? change.OriginalPage ?? 0)
            : comparison.GetPairIndex(DocumentSide.Original, ((IDocumentViewer?)_originalView)?.PageIndex ?? 0);
        var surface = new PngSurface();
        try
        {
            await renderer.RenderPageAsync(Math.Max(0, pair), 1.5, surface, _work?.Token ?? default).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (surface.Png is { } png)
        {
            _overlayImage = "data:image/png;base64," + Convert.ToBase64String(png);
            StateHasChanged();
        }
    }

    private void Stop()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = null;
        if (Comparison is { } old)
        {
            old.Changed -= OnComparisonChanged;
            old.Dispose();
        }

        Sync?.Dispose();
        Sync = null;
        Comparison = null;
        CurrentChange = null;
        _overlay = null;
        _overlayImage = null;
        _comparedOriginal = null;
        _comparedRevised = null;
        _originalView?.Controller?.SetComparison(null, DocumentSide.Original, Theme);
        _revisedView?.Controller?.SetComparison(null, DocumentSide.Revised, Theme);
    }

    /// <summary>Takes an overlay render as a PNG.</summary>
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
