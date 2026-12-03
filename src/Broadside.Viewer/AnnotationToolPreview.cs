using Broadside.Graphics;

namespace Broadside.Viewer;

/// <summary>
/// The gesture an <see cref="AnnotationTools"/> tool is drawing: the live ink stroke, the rubber band of a shape, or the polygon so far,
/// as a path in page space. The shell strokes it (and fills it, when <see cref="IsClosed"/> and the style has an interior) as an
/// overlay over the frame, through <see cref="PageLayout.PageToViewport(in Viewport, int, double, double)"/>; it is never drawn into
/// tiles, and the committed annotation reaches the screen through the annotation layer's display list.
/// </summary>
/// <remarks>
/// Previews are shell overlays, never page content; ISO 32000-2 §12.5.6. The tools reuse one instance and its buffer: read it while handling
/// <see cref="AnnotationTools.PreviewChanged"/> or drawing a frame, and do not keep <see cref="Points"/>.
/// </remarks>
public sealed class AnnotationToolPreview
{
    private PathPoint[] _points = [];
    private int _count;
    private char[] _label = [];
    private int _labelLength;

    internal AnnotationToolPreview()
    {
    }

    /// <summary>Gets the zero-based page the gesture is on.</summary>
    public int PageIndex { get; private set; }

    /// <summary>Gets the tool drawing it.</summary>
    public AnnotationToolKind Kind { get; private set; }

    /// <summary>Gets the style it draws with.</summary>
    public AnnotationToolStyle Style { get; private set; } = AnnotationToolStyle.GetDefault(AnnotationToolKind.Ink);

    /// <summary>Gets the path's points in default user space of the page, in drawing order.</summary>
    public ReadOnlySpan<PathPoint> Points => _points.AsSpan(0, _count);

    /// <summary>Gets whether the path closes back to its first point (a rectangle, an ellipse or a polygon).</summary>
    public bool IsClosed { get; private set; }

    /// <summary>
    /// Gets the live reading of a measurement being drawn (<see cref="MeasureTools.LiveText"/>), such as <c>12.5 ft</c>, or an empty
    /// span: the shell draws it in a box at <see cref="GetLabelPoint"/>, in the theme's chrome colors. Do not keep the span.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9.2 (#667). Previews are shell overlays, never page content.</remarks>
    public ReadOnlySpan<char> Label => _label.AsSpan(0, _labelLength);

    /// <summary>Gets the point in default user space of the page the reading belongs to: the point under the pointer.</summary>
    public PathPoint LabelAnchor { get; private set; }

    /// <summary>Returns where the reading goes in viewport pixels: <see cref="LabelAnchor"/> through the layout.</summary>
    /// <param name="layout">The layout the view shows.</param>
    /// <param name="viewport">The viewport.</param>
    /// <returns>The anchor in viewport pixels; the shell offsets its box from it so the pointer does not cover the text.</returns>
    /// <remarks>Not a spec feature (#667). Allocates nothing.</remarks>
    public PathPoint GetLabelPoint(PageLayout layout, in Viewport viewport)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return PageIndex < layout.PageCount ? layout.PageToViewport(viewport, PageIndex, LabelAnchor.X, LabelAnchor.Y) : default;
    }

    /// <summary>
    /// Gets the stroke color with the style's opacity, packed as <c>0xAARRGGBB</c> (gray and CMYK converted naively to RGB), for a
    /// shell's brush.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.2 (Table 166, <c>C</c>) and §12.5.6.2 (Table 172, <c>CA</c>).</remarks>
    public uint Argb
    {
        get
        {
            IReadOnlyList<double> c = Style.Color.Components;
            (double r, double g, double b) = c.Count switch
            {
                1 => (c[0], c[0], c[0]),
                3 => (c[0], c[1], c[2]),
                4 => ((1 - c[0]) * (1 - c[3]), (1 - c[1]) * (1 - c[3]), (1 - c[2]) * (1 - c[3])),
                _ => (0.0, 0.0, 0.0),
            };
            return (Channel(Style.Opacity) << 24) | (Channel(r) << 16) | (Channel(g) << 8) | Channel(b);
        }
    }

    /// <summary>
    /// Writes the path as one quadrilateral per segment in viewport pixels, each as wide as the style's line (at least one pixel), so a
    /// shell draws the preview by filling quads as it fills the text selection's. A single point gives one square.
    /// </summary>
    /// <param name="layout">The layout the view shows.</param>
    /// <param name="viewport">The viewport.</param>
    /// <param name="destination">Receives as many quads as fit.</param>
    /// <returns>The number of quads the path needs.</returns>
    /// <remarks>Not a spec feature (the preview is a shell overlay). Allocates nothing.</remarks>
    public int GetStrokeQuads(PageLayout layout, in Viewport viewport, Span<Quad> destination)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ReadOnlySpan<PathPoint> points = Points;
        int n = points.Length;
        if (n == 0 || PageIndex >= layout.PageCount)
        {
            return 0;
        }

        int needed = n == 1 ? 1 : IsClosed ? n : n - 1;
        double half = Math.Max(Style.Width * viewport.Zoom * layout.GetPageMetrics(PageIndex).UserUnit, 1) / 2;
        for (int i = 0; i < needed && i < destination.Length; i++)
        {
            PathPoint a = layout.PageToViewport(viewport, PageIndex, points[i].X, points[i].Y);
            PathPoint b = n == 1 ? a : layout.PageToViewport(viewport, PageIndex, points[(i + 1) % n].X, points[(i + 1) % n].Y);
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            (double ux, double uy) = length > 0 ? (dx / length, dy / length) : (1.0, 0.0);

            // Square caps: each segment reaches half the width past its ends, so the joints close up.
            (double ex, double ey) = (ux * half, uy * half);
            (double nx, double ny) = (-uy * half, ux * half);
            destination[i] = new Quad(
                new PathPoint(a.X - ex + nx, a.Y - ey + ny),
                new PathPoint(b.X + ex + nx, b.Y + ey + ny),
                new PathPoint(b.X + ex - nx, b.Y + ey - ny),
                new PathPoint(a.X - ex - nx, a.Y - ey - ny));
        }

        return needed;
    }

    private static uint Channel(double value) => (uint)Math.Round(Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1) * 255);

    internal void Set(int pageIndex, AnnotationToolKind kind, AnnotationToolStyle style, PathPoint[] points, int count, bool closed)
    {
        PageIndex = pageIndex;
        Kind = kind;
        Style = style;
        _points = points;
        _count = count;
        IsClosed = closed;
        _labelLength = 0;
    }

    internal void SetLabel(char[] buffer, int length, PathPoint anchor)
    {
        _label = buffer;
        _labelLength = length;
        LabelAnchor = anchor;
    }
}

/// <summary>Carries the gesture an <see cref="AnnotationTools"/> tool is drawing, or <see langword="null"/> when it ended.</summary>
/// <remarks>Not a spec feature. The tools reuse the instance: read it in the handler.</remarks>
public sealed class AnnotationToolPreviewEventArgs : EventArgs
{
    internal AnnotationToolPreviewEventArgs(AnnotationToolPreview? preview) => Preview = preview;

    /// <summary>Gets the gesture to draw over the frame, or <see langword="null"/> to draw none.</summary>
    public AnnotationToolPreview? Preview { get; }
}
