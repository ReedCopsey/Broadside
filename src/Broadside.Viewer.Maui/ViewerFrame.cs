using SkiaSharp;

namespace Broadside.Viewer.Maui;

/// <summary>One composed frame: what the canvas shows, in device pixels, built on the UI thread and drawn by the view's paint.</summary>
/// <remarks>
/// The paint of a GPU view may run on its own thread (Android's GL thread), so a frame is an immutable record once published: the
/// controller never mutates the view model while the canvas reads it (<see cref="FramePresenter"/>).
/// </remarks>
internal sealed class ViewerFrame
{
    private Item[] _items = new Item[64];

    public enum ItemKind
    {
        Paper,
        Tile,
        Selection,
        Chrome,
        Handle,
        SearchMatch,
        CurrentMatch,

        // A segment of the annotation tools' preview (#637): a quad A to D filled with Color (0xAARRGGBB).
        ToolStroke,

        // A measurement's live reading (#667): Text in a box beside the point Destination.Left, Destination.Top; the pixel ratio in A.X.
        Readout,
    }

    public long Generation { get; set; }

    public int Count { get; private set; }

    public double Width { get; set; }

    public double Height { get; set; }

    /// <summary>Whether the pages are drawn with smart dark mode: the surroundings and the paper shown before tiles arrive turn dark.</summary>
    public bool IsDark { get; set; }

    /// <summary>The app's theme (<see cref="ViewerOptions.Theme"/>), or null for <see cref="ViewerTheme.Light"/> and, under dark mode, <see cref="ViewerTheme.Dark"/> (#665).</summary>
    public ViewerTheme? AppTheme { get; set; }

    /// <summary>The colors the frame draws with.</summary>
    public ViewerTheme Theme => ViewerTheme.Resolve(AppTheme, IsDark);

    public ReadOnlySpan<Item> Items => _items.AsSpan(0, Count);

    public void Add(in Item item)
    {
        if (Count == _items.Length)
        {
            Array.Resize(ref _items, _items.Length * 2);
        }

        _items[Count++] = item;
    }

    public ViewerFrame Reset()
    {
        Array.Clear(_items, 0, Count);
        Count = 0;
        IsDark = false;
        AppTheme = null;
        return this;
    }

    /// <summary>Draws the frame over the whole canvas (cleared to the viewer's background first, never left black).</summary>
    public void Draw(SKCanvas canvas, SKPaint paint, SKPathBuilder path)
    {
        ViewerTheme theme = Theme;
        canvas.Clear(new SKColor(theme.Background));
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
        foreach (ref readonly Item item in Items)
        {
            switch (item.Kind)
            {
                case ItemKind.Paper:
                    paint.Reset();
                    paint.Color = new SKColor(theme.Shadow);
                    canvas.DrawRect(Snap(item.Destination with { Left = item.Destination.Left + 1, Top = item.Destination.Top + 2, Right = item.Destination.Right + 1, Bottom = item.Destination.Bottom + 2 }), paint);
                    paint.Color = new SKColor(theme.Paper);
                    canvas.DrawRect(Snap(item.Destination), paint);
                    break;
                case ItemKind.Tile when item.Image is { } image:
                    paint.Reset();
                    canvas.DrawImage(image, Snap(item.Destination), sampling, paint);
                    break;
                case ItemKind.Selection or ItemKind.SearchMatch or ItemKind.CurrentMatch or ItemKind.ToolStroke:
                    paint.Reset();
                    paint.Color = item.Kind switch
                    {
                        ItemKind.SearchMatch => new SKColor(theme.SearchMatch),
                        ItemKind.CurrentMatch => new SKColor(theme.CurrentMatch),
                        ItemKind.ToolStroke => new SKColor(item.Color),
                        _ => new SKColor(theme.Selection),
                    };
                    paint.IsAntialias = true;
                    path.Reset();
                    path.MoveTo(item.A);
                    path.LineTo(item.B);
                    path.LineTo(item.C);
                    path.LineTo(item.D);
                    path.Close();
                    using (SKPath quad = path.Detach())
                    {
                        canvas.DrawPath(quad, paint);
                    }

                    break;
                case ItemKind.Readout when item.Text is { } text:
                    DrawReadout(canvas, paint, theme, text, item.Destination.Left, item.Destination.Top, item.A.X > 0 ? item.A.X : 1);
                    break;
                case ItemKind.Chrome:
                    paint.Reset();
                    paint.Color = new SKColor(ViewerTheme.WithAlpha(theme.Accent, 0xC0));
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = item.A.X;
                    canvas.DrawRect(item.Destination, paint);
                    break;
                case ItemKind.Handle:
                    paint.Reset();
                    paint.Color = new SKColor(theme.Accent);
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = item.A.Y;
                    canvas.DrawLine(item.Destination.Left, item.Destination.Top, item.Destination.Left, item.Destination.Bottom, paint);
                    paint.Style = SKPaintStyle.Fill;
                    canvas.DrawCircle(item.Destination.Left, item.B.Y, item.A.X, paint);
                    break;
            }
        }
    }

    // A measurement's reading in a rounded box of the chrome color, below and right of the pointer (#667).
    private static void DrawReadout(SKCanvas canvas, SKPaint paint, ViewerTheme theme, string text, float x, float y, float ratio)
    {
        using var font = new SKFont(SKTypeface.Default, 12 * ratio);
        float width = font.MeasureText(text);
        font.GetFontMetrics(out SKFontMetrics metrics);
        float pad = 4 * ratio, left = x + (12 * ratio), top = y + (12 * ratio);
        var box = new SKRect(left, top, left + width + (2 * pad), top + (metrics.Descent - metrics.Ascent) + (2 * pad));
        paint.Reset();
        paint.IsAntialias = true;
        paint.Color = new SKColor(theme.Chrome);
        canvas.DrawRoundRect(box, 3 * ratio, 3 * ratio, paint);
        paint.Color = new SKColor(theme.ChromeText);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = ratio;
        canvas.DrawRoundRect(box, 3 * ratio, 3 * ratio, paint);
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawText(text, left + pad, top + pad - metrics.Ascent, SKTextAlign.Left, font, paint);
    }

    // Whole device pixels: neighbouring tiles share their edges exactly, so no seam shows between them at any zoom.
    private static SKRect Snap(SKRect rect) =>
        new(MathF.Round(rect.Left), MathF.Round(rect.Top), MathF.Round(rect.Right), MathF.Round(rect.Bottom));

    /// <summary>One thing to draw. Selection and search-match quads use the four points; chrome carries its stroke width in A.X; handles their radius in A.X, stroke in A.Y and knob centre in B.Y.</summary>
    public readonly record struct Item(ItemKind Kind, SKRect Destination, SKImage? Image = null, SKPoint A = default, SKPoint B = default, SKPoint C = default, SKPoint D = default, uint Color = 0, string? Text = null);
}
