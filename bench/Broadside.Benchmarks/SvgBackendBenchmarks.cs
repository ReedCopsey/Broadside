using BenchmarkDotNet.Attributes;
using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Benchmarks;

/// <summary>
/// Writes a page's cached display list as SVG through <see cref="SvgBackend"/> (#657) into a writer that only counts characters: a dense
/// synthetic map page (256 KB of filled and stroked paths), a text page and the stroke corpus page. Numbers are formatted into the
/// backend's rented buffer, so a fill or stroke allocates nothing; what <c>Allocated</c> shows is the backend's own setup (its writer
/// buffer, id tables) and one entry per distinct clip and glyph outline.
/// </summary>
[MemoryDiagnoser]
public class SvgBackendBenchmarks
{
    private PdfDocument? _document;
    private PdfPage? _page;
    private DisplayList? _list;

    /// <summary>The page: a synthetic 256 KB path-heavy content stream, or a corpus file.</summary>
    [Params("path-heavy-256kb", "text-standard14.pdf", "paths-strokes.pdf")]
    public string Page { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _document = Page == "path-heavy-256kb"
            ? PdfDocument.Open(ContentSamples.OnePage(ContentSamples.PathHeavy(256 * 1024)))
            : PdfDocument.Open(Path.Combine(CorpusLocator.CorpusDirectory, Page));
        _page = _document.Pages[0];
        _list = _page.CreateDisplayList();
    }

    [GlobalCleanup]
    public void Cleanup() => _document?.Dispose();

    /// <summary>Replays the list into a new backend and returns the number of characters written.</summary>
    [Benchmark]
    public long Write()
    {
        var output = new CountingWriter();
        using (var backend = new SvgBackend(output, _document!, _page!.CropBox))
        {
            _list!.Replay(backend);
            backend.Complete();
        }

        return output.Count;
    }

    /// <summary>Counts what is written and keeps nothing.</summary>
    private sealed class CountingWriter : TextWriter
    {
        public long Count { get; private set; }

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void Write(char value) => Count++;

        public override void Write(ReadOnlySpan<char> buffer) => Count += buffer.Length;
    }
}
