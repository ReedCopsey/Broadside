using System.Globalization;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.TestSupport;
using StbImageSharp;

namespace Broadside.Rendering.Tests.ResvgSuite;

/// <summary>How the import of one resvg test ended.</summary>
internal enum ResvgOutcomeKind
{
    /// <summary>The render matches the reference PNG within <see cref="ResvgComparison.ChannelTolerance"/> and <see cref="ResvgComparison.DifferingPixelLimit"/>.</summary>
    Pass,

    /// <summary>Imported and rendered, but too many pixels differ from the reference PNG.</summary>
    Differs,

    /// <summary>
    /// The importer refused the file with <see cref="ArgumentException"/> on its input parameter, its documented outcome for input
    /// that is not SVG it reads (such as a document type declaration). An <see cref="ArgumentException"/> from anywhere else is a <see cref="Crash"/>.
    /// </summary>
    Rejected,

    /// <summary>Any other exception: a bug.</summary>
    Crash,

    /// <summary>The import and render used more than <see cref="ResvgComparison.ProcessorTimeLimit"/>, or hung: a bug.</summary>
    Timeout,
}

/// <summary>The outcome of one test file.</summary>
/// <param name="File">The SVG's path relative to <c>corpus/resvg/tests/</c>, forward slashes.</param>
/// <param name="Kind">How it ended.</param>
/// <param name="DifferingPixels">The share of pixels that differ from the reference, 0 to 1; 1 when nothing was rendered.</param>
/// <param name="Detail">The exception or the size mismatch, if any.</param>
internal sealed record ResvgOutcome(string File, ResvgOutcomeKind Kind, double DifferingPixels, string? Detail)
{
    /// <summary>Gets whether the outcome is a bug in the importer or the renderer, not a gap in what they support.</summary>
    public bool IsFailure => Kind is ResvgOutcomeKind.Crash or ResvgOutcomeKind.Timeout;
}

/// <summary>
/// Imports each SVG of the resvg test suite (fetched by <c>tools/CorpusFetcher</c> into the gitignored <c>corpus/resvg/</c>, issue
/// #749) as a form XObject, draws it on a page the size of the suite's reference PNG, rasterizes the page at 96 DPI so one PNG pixel
/// is one device pixel, and compares the two.
/// </summary>
/// <remarks>
/// <para>
/// The files are untrusted input. Images the SVGs refer to are read only from inside <c>corpus/resvg/</c>; any other <c>href</c>
/// (a URL, an absolute path, a path that leaves the corpus) resolves to nothing. Fonts come only from <c>corpus/resvg/fonts/</c>,
/// never from the operating system, so the outcome is the same on every machine. Each file runs under a processor-time limit.
/// </para>
/// <para>
/// The reference PNGs are composited over white, as the page is. A pixel differs when one of its channels is more than
/// <see cref="ChannelTolerance"/> away from the reference; a file passes when at most <see cref="DifferingPixelLimit"/> of its pixels
/// differ. The tolerances absorb anti-aliasing and gradient dithering, not missing features: a missing shape on the suite's 300 by
/// 300 canvas is several percent of the pixels.
/// </para>
/// </remarks>
internal static class ResvgComparison
{
    /// <summary>The corpus id in <c>tools/CorpusFetcher/corpora.json</c>.</summary>
    public const string CorpusId = "resvg";

    /// <summary>How far one channel may be from the reference before the pixel counts as different.</summary>
    public const int ChannelTolerance = 48;

    /// <summary>The share of pixels that may differ in a passing file.</summary>
    public const double DifferingPixelLimit = 0.01;

    /// <summary>The largest resource file the resolver reads.</summary>
    private const long MaxResourceBytes = 16 << 20;

    /// <summary>How much processor time one file's import and render may use.</summary>
    public static readonly TimeSpan ProcessorTimeLimit = TimeSpan.FromSeconds(20);

    /// <summary>How long, on the wall clock, a file that has not finished is waited for before it counts as hung.</summary>
    public static readonly TimeSpan HangLimit = ProcessorTimeLimit * 10;

    private static readonly SemaphoreSlim Gate = new(Environment.ProcessorCount);

    /// <summary>Every test SVG that has a reference PNG beside it, relative to <c>corpus/resvg/tests/</c>, ordinal order; empty when the suite is not fetched.</summary>
    /// <param name="root">The suite's directory, <c>corpus/resvg</c>.</param>
    /// <returns>The relative paths.</returns>
    public static IReadOnlyList<string> Files(string root)
    {
        string tests = Path.Combine(root, "tests");
        if (!Directory.Exists(tests))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateFiles(tests, "*.svg", SearchOption.AllDirectories)
                .Where(static path => File.Exists(Path.ChangeExtension(path, ".png")))
                .Select(path => Path.GetRelativePath(tests, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Compares every file, at most one per processor at a time.</summary>
    /// <param name="root">The suite's directory, <c>corpus/resvg</c>.</param>
    /// <param name="files">Paths from <see cref="Files"/>.</param>
    /// <returns>The outcomes, in the order of <paramref name="files"/>.</returns>
    public static async Task<IReadOnlyList<ResvgOutcome>> RunAsync(string root, IReadOnlyList<string> files)
    {
        var fonts = new SystemFontResolver([Path.Combine(root, "fonts")]);
        return await Task.WhenAll(files.Select(file => RunGatedAsync(root, file, fonts))).ConfigureAwait(false);
    }

    private static async Task<ResvgOutcome> RunGatedAsync(string root, string file, IFontResolver fonts)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            TimeLimitedResult<ResvgOutcome> run = await TimeLimitedWalk.RunAsync(() => Compare(root, file, fonts), ProcessorTimeLimit, HangLimit).ConfigureAwait(false);
            return run.Verdict switch
            {
                TimeLimitedVerdict.Finished => run.Value!,
                TimeLimitedVerdict.OverBudget => new ResvgOutcome(file, ResvgOutcomeKind.Timeout, 1, string.Create(CultureInfo.InvariantCulture, $"Used {run.ProcessorTime.TotalSeconds:F1} s of processor time.")),
                _ => new ResvgOutcome(file, ResvgOutcomeKind.Timeout, 1, $"Did not finish within {HangLimit.TotalSeconds} s on the wall clock."),
            };
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Imports, renders and compares one file.</summary>
    /// <param name="root">The suite's directory.</param>
    /// <param name="file">A path from <see cref="Files"/>.</param>
    /// <param name="fonts">The resolver over the suite's fonts.</param>
    /// <returns>The outcome.</returns>
    public static ResvgOutcome Compare(string root, string file, IFontResolver fonts)
    {
        string svgPath = Path.Combine(root, "tests", file);
        ImageResult reference;
        using (FileStream png = File.OpenRead(Path.ChangeExtension(svgPath, ".png")))
        {
            reference = PngSnapshots.Decode(png);
        }

        try
        {
            byte[] svg = File.ReadAllBytes(svgPath);
            using Bitmap bitmap = Render(svg, reference.Width, reference.Height, ResolverFor(root, Path.GetDirectoryName(svgPath)!), fonts);
            if (bitmap.Width != reference.Width || bitmap.Height != reference.Height)
            {
                return new ResvgOutcome(file, ResvgOutcomeKind.Differs, 1, $"Rendered {bitmap.Width} x {bitmap.Height}; the reference is {reference.Width} x {reference.Height}.");
            }

            double differing = DifferingShare(bitmap, reference);
            return new ResvgOutcome(file, differing <= DifferingPixelLimit ? ResvgOutcomeKind.Pass : ResvgOutcomeKind.Differs, differing, null);
        }
        catch (ArgumentException exception) when (exception.ParamName is "bytes" or "svg")
        {
            return new ResvgOutcome(file, ResvgOutcomeKind.Rejected, 1, exception.Message);
        }
#pragma warning disable CA1031 // Any other exception is the finding this run exists to report.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return new ResvgOutcome(file, ResvgOutcomeKind.Crash, 1, exception.ToString());
        }
    }

    /// <summary>
    /// Imports <paramref name="svg"/> sized to <paramref name="width"/> by <paramref name="height"/> pixels (0.75 point each), draws it
    /// on a page of that size, saves, reopens and rasterizes the page at 96 DPI.
    /// </summary>
    private static Bitmap Render(byte[] svg, int width, int height, Func<string, ReadOnlyMemory<byte>?> resources, IFontResolver fonts)
    {
        using var saved = new MemoryStream();
        using (PdfDocument document = PdfDocument.Create(new PdfOptions().UseSystemFontResolver(fonts)))
        {
            SvgImportOptions options = new SvgImportOptions()
                .WithSize(width * 0.75, height * 0.75)
                .WithDefaultFont(new FontQuery("Noto Sans"))
                .WithResourceResolver(resources);
            PdfFormXObject form = document.CreateFormXObjectFromSvg(svg, options);
            PdfPage page = document.Pages.Add(form.BoundingBox!.Value);
            using (PdfCanvas canvas = page.CreateCanvas())
            {
                canvas.DrawForm(form);
            }

            // A new document starts with one empty page; the form's page is the only one saved.
            document.Pages.RemoveAt(0);
            document.Save(saved);
        }

        using PdfDocument reopened = PdfDocument.Open(saved.ToArray());
        using var rasterizer = new SoftwareRasterizer();
        return rasterizer.Render(reopened.Pages[0], new RenderOptions().WithDpi(96));
    }

    /// <summary>
    /// A resolver for <c>href</c> values relative to the SVG's directory that reads only regular files inside <paramref name="root"/>,
    /// at most <see cref="MaxResourceBytes"/> long. URLs, absolute paths and paths that leave the corpus resolve to nothing.
    /// </summary>
    private static Func<string, ReadOnlyMemory<byte>?> ResolverFor(string root, string directory)
    {
        string fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        return href =>
        {
            if (href.Length == 0 || href.Contains(':', StringComparison.Ordinal) || Path.IsPathRooted(href))
            {
                return null;
            }

            int fragment = href.IndexOf('#', StringComparison.Ordinal);
            string relative = fragment >= 0 ? href[..fragment] : href;
            string path = Path.GetFullPath(Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(fullRoot, StringComparison.Ordinal) || !File.Exists(path))
            {
                return null;
            }

            var info = new FileInfo(path);
            if (info.LinkTarget is not null || info.Length > MaxResourceBytes)
            {
                return null;
            }

            return File.ReadAllBytes(path);
        };
    }

    /// <summary>The share of pixels with a channel more than <see cref="ChannelTolerance"/> from the reference composited over white.</summary>
    private static double DifferingShare(Bitmap bitmap, ImageResult reference)
    {
        int differing = 0;
        byte[] expected = reference.Data;
        for (int y = 0; y < bitmap.Height; y++)
        {
            ReadOnlySpan<byte> row = bitmap.GetRow(y);
            for (int x = 0; x < bitmap.Width; x++)
            {
                int i = ((y * reference.Width) + x) * 4;
                int alpha = expected[i + 3];
                int r = OverWhite(expected[i], alpha);
                int g = OverWhite(expected[i + 1], alpha);
                int b = OverWhite(expected[i + 2], alpha);

                // The bitmap is premultiplied BGRA on an opaque white page.
                int j = x * 4;
                if (Math.Abs(row[j + 2] - r) > ChannelTolerance || Math.Abs(row[j + 1] - g) > ChannelTolerance || Math.Abs(row[j] - b) > ChannelTolerance)
                {
                    differing++;
                }
            }
        }

        return (double)differing / (bitmap.Width * bitmap.Height);
    }

    private static int OverWhite(int channel, int alpha) => ((channel * alpha) + (255 * (255 - alpha)) + 127) / 255;
}
