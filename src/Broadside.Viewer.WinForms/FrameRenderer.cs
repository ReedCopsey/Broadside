using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using Broadside.Graphics;
using Bitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// Turns tiles into GDI+ images and draws a <see cref="ViewerFrame"/> with a <see cref="Graphics"/>. One per view: it keeps the brush,
/// pen, polygon and image attributes it draws with, so a frame allocates nothing but what GDI+ itself does.
/// </summary>
/// <remarks>Used on the UI thread only, except <see cref="CreateImage"/>, which a background session calls on its workers.</remarks>
internal sealed class FrameRenderer : IDisposable
{
    private readonly PointF[] _quad = new PointF[4];
    private readonly SolidBrush _ink = new(Color.Black);
    private readonly Pen _pen = new(Color.Black);
    private readonly ImageAttributes _tiles = new();

    public FrameRenderer()
    {
        // A tile scaled during a zoom samples its own edge pixels, not transparent ones beyond them: no seam between tiles.
        _tiles.SetWrapMode(WrapMode.TileFlipXY);
    }

    // The light and dark themes' backgrounds, as the tests compare pixels with them.
    internal static Color Background => ThemeColors.ToColor(ViewerTheme.Light.Background);

    internal static Color DarkBackground => ThemeColors.ToColor(ViewerTheme.Dark.Background);

    /// <summary>Copies a tile's premultiplied BGRA pixels into a GDI+ bitmap of the same layout (<see cref="PixelFormat.Format32bppPArgb"/>).</summary>
    public static object CreateImage(Bitmap pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        var image = new System.Drawing.Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppPArgb);
        BitmapData data = image.LockBits(new Rectangle(0, 0, pixels.Width, pixels.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            ReadOnlySpan<byte> source = pixels.Pixels;
            int rowBytes = pixels.Width * 4;
            for (int y = 0; y < pixels.Height; y++)
            {
                // A bitmap over caller memory (a remote renderer) only promises each row's own width after its stride (issue #274).
                ReadOnlySpan<byte> row = source.Slice(y * pixels.Stride, rowBytes);
                unsafe
                {
                    row.CopyTo(new Span<byte>((byte*)data.Scan0 + ((long)y * data.Stride), rowBytes));
                }
            }
        }
        finally
        {
            image.UnlockBits(data);
        }

        return new TileImage(image, (long)pixels.Width * pixels.Height * 4);
    }

    /// <summary>
    /// Draws <paramref name="frame"/> over a <paramref name="width"/> × <paramref name="height"/> device-pixel area in
    /// <paramref name="theme"/>'s colors (the light or dark theme, by the frame, when it is null). The frame is in device pixels too.
    /// </summary>
    public void Draw(System.Drawing.Graphics graphics, ViewerFrame? frame, int width, int height, ViewerTheme? theme)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ThemeColors colors = ThemeColors.For(ViewerTheme.Resolve(theme, frame?.IsDark ?? false));
        graphics.FillRectangle(colors.Background, 0, 0, width, height);
        if (frame is null || frame.Count == 0)
        {
            return;
        }

        graphics.InterpolationMode = InterpolationMode.Bilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.CompositingQuality = CompositingQuality.HighSpeed;
        foreach (ref readonly ViewerFrame.Item item in frame.Items)
        {
            switch (item.Kind)
            {
                case ViewerFrame.ItemKind.Paper:
                    Rectangle paper = Snap(item.Destination);
                    graphics.FillRectangle(colors.Shadow, paper.X + 1, paper.Y + 2, paper.Width, paper.Height);
                    graphics.FillRectangle(colors.Paper, paper);
                    break;
                case ViewerFrame.ItemKind.Tile when item.Image is TileImage tile:
                    Rectangle destination = Snap(item.Destination);
                    graphics.DrawImage(tile.Image, destination, 0, 0, tile.Image.Width, tile.Image.Height, GraphicsUnit.Pixel, _tiles);
                    break;
                case ViewerFrame.ItemKind.SearchMatch:
                    FillQuad(graphics, colors.SearchMatch, item);
                    break;
                case ViewerFrame.ItemKind.CurrentSearchMatch:
                    FillQuad(graphics, colors.CurrentMatch, item);
                    break;
                case ViewerFrame.ItemKind.Selection:
                    FillQuad(graphics, colors.Selection, item);
                    break;
                case ViewerFrame.ItemKind.ToolStroke when item.Image is uint argb:
                    _ink.Color = ThemeColors.ToColor(argb);
                    FillQuad(graphics, _ink, item);
                    break;
                case ViewerFrame.ItemKind.Chrome:
                    _pen.Color = colors.AccentFrame.Color;
                    _pen.Width = (float)item.A.X;
                    LayoutRectangle r = item.Destination;
                    graphics.DrawRectangle(_pen, (float)r.X, (float)r.Y, (float)Math.Max(0, r.Width), (float)Math.Max(0, r.Height));
                    break;
                case ViewerFrame.ItemKind.Handle:
                    _pen.Color = colors.Accent.Color;
                    _pen.Width = (float)item.A.Y;
                    LayoutRectangle d = item.Destination;
                    graphics.DrawLine(_pen, (float)d.X, (float)d.Y, (float)d.X, (float)d.Bottom);
                    float radius = (float)item.A.X;
                    SmoothingMode smoothing = graphics.SmoothingMode;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.FillEllipse(colors.Accent, (float)d.X - radius, (float)item.B.Y - radius, radius * 2, radius * 2);
                    graphics.SmoothingMode = smoothing;
                    break;
            }
        }
    }

    public void Dispose()
    {
        _ink.Dispose();
        _pen.Dispose();
        _tiles.Dispose();
    }

    private void FillQuad(System.Drawing.Graphics graphics, Brush brush, in ViewerFrame.Item item)
    {
        _quad[0] = new PointF((float)item.A.X, (float)item.A.Y);
        _quad[1] = new PointF((float)item.B.X, (float)item.B.Y);
        _quad[2] = new PointF((float)item.C.X, (float)item.C.Y);
        _quad[3] = new PointF((float)item.D.X, (float)item.D.Y);
        graphics.FillPolygon(brush, _quad);
    }

    private static Rectangle Snap(in LayoutRectangle r)
    {
        int left = (int)Math.Round(r.X);
        int top = (int)Math.Round(r.Y);
        return new Rectangle(left, top, Math.Max(0, (int)Math.Round(r.Right) - left), Math.Max(0, (int)Math.Round(r.Bottom) - top));
    }
}

/// <summary>
/// A tile's GDI+ bitmap. Its pixels live in native memory the garbage collector cannot see, so it reports them as memory pressure for
/// as long as it lives: the surface and frames drop tile images without disposing them (a frame may still draw one), and the
/// finalizer releases them.
/// </summary>
internal sealed class TileImage
{
    private readonly long _bytes;

    public TileImage(System.Drawing.Bitmap image, long bytes)
    {
        Image = image;
        _bytes = bytes;
        GC.AddMemoryPressure(bytes);
    }

    ~TileImage()
    {
        GC.RemoveMemoryPressure(_bytes);
    }

    public System.Drawing.Bitmap Image { get; }
}

/// <summary>A theme's colors as GDI+ brushes, made once per theme.</summary>
internal sealed class ThemeColors
{
    private static readonly ConditionalWeakTable<ViewerTheme, ThemeColors> Cache = [];

    private ThemeColors(ViewerTheme theme)
    {
        Theme = theme;
        Background = Brush(theme.Background);
        Paper = Brush(theme.Paper);
        Shadow = Brush(theme.Shadow);
        Selection = Brush(theme.Selection);
        SearchMatch = Brush(theme.SearchMatch);
        CurrentMatch = Brush(theme.CurrentMatch);
        Focus = Brush(theme.Focus);
        Chrome = Brush(theme.Chrome);
        ChromeText = Brush(theme.ChromeText);
        Accent = Brush(theme.Accent);
        AccentFrame = Brush(ViewerTheme.WithAlpha(theme.Accent, 0xC0));
    }

    public ViewerTheme Theme { get; }

    public SolidBrush Background { get; }

    public SolidBrush Paper { get; }

    public SolidBrush Shadow { get; }

    public SolidBrush Selection { get; }

    public SolidBrush SearchMatch { get; }

    public SolidBrush CurrentMatch { get; }

    public SolidBrush Focus { get; }

    public SolidBrush Chrome { get; }

    public SolidBrush ChromeText { get; }

    public SolidBrush Accent { get; }

    /// <summary>A selected annotation's frame: the accent, a little translucent.</summary>
    public SolidBrush AccentFrame { get; }

    public static ThemeColors For(ViewerTheme theme) => Cache.GetValue(theme, static theme => new ThemeColors(theme));

    public static Color ToColor(uint argb) => Color.FromArgb(unchecked((int)argb));

    private static SolidBrush Brush(uint argb) => new(ToColor(argb));
}
