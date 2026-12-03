using Broadside.Graphics;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <content>The resize handles of the selected image or path (issue #807): ISO 32000-2 §8.3.4 and §8.9.4.</content>
public sealed partial class ContentEditing
{
    /// <summary>The side of a resize handle, in viewport pixels.</summary>
    public const double HandleSize = 8;

    /// <summary>How many resize handles an item has: its four corners and the middles of its four sides.</summary>
    public const int HandleCount = 8;

    // A handle dragged past the opposite side stops this far short of it, in default user space units.
    private const double MinimumSize = 1;

    private int _handle = -1;
    private PdfRectangle _resized;

    /// <summary>Gets or sets the view's zoom (viewport pixels per point), which sizes the handles' reach; the shell sets it before a press.</summary>
    public double Zoom { get; set; } = 1;

    /// <summary>Gets or sets whether dragging a corner handle keeps the item's aspect ratio (the shell sets it while Shift is held).</summary>
    public bool Constrain { get; set; }

    /// <summary>Gets a value indicating whether a handle of the selected item is being dragged: the screen rectangle shows the new size.</summary>
    public bool IsResizing => _dragging && _handle >= 0;

    /// <summary>
    /// Writes the resize handles of an item that can be resized (<see cref="ContentItem.CanResize"/>), in viewport pixels: squares of
    /// <see cref="HandleSize"/> centered on its corners and the middles of its sides, counterclockwise from the bottom-left corner,
    /// where a drag or a resize in progress puts them. A press on one of the selected item's handles starts a resize.
    /// </summary>
    /// <param name="item">The item, usually <see cref="Selected"/>.</param>
    /// <param name="layout">The view's layout.</param>
    /// <param name="viewport">The view's viewport.</param>
    /// <param name="destination">Receives as many handles as fit.</param>
    /// <returns>The number of handles: <see cref="HandleCount"/>, or 0 when the item cannot be resized.</returns>
    /// <remarks>ISO 32000-2 §8.3.4. Allocates nothing.</remarks>
    public int GetHandles(ContentItem item, PageLayout layout, in Viewport viewport, Span<LayoutRectangle> destination)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(layout);
        if (!item.CanResize)
        {
            return 0;
        }

        PdfRectangle rect = Displayed(item);
        const double half = HandleSize / 2;
        for (int handle = 0; handle < HandleCount && handle < destination.Length; handle++)
        {
            (double x, double y) = HandlePoint(rect, handle);
            PathPoint center = layout.PageToViewport(viewport, item.PageIndex, x, y);
            destination[handle] = new LayoutRectangle(center.X - half, center.Y - half, HandleSize, HandleSize);
        }

        return HandleCount;
    }

    /// <summary>The bounds an item shows at: moved by a drag, or resized by a handle, in progress.</summary>
    private PdfRectangle Displayed(ContentItem item)
    {
        PdfRectangle rect = item.Bounds;
        if (!_dragging || !ReferenceEquals(item, _selected))
        {
            return rect;
        }

        return _handle >= 0
            ? _resized
            : new PdfRectangle(rect.Left + _dragX, rect.Bottom + _dragY, rect.Right + _dragX, rect.Top + _dragY);
    }

    private int HitHandle(PdfRectangle rect, in PagePoint point)
    {
        double reach = HandleSize / Math.Max(Zoom, 1e-6);
        for (int handle = 0; handle < HandleCount; handle++)
        {
            (double x, double y) = HandlePoint(rect, handle);
            if (Math.Abs(point.X - x) <= reach && Math.Abs(point.Y - y) <= reach)
            {
                return handle;
            }
        }

        return -1;
    }

    // The handles counterclockwise from the bottom-left corner, in default user space: corners and the middles of the sides.
    private static (double X, double Y) HandlePoint(PdfRectangle rect, int handle)
    {
        double midX = (rect.Left + rect.Right) / 2, midY = (rect.Bottom + rect.Top) / 2;
        return handle switch
        {
            0 => (rect.Left, rect.Bottom),
            1 => (midX, rect.Bottom),
            2 => (rect.Right, rect.Bottom),
            3 => (rect.Right, midY),
            4 => (rect.Right, rect.Top),
            5 => (midX, rect.Top),
            6 => (rect.Left, rect.Top),
            _ => (rect.Left, midY),
        };
    }

    /// <summary>The bounds with one handle dragged to a point: the opposite sides stay, and a corner keeps the aspect ratio while <see cref="Constrain"/>.</summary>
    private PdfRectangle ResizeArea(PdfRectangle bounds, int handle, in PagePoint point)
    {
        bool left = handle is 0 or 6 or 7, right = handle is 2 or 3 or 4, bottom = handle is 0 or 1 or 2, top = handle is 4 or 5 or 6;
        double x0 = left ? Math.Min(point.X, bounds.Right - MinimumSize) : bounds.Left;
        double x1 = right ? Math.Max(point.X, bounds.Left + MinimumSize) : bounds.Right;
        double y0 = bottom ? Math.Min(point.Y, bounds.Top - MinimumSize) : bounds.Bottom;
        double y1 = top ? Math.Max(point.Y, bounds.Bottom + MinimumSize) : bounds.Top;
        if (Constrain && (left || right) && (bottom || top) && bounds.Width > 0 && bounds.Height > 0)
        {
            double scale = Math.Max((x1 - x0) / bounds.Width, (y1 - y0) / bounds.Height);
            double width = bounds.Width * scale, height = bounds.Height * scale;
            (x0, x1) = left ? (x1 - width, x1) : (x0, x0 + width);
            (y0, y1) = bottom ? (y1 - height, y1) : (y0, y0 + height);
        }

        return new PdfRectangle(x0, y0, x1, y1);
    }
}
