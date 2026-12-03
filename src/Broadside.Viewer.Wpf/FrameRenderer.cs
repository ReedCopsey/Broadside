using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Broadside.Graphics;
using Broadside.Rendering;

namespace Broadside.Viewer.Wpf;

/// <summary>Turns tiles into WPF images and draws a <see cref="ViewerFrame"/> into a <see cref="DrawingContext"/>.</summary>
internal static class FrameRenderer
{
    // The light and dark themes' backgrounds, as the tests compare pixels with them.
    internal static Color Background => ThemeBrushes.ToColor(ViewerTheme.Light.Background);

    internal static Color DarkBackground => ThemeBrushes.ToColor(ViewerTheme.Dark.Background);

    public static unsafe object CreateImage(Bitmap pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        BitmapSource image;
        Span<byte> span = pixels.Pixels;
        int stride = pixels.Stride;

        // WIC reads Stride x Height bytes. A bitmap over caller memory (a remote renderer) only promises the last row's own width
        // after its stride, so such a buffer is packed first rather than read past its end (issue #274).
        if ((long)stride * pixels.Height > span.Length)
        {
            int rowBytes = pixels.Width * 4;
            byte[] packed = new byte[checked(rowBytes * pixels.Height)];
            for (int y = 0; y < pixels.Height; y++)
            {
                span.Slice(y * stride, rowBytes).CopyTo(packed.AsSpan(y * rowBytes));
            }

            span = packed;
            stride = rowBytes;
        }

        fixed (byte* source = span)
        {
            image = BitmapSource.Create(
                pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null, (IntPtr)source, stride * pixels.Height, stride);
        }

        image.Freeze();
        return image;
    }

    /// <summary>
    /// Draws <paramref name="frame"/> over a <paramref name="width"/> × <paramref name="height"/> (DIPs) area at <paramref name="ratio"/>
    /// pixels per DIP, in <paramref name="theme"/>'s colors (the light or dark theme, by the frame, when it is null).
    /// </summary>
    public static void Draw(DrawingContext context, ViewerFrame? frame, double width, double height, double ratio, ViewerTheme? theme)
    {
        bool dark = frame?.IsDark ?? false;
        ThemeBrushes brushes = ThemeBrushes.For(ViewerTheme.Resolve(theme, dark));
        context.DrawRectangle(brushes.Background, null, new Rect(0, 0, width, height));
        if (frame is null || frame.Count == 0 || ratio <= 0)
        {
            return;
        }

        // Device pixels from here on: whole-pixel rectangles share their edges exactly, so no seam shows between tiles at any zoom.
        context.PushTransform(new ScaleTransform(1 / ratio, 1 / ratio));
        foreach (ref readonly ViewerFrame.Item item in frame.Items)
        {
            switch (item.Kind)
            {
                case ViewerFrame.ItemKind.Paper:
                    Rect paper = Snap(item.Destination);
                    context.DrawRectangle(brushes.Shadow, null, new Rect(paper.X + 1, paper.Y + 2, paper.Width, paper.Height));
                    context.DrawRectangle(brushes.Paper, null, paper);
                    break;
                case ViewerFrame.ItemKind.Tile when item.Image is ImageSource image:
                    context.DrawImage(image, Snap(item.Destination));
                    break;
                case ViewerFrame.ItemKind.SearchMatch:
                    context.DrawGeometry(brushes.SearchMatch, null, Quad(item));
                    break;
                case ViewerFrame.ItemKind.CurrentSearchMatch:
                    context.DrawGeometry(brushes.CurrentMatch, null, Quad(item));
                    break;
                case ViewerFrame.ItemKind.Selection:
                    context.DrawGeometry(brushes.Selection, null, Quad(item));
                    break;
                case ViewerFrame.ItemKind.ToolStroke when item.Image is uint argb:
                    var ink = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
                    ink.Freeze();
                    context.DrawGeometry(ink, null, Quad(item));
                    break;
                case ViewerFrame.ItemKind.Readout when item.Image is string text:
                    DrawReadout(context, brushes, text, item.Destination.X, item.Destination.Y, item.A.X);
                    break;
                case ViewerFrame.ItemKind.Chrome:
                    var chrome = new Pen(brushes.AccentFrame, item.A.X);
                    chrome.Freeze();
                    context.DrawRectangle(null, chrome, ToRect(item.Destination));
                    break;
                case ViewerFrame.ItemKind.Handle:
                    var stem = new Pen(brushes.Accent, item.A.Y);
                    stem.Freeze();
                    LayoutRectangle d = item.Destination;
                    context.DrawLine(stem, new Point(d.X, d.Y), new Point(d.X, d.Bottom));
                    context.DrawEllipse(brushes.Accent, null, new Point(d.X, item.B.Y), item.A.X, item.A.X);
                    break;
            }
        }

        context.Pop();
    }

    /// <summary>A measurement's reading in a rounded box of the chrome color, below and right of the pointer (#667).</summary>
    private static void DrawReadout(DrawingContext context, ThemeBrushes brushes, string text, double x, double y, double ratio)
    {
        double scale = ratio > 0 ? ratio : 1;
        var formatted = new FormattedText(
            text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12 * scale, brushes.ChromeText, scale);
        double pad = 4 * scale, left = x + (12 * scale), top = y + (12 * scale);
        var border = new Pen(brushes.ChromeText, scale);
        border.Freeze();
        context.DrawRoundedRectangle(brushes.Chrome, border, new Rect(left, top, formatted.Width + (2 * pad), formatted.Height + (2 * pad)), 3 * scale, 3 * scale);
        context.DrawText(formatted, new Point(left + pad, top + pad));
    }

    private static StreamGeometry Quad(in ViewerFrame.Item item)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext path = geometry.Open())
        {
            path.BeginFigure(ToPoint(item.A), isFilled: true, isClosed: true);
            path.LineTo(ToPoint(item.B), isStroked: false, isSmoothJoin: false);
            path.LineTo(ToPoint(item.C), isStroked: false, isSmoothJoin: false);
            path.LineTo(ToPoint(item.D), isStroked: false, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point ToPoint(PathPoint point) => new(point.X, point.Y);

    private static Rect ToRect(in LayoutRectangle r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));

    private static Rect Snap(in LayoutRectangle r)
    {
        double left = Math.Round(r.X);
        double top = Math.Round(r.Y);
        return new Rect(left, top, Math.Max(0, Math.Round(r.Right) - left), Math.Max(0, Math.Round(r.Bottom) - top));
    }
}
