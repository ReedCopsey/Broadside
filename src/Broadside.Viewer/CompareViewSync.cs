namespace Broadside.Viewer;

/// <summary>
/// Keeps the two views of a side-by-side compare view together: when one scrolls to another page or zooms, the other shows the page
/// paired with it (<see cref="DocumentComparison.GetCounterpart"/>) at the same zoom.
/// </summary>
/// <remarks>
/// Not a spec feature. Issue #680. Shell-neutral: it drives any two <see cref="IDocumentViewer"/>s through
/// <see cref="IDocumentViewer.ViewChanged"/>, <see cref="IDocumentViewer.GoToPage"/> and <see cref="IDocumentViewer.ZoomBy"/>, on the
/// thread that raises the views' events (the UI thread). A view on a page that pairs with nothing leaves the other where it is when it
/// already shows the nearest pair before it, so the two never chase each other.
/// </remarks>
public sealed class CompareViewSync : IDisposable
{
    private const double ZoomTolerance = 1e-3;

    private bool _syncing;
    private bool _disposed;

    /// <summary>Starts keeping two views together.</summary>
    /// <param name="comparison">The comparison that pairs their pages.</param>
    /// <param name="original">The view showing <see cref="DocumentComparison.Original"/>.</param>
    /// <param name="revised">The view showing <see cref="DocumentComparison.Revised"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public CompareViewSync(DocumentComparison comparison, IDocumentViewer original, IDocumentViewer revised)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(revised);
        Comparison = comparison;
        OriginalView = original;
        RevisedView = revised;
        original.ViewChanged += OnOriginalChanged;
        revised.ViewChanged += OnRevisedChanged;
    }

    /// <summary>Gets the comparison.</summary>
    public DocumentComparison Comparison { get; }

    /// <summary>Gets the view showing the original.</summary>
    public IDocumentViewer OriginalView { get; }

    /// <summary>Gets the view showing the revision.</summary>
    public IDocumentViewer RevisedView { get; }

    /// <summary>Gets or sets a value indicating whether the views follow each other's page. Default <see langword="true"/>.</summary>
    public bool SyncPages { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the views follow each other's zoom. Default <see langword="true"/>.</summary>
    public bool SyncZoom { get; set; } = true;

    /// <summary>Brings the other view to a view's page and zoom now.</summary>
    /// <param name="from">The side whose view leads.</param>
    public void Follow(DocumentSide from)
    {
        if (_disposed || _syncing)
        {
            return;
        }

        (IDocumentViewer source, IDocumentViewer target) = from == DocumentSide.Original ? (OriginalView, RevisedView) : (RevisedView, OriginalView);
        DocumentSide other = from == DocumentSide.Original ? DocumentSide.Revised : DocumentSide.Original;
        _syncing = true;
        try
        {
            if (SyncPages && source.PageCount > 0 && target.PageCount > 0
                && Comparison.GetCounterpart(from, source.PageIndex) is { } page
                && page != target.PageIndex
                && Comparison.GetCounterpart(other, target.PageIndex) != source.PageIndex)
            {
                target.GoToPage(page);
            }

            if (SyncZoom && source.Zoom > 0 && target.Zoom > 0 && Math.Abs(source.Zoom - target.Zoom) > ZoomTolerance * source.Zoom)
            {
                target.ZoomBy(source.Zoom / target.Zoom);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Shows a change in both views: each view goes to the change's page on its side and reveals its area there.</summary>
    /// <param name="change">The change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
    public void Reveal(CompareChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _syncing = true;
        try
        {
            Show(OriginalView, change.OriginalPage, change.OriginalArea);
            Show(RevisedView, change.RevisedPage, change.RevisedArea);
        }
        finally
        {
            _syncing = false;
        }

        static void Show(IDocumentViewer view, int? page, PdfRectangle? area)
        {
            if (page is not { } index || index >= view.PageCount)
            {
                return;
            }

            if (area is { } box)
            {
                view.Reveal(index, box);
            }
            else
            {
                view.GoToPage(index);
            }
        }
    }

    /// <summary>Stops keeping the views together.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        OriginalView.ViewChanged -= OnOriginalChanged;
        RevisedView.ViewChanged -= OnRevisedChanged;
    }

    private void OnOriginalChanged(object? sender, EventArgs e) => Follow(DocumentSide.Original);

    private void OnRevisedChanged(object? sender, EventArgs e) => Follow(DocumentSide.Revised);
}
