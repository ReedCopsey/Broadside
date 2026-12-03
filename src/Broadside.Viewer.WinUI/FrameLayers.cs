using Broadside.Graphics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Broadside.Viewer.WinUI;

/// <summary>
/// Shows a <see cref="ViewerFrame"/> with XAML elements, reused from frame to frame: paper rectangles, tile images, search and
/// selection quadrilaterals, focus rings and selection handles, back to front. The XAML compositor draws them (on the GPU).
/// </summary>
/// <remarks>
/// Positions arrive in device pixels and are set in device-independent units (pixels divided by the rasterization scale). Brushes
/// are per instance: XAML objects belong to the thread that made them, and each window may have its own.
/// </remarks>
internal sealed class FrameLayers
{
    private ThemeBrushes _brushes = ThemeBrushes.For(ViewerTheme.Light, null);

    private readonly Pool<Rectangle> _papers;
    private readonly Pool<Image> _tiles;
    private readonly Pool<Polygon> _quads;
    private readonly Pool<Rectangle> _rings;
    private readonly Pool<Rectangle> _bars;
    private readonly Pool<Ellipse> _knobs;
    private readonly Pool<Border> _readouts;

    public FrameLayers(Panel host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _papers = new Pool<Rectangle>(host, () => new Rectangle { StrokeThickness = 1 });
        _tiles = new Pool<Image>(host, () => new Image { Stretch = Stretch.Fill });
        _quads = new Pool<Polygon>(host, () => new Polygon { Points = { default, default, default, default } });
        _rings = new Pool<Rectangle>(host, () => new Rectangle());
        _bars = new Pool<Rectangle>(host, () => new Rectangle());
        _knobs = new Pool<Ellipse>(host, () => new Ellipse());
        _readouts = new Pool<Border>(host, () => new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(4), Child = new TextBlock { FontSize = 12 } });
    }

    /// <summary>How many tile images the last frame showed (diagnostics and tests).</summary>
    public int TileCount { get; private set; }

    /// <summary>Gets the brushes of the theme the last frame was drawn in (#665).</summary>
    public ThemeBrushes Brushes => _brushes;

    public void Apply(ViewerFrame frame, double ratio)
    {
        double scale = ratio > 0 ? 1 / ratio : 1;
        _papers.Begin();
        _tiles.Begin();
        _quads.Begin();
        _rings.Begin();
        _bars.Begin();
        _knobs.Begin();
        _readouts.Begin();
        ThemeBrushes brushes = _brushes = ThemeBrushes.For(frame.Theme, _brushes);
        foreach (ref readonly ViewerFrame.Item item in frame.Items)
        {
            LayoutRectangle d = item.Destination;
            switch (item.Kind)
            {
                case ViewerFrame.ItemKind.Paper:
                    Rectangle sheet = _papers.Next();
                    sheet.Fill = brushes.Paper;
                    sheet.Stroke = brushes.Shadow;
                    Place(sheet, d, scale);
                    break;
                case ViewerFrame.ItemKind.Tile when item.Image is WriteableTileImage image:
                    Image tile = _tiles.Next();
                    if (!ReferenceEquals(tile.Source, image.Bitmap))
                    {
                        tile.Source = image.Bitmap;
                    }

                    Place(tile, d, scale);
                    break;
                case ViewerFrame.ItemKind.SearchMatch or ViewerFrame.ItemKind.CurrentMatch or ViewerFrame.ItemKind.Selection:
                    Polygon quad = _quads.Next();
                    quad.Fill = item.Kind switch
                    {
                        ViewerFrame.ItemKind.SearchMatch => brushes.SearchMatch,
                        ViewerFrame.ItemKind.CurrentMatch => brushes.CurrentMatch,
                        _ => brushes.Selection,
                    };
                    PointCollection points = quad.Points;
                    points[0] = ToPoint(item.A, scale);
                    points[1] = ToPoint(item.B, scale);
                    points[2] = ToPoint(item.C, scale);
                    points[3] = ToPoint(item.D, scale);
                    break;
                case ViewerFrame.ItemKind.ToolStroke:
                    Polygon stroke = _quads.Next();
                    uint argb = item.Color;
                    stroke.Fill = new SolidColorBrush(ColorHelper.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
                    PointCollection corners = stroke.Points;
                    corners[0] = ToPoint(item.A, scale);
                    corners[1] = ToPoint(item.B, scale);
                    corners[2] = ToPoint(item.C, scale);
                    corners[3] = ToPoint(item.D, scale);
                    break;
                case ViewerFrame.ItemKind.Chrome:
                    Rectangle ring = _rings.Next();
                    ring.Stroke = brushes.AccentFrame;
                    ring.StrokeThickness = Math.Max(item.Width * scale, 1);
                    Place(ring, d, scale);
                    break;
                case ViewerFrame.ItemKind.Readout when item.Text is { } text:
                    // A measurement's reading below and right of the pointer (#667), in the theme's chrome colors.
                    Border readout = _readouts.Next();
                    readout.Background = brushes.Chrome;
                    readout.BorderBrush = brushes.ChromeText;
                    var label = (TextBlock)readout.Child;
                    label.Foreground = brushes.ChromeText;
                    label.Text = text;
                    Canvas.SetLeft(readout, (d.X * scale) + 12);
                    Canvas.SetTop(readout, (d.Y * scale) + 12);
                    break;
                case ViewerFrame.ItemKind.Handle:
                    double width = 2 * ratio;
                    Rectangle bar = _bars.Next();
                    bar.Fill = brushes.Accent;
                    Place(bar, new LayoutRectangle(d.X - (width / 2), d.Y, width, d.Height), scale);
                    double radius = item.Width;
                    Ellipse knob = _knobs.Next();
                    knob.Fill = brushes.Accent;
                    Place(knob, new LayoutRectangle(d.X - radius, d.Bottom, 2 * radius, 2 * radius), scale);
                    break;
            }
        }

        TileCount = _tiles.Used;
        _papers.End();
        _tiles.End();
        _quads.End();
        _rings.End();
        _bars.End();
        _knobs.End();
        _readouts.End();
    }

    private static void Place(FrameworkElement element, in LayoutRectangle r, double scale)
    {
        Canvas.SetLeft(element, r.X * scale);
        Canvas.SetTop(element, r.Y * scale);
        element.Width = Math.Max(r.Width * scale, 0);
        element.Height = Math.Max(r.Height * scale, 0);
    }

    private static Point ToPoint(PathPoint p, double scale) => new(p.X * scale, p.Y * scale);

    /// <summary>
    /// Elements of one kind in their own canvas, stacked in the order the kinds were created (paper under tiles under marks), reused
    /// from frame to frame: the unused rest is collapsed.
    /// </summary>
    private sealed class Pool<T>
        where T : FrameworkElement
    {
        private readonly Canvas _canvas = new() { IsHitTestVisible = false };
        private readonly List<T> _elements = [];
        private readonly Func<T> _create;

        public Pool(Panel host, Func<T> create)
        {
            _create = create;
            host.Children.Add(_canvas);
        }

        public int Used { get; private set; }

        public void Begin() => Used = 0;

        public T Next()
        {
            T element;
            if (Used < _elements.Count)
            {
                element = _elements[Used];
                element.Visibility = Visibility.Visible;
            }
            else
            {
                element = _create();
                _elements.Add(element);
                _canvas.Children.Add(element);
            }

            Used++;
            return element;
        }

        public void End()
        {
            for (int i = Used; i < _elements.Count; i++)
            {
                if (_elements[i].Visibility != Visibility.Collapsed)
                {
                    _elements[i].Visibility = Visibility.Collapsed;
                    if (_elements[i] is Image image)
                    {
                        image.Source = null; // the tile's bitmap can go once nothing shows it
                    }
                }
            }
        }
    }
}
