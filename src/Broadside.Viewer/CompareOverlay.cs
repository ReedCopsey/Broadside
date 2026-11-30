using System.Buffers;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// The overlay mode of a compare view (<see cref="CompareMode.Overlay"/>): renders the two pages of a <see cref="PagePair"/> into one
/// tile, the original tinted red and the revision tinted cyan, multiplied, so ink both pages share shows dark, ink only the original
/// has shows red and ink only the revision has shows cyan.
/// </summary>
/// <remarks>
/// <para>
/// Not a spec feature; pixels as ISO 32000-2 §8.3.2.2 (device space) places them. Issue #680. A composer at the surface level (ADR
/// 0006): each session renders its own tile from its own display list off the UI thread (ADR 0013), and the two tiles are blended
/// before the result is presented to the target surface; display lists are never merged and backends are unchanged.
/// </para>
/// <para>
/// The pages align by their top-left corners, the revision moved by <see cref="OffsetX"/> and <see cref="OffsetY"/> (an anchor the user
/// picked), and drawn at the original's scale unless <see cref="ScaleToOriginal"/> asks to fit its width to the original's. A tile is in
/// the pixels of the pair's original page (of its revised page when the revision inserted it). Set the properties from the UI thread
/// between renders.
/// </para>
/// </remarks>
public sealed class CompareOverlay
{
    private double _opacity = 1;

    /// <summary>Creates the overlay renderer of a comparison.</summary>
    /// <param name="comparison">The comparison whose page pairs are drawn.</param>
    /// <exception cref="ArgumentNullException"><paramref name="comparison"/> is <see langword="null"/>.</exception>
    public CompareOverlay(DocumentComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        Comparison = comparison;
    }

    /// <summary>Gets the comparison.</summary>
    public DocumentComparison Comparison { get; }

    /// <summary>Gets or sets how strongly the revision shows, from 0 (the original alone) to 1 (both fully, the default).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 0 and 1.</exception>
    public double Opacity
    {
        get => _opacity;
        set
        {
            if (!(value >= 0 && value <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The opacity is from 0 to 1.");
            }

            _opacity = value;
        }
    }

    /// <summary>Gets or sets how far the revised page is moved right of the original's top-left corner, in points. Default 0.</summary>
    public double OffsetX { get; set; }

    /// <summary>Gets or sets how far the revised page is moved down from the original's top-left corner, in points. Default 0.</summary>
    public double OffsetY { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the revised page is scaled so its width matches the original's (for a revision saved at
    /// another page size). Default <see langword="false"/>: both at the same scale.
    /// </summary>
    public bool ScaleToOriginal { get; set; }

    /// <summary>
    /// Blends two tiles of the same size into a third: each pixel's luminance tints the original red and the revision cyan (the
    /// revision faded toward white by <paramref name="opacity"/>), and the two are multiplied. Translucent pixels are read over white.
    /// </summary>
    /// <param name="original">The original's pixels, premultiplied BGRA.</param>
    /// <param name="revised">The revision's pixels, premultiplied BGRA, the same size.</param>
    /// <param name="destination">Where the opaque result goes, the same size; it may be either input.</param>
    /// <param name="opacity">How strongly the revision shows, from 0 to 1.</param>
    /// <exception cref="ArgumentNullException">A bitmap is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The bitmaps differ in size.</exception>
    /// <remarks>Not a spec feature. Allocates nothing: the per-tile step of the overlay.</remarks>
    public static void Compose(Bitmap original, Bitmap revised, Bitmap destination, double opacity)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(revised);
        ArgumentNullException.ThrowIfNull(destination);
        if (original.Width != revised.Width || original.Height != revised.Height
            || original.Width != destination.Width || original.Height != destination.Height)
        {
            throw new ArgumentException("The three bitmaps must be the same size.", nameof(destination));
        }

        int alpha = (int)Math.Round(Math.Clamp(opacity, 0, 1) * 255);
        for (int y = 0; y < original.Height; y++)
        {
            ComposeRow(original.GetRow(y), revised.GetRow(y), destination.GetRow(y), original.Width, alpha);
        }
    }

    /// <summary>Renders the whole of one page pair as one tile at a scale and presents it to <paramref name="surface"/>.</summary>
    /// <param name="pairIndex">The pair's position in <see cref="DocumentComparison.Pages"/>.</param>
    /// <param name="scale">Pixels per point.</param>
    /// <param name="surface">Where the blended pixels go.</param>
    /// <param name="cancellationToken">Stops the render; nothing is presented then.</param>
    /// <returns>The tile presented, in the pixels of the pair's original page (or its revised page when it has no original).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pairIndex"/> is not a pair.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled or a session closed.</exception>
    /// <remarks>ISO 32000-2 §8.3.2.2 and §14.11.2 (the crop box is the region drawn).</remarks>
    public async Task<Tile> RenderPageAsync(int pairIndex, double scale, IRenderSurface surface, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surface);
        (DocumentSession session, int page) = Base(Pair(pairIndex));
        Tile tile = await session.GetPageTileAsync(page, scale, 0, cancellationToken).ConfigureAwait(true);
        await RenderTileAsync(pairIndex, tile, surface, cancellationToken).ConfigureAwait(true);
        return tile;
    }

    /// <summary>
    /// Renders one tile of a page pair: the original's tile and the revision's pixels under it, blended with <see cref="Compose"/>, and
    /// presents the result to <paramref name="surface"/>.
    /// </summary>
    /// <param name="pairIndex">The pair's position in <see cref="DocumentComparison.Pages"/>.</param>
    /// <param name="tile">The tile, in the pixels of the pair's original page (of its revised page when it has no original).</param>
    /// <param name="surface">Where the blended pixels go.</param>
    /// <param name="cancellationToken">Stops the render; nothing is presented then.</param>
    /// <returns>A task that completes once the tile has been presented.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pairIndex"/> is not a pair.</exception>
    /// <exception cref="ArgumentException">The tile's region is empty.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled or a session closed.</exception>
    /// <remarks>ISO 32000-2 §8.3.2.2 and §14.11.2.</remarks>
    public async Task RenderTileAsync(int pairIndex, Tile tile, IRenderSurface surface, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surface);
        PagePair pair = Pair(pairIndex);
        int width = tile.Region.Width, height = tile.Region.Height;
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException("A tile needs a non-empty region.", nameof(tile));
        }

        int stride = width * 4, length = stride * height;
        byte[] original = ArrayPool<byte>.Shared.Rent(length);
        byte[] revised = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            original.AsSpan(0, length).Fill(0xFF);
            revised.AsSpan(0, length).Fill(0xFF);
            (DocumentSession baseSession, int basePage) = Base(pair);
            if (pair.OriginalPage is { } o)
            {
                await Comparison.Original.RenderTileAsync(tile with { PageIndex = o }, new Capture(original, stride, width, height, 0, 0), cancellationToken)
                    .ConfigureAwait(true);
            }

            if (pair.RevisedPage is { } r)
            {
                double scale = tile.Scale;
                if (ScaleToOriginal && pair.OriginalPage is { } fit)
                {
                    PageMetrics from = await Comparison.Revised.GetPageMetricsAsync(r, cancellationToken).ConfigureAwait(true);
                    PageMetrics to = await Comparison.Original.GetPageMetricsAsync(fit, cancellationToken).ConfigureAwait(true);
                    scale *= from.Width > 0 ? to.Width / from.Width : 1;
                }

                Tile whole = await Comparison.Revised.GetPageTileAsync(r, scale, tile.Rotation, cancellationToken).ConfigureAwait(true);
                Tile reference = await baseSession.GetPageTileAsync(basePage, tile.Scale, tile.Rotation, cancellationToken).ConfigureAwait(true);
                int dx = pair.OriginalPage is null ? 0 : (int)Math.Round(OffsetX * tile.Scale);
                int dy = pair.OriginalPage is null ? 0 : (int)Math.Round(OffsetY * tile.Scale);

                // The tile's area in the revised page's pixels, clipped to that page.
                int x = tile.Region.X - reference.Region.X - dx + whole.Region.X;
                int y = tile.Region.Y - reference.Region.Y - dy + whole.Region.Y;
                int left = Math.Max(x, whole.Region.X), top = Math.Max(y, whole.Region.Y);
                int right = Math.Min(x + width, whole.Region.X + whole.Region.Width);
                int bottom = Math.Min(y + height, whole.Region.Y + whole.Region.Height);
                if (right > left && bottom > top)
                {
                    var part = new Tile(r, scale, new PixelRectangle(left, top, right - left, bottom - top)) { Rotation = tile.Rotation, Layers = tile.Layers };
                    await Comparison.Revised.RenderTileAsync(part, new Capture(revised, stride, width, height, left - x, top - y), cancellationToken)
                        .ConfigureAwait(true);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var originalPixels = new Bitmap(original.AsMemory(0, length), width, height, stride);
            using var revisedPixels = new Bitmap(revised.AsMemory(0, length), width, height, stride);
            Compose(originalPixels, revisedPixels, originalPixels, _opacity);
            surface.Present(tile, originalPixels);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(original);
            ArrayPool<byte>.Shared.Return(revised);
        }
    }

    private static void ComposeRow(ReadOnlySpan<byte> original, ReadOnlySpan<byte> revised, Span<byte> destination, int width, int alpha)
    {
        int length = width * 4;
        original = original[..length];
        revised = revised[..length];
        destination = destination[..length];
        for (int i = 0; i < length; i += 4)
        {
            int oCover = 255 - original[i + 3], nCover = 255 - revised[i + 3];

            // Premultiplied over white: c + (255 - a). Luminance with the BT.601 weights in eighths of a byte.
            int lo = (((original[i + 2] + oCover) * 77) + ((original[i + 1] + oCover) * 150) + ((original[i] + oCover) * 29) + 128) >> 8;
            int ln = (((revised[i + 2] + nCover) * 77) + ((revised[i + 1] + nCover) * 150) + ((revised[i] + nCover) * 29) + 128) >> 8;

            // Original tinted red: (R 255, G lo, B lo). Revision tinted cyan, faded toward white: (R 255 - (255 - ln)·alpha, G 255, B 255).
            // Their product per channel is (R red, G lo, B lo).
            int red = 255 - ((((255 - ln) * alpha) + 127) / 255);
            destination[i] = (byte)lo;
            destination[i + 1] = (byte)lo;
            destination[i + 2] = (byte)red;
            destination[i + 3] = 255;
        }
    }

    private PagePair Pair(int pairIndex)
    {
        IReadOnlyList<PagePair> pages = Comparison.Pages;
        ArgumentOutOfRangeException.ThrowIfNegative(pairIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pairIndex, pages.Count);
        return pages[pairIndex];
    }

    private (DocumentSession Session, int Page) Base(PagePair pair) =>
        pair.OriginalPage is { } o ? (Comparison.Original, o) : (Comparison.Revised, pair.RevisedPage ?? 0);

    /// <summary>Copies a presented tile into a buffer at an offset, clipped to the buffer.</summary>
    private sealed class Capture(byte[] buffer, int stride, int width, int height, int x, int y) : IRenderSurface
    {
        public void Present(Tile tile, Bitmap pixels)
        {
            int columns = Math.Min(pixels.Width, width - x);
            for (int row = 0; row < pixels.Height && y + row < height; row++)
            {
                pixels.GetRow(row)[..(columns * 4)].CopyTo(buffer.AsSpan(((y + row) * stride) + (x * 4), columns * 4));
            }
        }
    }
}
