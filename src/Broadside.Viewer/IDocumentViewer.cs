using System.Globalization;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// What a toolbar, a panel or a tool drives in a viewer control: the open document session, where the view is, and the navigation, zoom
/// and layout calls every shell offers. Each shell's view (<c>PdfView</c>, Blazor's <c>PdfViewer</c>) implements it explicitly, so its own
/// members stay as they shipped.
/// </summary>
/// <remarks>
/// Not a spec feature. Every member runs on the UI thread, as the shells' own members do; <see cref="ViewChanged"/> is raised there.
/// A <see cref="ViewerToolbar"/> binds to one through this interface only, so the same toolbar model serves every shell and a headless
/// test.
/// </remarks>
public interface IDocumentViewer
{
    /// <summary>Gets the open document's session, or <see langword="null"/> while nothing is open.</summary>
    DocumentSession? Session { get; }

    /// <summary>Gets the page at the viewport's center (zero-based; 0 while nothing is open).</summary>
    int PageIndex { get; }

    /// <summary>Gets the document's page count (0 while nothing is open, or while a remote document is still opening).</summary>
    int PageCount { get; }

    /// <summary>Gets the zoom relative to the page's actual size (1 = 100 %).</summary>
    /// <remarks>ISO 32000-2 §14.11.2 (the actual size is one point per 1/72 inch).</remarks>
    double Zoom { get; }

    /// <summary>Gets the text selection of the open document, or <see langword="null"/>.</summary>
    TextSelection? Selection { get; }

    /// <summary>Gets the find-in-document search of the open document, or <see langword="null"/>.</summary>
    DocumentSearch? Search { get; }

    /// <summary>Gets the annotation and link layer of the open document, or <see langword="null"/>.</summary>
    AnnotationLayer? Annotations { get; }

    /// <summary>
    /// Gets the page labels of the open document, or <see langword="null"/> while they have not been read (or the shell does not read them;
    /// a <see cref="ViewerToolbar"/> then reads them itself).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.4.2.</remarks>
    PageLabelTable? PageLabels { get; }

    /// <summary>Gets the page layout the view uses, or <see langword="null"/> for the default (continuous).</summary>
    PageLayoutOptions? LayoutOptions { get; }

    /// <summary>
    /// Gets or sets the color filter the pages are drawn with (<see cref="ColorFilter.DarkMode"/> for smart dark mode); <see langword="null"/>
    /// keeps the session's own. A change draws every tile again from the cached display lists.
    /// </summary>
    ColorFilter? ColorFilter { get; set; }

    /// <summary>
    /// Gets the table of the text the view and the models bound to it show; by default the session's
    /// (<see cref="DocumentSession.Strings"/>), or <see cref="ViewerStrings.Default"/> while nothing is open. Each shell's view returns
    /// its options' <see cref="ViewerOptions.Strings"/>.
    /// </summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    IViewerStrings Strings => Session?.Strings ?? ViewerStrings.Default;

    /// <summary>
    /// Gets the culture the view shows its text in and formats numbers with; by default the session's
    /// (<see cref="DocumentSession.Culture"/>), or <see cref="CultureInfo.CurrentUICulture"/>. Each shell's view returns its options'
    /// <see cref="ViewerOptions.Culture"/>.
    /// </summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    CultureInfo Culture => Session?.Culture ?? CultureInfo.CurrentUICulture;

    /// <summary>
    /// Gets the form designer of the open document, or <see langword="null"/> (the default, for a view without one): a
    /// <see cref="ViewerToolbar"/>'s <see cref="ViewerCommandIds.FormDesign"/> command switches it on and picks the field kind to place.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7. Issue #678.</remarks>
    FormDesigner? FormDesigner => null;

    /// <summary>
    /// Gets the measurement tools of the open document, or <see langword="null"/> (the default, for a view without them): a
    /// <see cref="ViewerToolbar"/>'s <see cref="ViewerCommandIds.Measure"/> command picks the measuring tool or starts a calibration.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9. Issue #667.</remarks>
    MeasureTools? MeasureTools => null;

    /// <summary>Raised on the UI thread when the page, the page count, the zoom, the session, the layout or the color filter changed.</summary>
    event EventHandler? ViewChanged;

    /// <summary>
    /// Raised on the UI thread after a frame that shows the pages somewhere else than the frame before it: the view was scrolled,
    /// zoomed or resized, the pages were laid out again, or a document was opened or closed. What <see cref="TryGetPagePoint"/> and
    /// <see cref="TryGetPageTransform"/> return may have changed.
    /// </summary>
    /// <remarks>
    /// Not a spec feature. Issue #817. Raised at most once per frame, after the frame was composed, so a host that moves its own
    /// content over the pages in the handler stays in step with them; a frame that changes nothing raises nothing. It is raised
    /// whether or not <see cref="ViewChanged"/> is: scrolling within a page moves the pages without changing the page or the zoom.
    /// </remarks>
    event EventHandler? ViewportChanged;

    /// <summary>Finds the page under a point of the view (hit testing) and the point on it in default user space.</summary>
    /// <param name="x">The x coordinate from the view's left edge, in the units the view's own pointer input uses (device-independent units; CSS pixels in a browser).</param>
    /// <param name="y">The y coordinate from the view's top edge, in the same units.</param>
    /// <param name="point">The page and the point on it.</param>
    /// <returns>
    /// <see langword="false"/> when no page is there (a gap, the padding, a spread a paged layout hides), when nothing is open, or
    /// while the view shows a reflow reading mode, which has no page geometry.
    /// </returns>
    /// <remarks>
    /// ISO 32000-2 §8.3.2.3 (user space), §7.7.3.3 (<c>Rotate</c>, <c>CropBox</c>) and §14.11.2 (<c>UserUnit</c>). Issue #817. The
    /// point is what <see cref="AnnotationLayer.HitTest"/> and the other hit tests of the viewer core take.
    /// </remarks>
    bool TryGetPagePoint(double x, double y, out PagePoint point);

    /// <summary>
    /// Gets the transform from a page's default user space to the view's coordinates (the units of <see cref="TryGetPagePoint"/>, from
    /// the view's top-left corner, y down): the page's rotation, crop box and user unit, the zoom and the scroll position.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="transform">The transform; its inverse maps view coordinates to the page. The identity when the result is <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="false"/> when the page does not exist, when nothing is open, or while the view shows a reflow reading mode,
    /// which has no page geometry.
    /// </returns>
    /// <remarks>
    /// ISO 32000-2 §8.3.2.3 and §8.3.4 (transformation matrices), §7.7.3.3 and §14.11.2. Issue #817. The transform only turns by
    /// quarters, so a rectangle in user space stays a rectangle in the view. It is valid until the next <see cref="ViewportChanged"/>,
    /// and is returned for any page, shown or not.
    /// </remarks>
    bool TryGetPageTransform(int pageIndex, out Graphics.Matrix transform);

    /// <summary>Shows a page.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    void GoToPage(int pageIndex);

    /// <summary>Shows the next page or spread.</summary>
    void NextPage();

    /// <summary>Shows the previous page or spread.</summary>
    void PreviousPage();

    /// <summary>Shows a resolved destination: its page, zoom and position.</summary>
    /// <param name="target">The destination.</param>
    /// <remarks>ISO 32000-2 §12.3.2.2, Table 149.</remarks>
#pragma warning disable CA1716 // the name every shell's view shipped (PdfView.GoTo), which this member normalizes
    void GoTo(ViewTarget target);
#pragma warning restore CA1716

    /// <summary>Zooms to a fit mode or the actual size.</summary>
    /// <param name="mode">The zoom mode.</param>
    void ZoomTo(ZoomMode mode);

    /// <summary>Zooms by a factor around the view's center.</summary>
    /// <param name="factor">The factor (above 1 zooms in).</param>
    void ZoomBy(double factor);

    /// <summary>Changes the page layout, keeping the current page.</summary>
    /// <param name="options">The layout; the view copies it.</param>
    void SetLayout(PageLayoutOptions options);

    /// <summary>Scrolls the least distance that shows an area of a page, such as a search match's bounds.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The area, in the page's default user space.</param>
    /// <remarks>ISO 32000-2 §8.3.2.3 (user space).</remarks>
    void Reveal(int pageIndex, PdfRectangle area);
}
