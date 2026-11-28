using System.Text;
using Broadside.GoldenImages;
using Microsoft.Playwright;

namespace Broadside.Rendering.Tests;

/// <summary>
/// Every golden-image corpus page written as SVG by <see cref="SvgBackend"/>, rasterized by headless Chromium (Playwright) at
/// 72 DPI and compared with the software rasterizer's golden image under the <c>svg</c> rows of <see cref="GoldenThresholds"/> (#657).
/// </summary>
/// <remarks>
/// Without Playwright's Chromium (<c>pwsh bin/&lt;config&gt;/net10.0/playwright.ps1 install chromium</c>) the tests skip, unless
/// <c>BROADSIDE_BROWSERS_REQUIRED</c> lists <c>chromium</c> (CI), which makes that a failure.
/// </remarks>
[Collection(SvgBrowserCollection.Name)]
public sealed class SvgRenderDiffTests(SvgBrowser browser)
{
    [Theory]
    [MemberData(nameof(GoldenCorpus.Pages), MemberType = typeof(GoldenCorpus))]
    public async Task Page_matches_the_golden_image(string fileName, int page)
    {
        IBrowser chromium = await browser.GetAsync();
        using PdfDocument document = GoldenCorpus.Open(fileName);
        PdfPage pdfPage = document.Pages[page];
        PixelSize size = GoldenCorpus.CreateRenderOptions().GetPixelSize(pdfPage);
        using var svg = new MemoryStream();
        pdfPage.SaveSvg(svg);

        string path = Path.Combine(Path.GetTempPath(), $"broadside-svg-{Guid.NewGuid():N}.svg");
        await File.WriteAllBytesAsync(path, svg.ToArray(), TestContext.Current.CancellationToken);
        try
        {
            await using IBrowserContext context = await chromium.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = size.Width, Height = size.Height },
                DeviceScaleFactor = 1,
            });
            IPage tab = await context.NewPageAsync();
            await tab.GotoAsync(new Uri(path).AbsoluteUri);
            byte[] png = await tab.ScreenshotAsync(new PageScreenshotOptions
            {
                Type = ScreenshotType.Png,
                Clip = new Clip { X = 0, Y = 0, Width = size.Width, Height = size.Height },
            });
            using var stream = new MemoryStream(png);
            GoldenCorpus.AssertMatchesReference("svg", fileName, page, GoldenImage.FromPng(stream));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

/// <summary>The headless Chromium the SVG comparisons share, launched on first use.</summary>
public sealed class SvgBrowser : IAsyncDisposable
{
    private readonly SemaphoreSlim _launching = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string? _missing;

    /// <summary>Gets the browser, skipping the test when Chromium is not installed and not required.</summary>
    public async Task<IBrowser> GetAsync()
    {
        await _launching.WaitAsync();
        try
        {
            if (_browser is null && _missing is null)
            {
                try
                {
                    _playwright = await Playwright.CreateAsync();
                    _browser = await _playwright.Chromium.LaunchAsync();
                }
                catch (PlaywrightException exception) when (exception.Message.Contains("Executable doesn't exist", StringComparison.Ordinal))
                {
                    _missing = "Playwright's Chromium is not installed (pwsh bin/<config>/net10.0/playwright.ps1 install chromium).";
                }
            }
        }
        finally
        {
            _launching.Release();
        }

        if (_missing is not null)
        {
            string required = Environment.GetEnvironmentVariable("BROADSIDE_BROWSERS_REQUIRED") ?? "";
            Assert.SkipUnless(required.Split(',', StringSplitOptions.TrimEntries).Contains("chromium", StringComparer.Ordinal), _missing);
            Assert.Fail(_missing);
        }

        return _browser!;
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
        _launching.Dispose();
    }
}

/// <summary>Shares one <see cref="SvgBrowser"/> between the SVG browser tests.</summary>
[CollectionDefinition(Name)]
public sealed class SvgBrowserCollection : ICollectionFixture<SvgBrowser>
{
    public const string Name = "SVG browser";
}
