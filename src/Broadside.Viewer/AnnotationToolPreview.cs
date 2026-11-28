using Broadside.Graphics;

namespace Broadside.Viewer;

/// <summary>
/// The gesture an <see cref="AnnotationTools"/> tool is drawing: the live ink stroke, the rubber band of a shape, or the polygon so far,
/// as a path in page space. The shell strokes it (and fills it, when <see cref="IsClosed"/> and the style has an interior) as an
/// overlay over the frame, through <see cref="PageLayout.PageToViewport(in Viewport, int, double, double)"/>; it is never drawn into
/// tiles, and the committed annotation reaches the screen through the annotation layer's display list.
/// </summary>
/// <remarks>
/// ADR 0006 (previews are shell overlays); ISO 32000-2 §12.5.6. The tools reuse one instance and its buffer: read it while handling
/// <see cref="AnnotationTools.PreviewChanged"/> or drawing a frame, and do not keep <see cref="Points"/>.
/// </remarks>
public sealed class AnnotationToolPreview
{
    private PathPoint[] _points = [];
    private int _count;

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

    internal void Set(int pageIndex, AnnotationToolKind kind, AnnotationToolStyle style, PathPoint[] points, int count, bool closed)
    {
        PageIndex = pageIndex;
        Kind = kind;
        Style = style;
        _points = points;
        _count = count;
        IsClosed = closed;
    }
}

/// <summary>Carries the gesture an <see cref="AnnotationTools"/> tool is drawing, or <see langword="null"/> when it ended.</summary>
/// <remarks>Not a spec feature; ADR 0006. The tools reuse the instance: read it in the handler.</remarks>
public sealed class AnnotationToolPreviewEventArgs : EventArgs
{
    internal AnnotationToolPreviewEventArgs(AnnotationToolPreview? preview) => Preview = preview;

    /// <summary>Gets the gesture to draw over the frame, or <see langword="null"/> to draw none.</summary>
    public AnnotationToolPreview? Preview { get; }
}
