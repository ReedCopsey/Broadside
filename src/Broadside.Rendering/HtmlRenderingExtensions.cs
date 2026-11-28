using Broadside.Layout;

namespace Broadside.Rendering;

/// <summary>
/// Gives the HTML export (<see cref="LayoutTree.SaveHtml"/>) the software rasterizer, so figures drawn with paths, figures of several
/// images and images that are not a baseline JPEG are written as PNG images too.
/// </summary>
/// <remarks>
/// ISO 32000-2 §14.8.4.8.5 (<c>Figure</c>), §14.8.5.4.3 (<c>BBox</c>), §8.9 (images); ISO/IEC 15948 (PNG). Each figure is rendered into
/// its own bitmap by its own <see cref="SoftwareRasterizer"/>, so trees can be written from several threads at once.
/// </remarks>
public static class HtmlRenderingExtensions
{
    /// <summary>The scale <see cref="UseFigureRasterizer(HtmlSaveOptions)"/> renders a figure's region at: 2, 144 DPI, sharp on high-density screens.</summary>
    public const double DefaultScale = 2;

    /// <summary>
    /// Returns a copy of <paramref name="options"/> that writes each figure the core cannot pass through as a PNG image: a single
    /// upright image at its own resolution (<see cref="PdfImageRenderingExtensions.SavePng(Images.ExtractedImage, Stream)"/>), any
    /// other figure its region of the page rendered at <see cref="DefaultScale"/>.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <returns>The changed copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <remarks>ISO 32000-2 §14.8.4.8.5 and §8.9; ISO/IEC 15948.</remarks>
    public static HtmlSaveOptions UseFigureRasterizer(this HtmlSaveOptions options) => UseFigureRasterizer(options, DefaultScale);

    /// <summary>
    /// Returns a copy of <paramref name="options"/> that writes each figure the core cannot pass through as a PNG image: a single
    /// upright image at its own resolution, any other figure its region of the page rendered at <paramref name="scale"/>.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="scale">Device pixels per point for rendered regions (1 is 72 DPI), greater than 0.</param>
    /// <returns>The changed copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not a positive finite number.</exception>
    /// <remarks>
    /// ISO 32000-2 §14.8.4.8.5 and §8.9; ISO/IEC 15948. An image that cannot be decoded writes nothing, with its diagnostic recorded on
    /// the document, and its figure keeps its alternate description; a region is rendered on white with the page's annotations.
    /// </remarks>
    public static HtmlSaveOptions UseFigureRasterizer(this HtmlSaveOptions options, double scale)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be a positive finite number.");
        }

        return options.UseFigureRenderer((figure, stream) => Render(figure, stream, scale));
    }

    private static bool Render(HtmlFigure figure, Stream stream, double scale)
    {
        if (figure.Image is { } image)
        {
            return image.SavePng(stream);
        }

        if (figure.Region.Width <= 0 || figure.Region.Height <= 0)
        {
            return false;
        }

        using var rasterizer = new SoftwareRasterizer();
        using Bitmap bitmap = rasterizer.Render(figure.Page, new RenderOptions().WithScale(scale).WithRegion(figure.Region));
        if (bitmap.Width == 0 || bitmap.Height == 0)
        {
            return false;
        }

        bitmap.SavePng(stream);
        return true;
    }
}
