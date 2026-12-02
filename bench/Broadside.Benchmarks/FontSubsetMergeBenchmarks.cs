using BenchmarkDotNet.Attributes;
using Broadside.TestSupport;

namespace Broadside.Benchmarks;

/// <summary>
/// Opens a merge of copies of <c>duplicate-font-subsets.pdf</c> (pages that each carry their own Type 0 subset of one TrueType
/// program) or <c>duplicate-simple-font-subsets.pdf</c> (simple TrueType, Type1C and Type 1 subsets), and saves it in full with and
/// without <see cref="PdfSaveOptions.MergeFontSubsets"/> (issue #731; ISO 32000-2 §9.9.2). Merging decodes each candidate font's
/// program and CMaps once (a simple font's codes through its font view), compares the glyphs of the CIDs or codes the fonts share
/// and writes one program per set. Saving builds output by design, so <c>Allocated</c> is a baseline to watch, not a zero to assert; the
/// difference between the two methods is the merge pass.
/// </summary>
[MemoryDiagnoser]
public class FontSubsetMergeBenchmarks
{
    private byte[] _bytes = [];

    /// <summary>The corpus file copied.</summary>
    [Params("duplicate-font-subsets.pdf", "duplicate-simple-font-subsets.pdf")]
    public string File { get; set; } = "duplicate-font-subsets.pdf";

    /// <summary>How many copies of the corpus file the merged file holds.</summary>
    [Params(2, 16)]
    public int Copies { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var sources = new List<PdfDocument>();
        try
        {
            for (int copy = 0; copy < Copies; copy++)
            {
                sources.Add(PdfDocument.Open(Path.Combine(CorpusLocator.CorpusDirectory, File)));
            }

            using PdfDocument merged = PdfDocument.Merge(sources);
            using var output = new MemoryStream();
            merged.Save(output, new PdfSaveOptions());
            _bytes = output.ToArray();
        }
        finally
        {
            foreach (PdfDocument source in sources)
            {
                source.Dispose();
            }
        }
    }

    /// <summary>The full save without merging, for comparison.</summary>
    [Benchmark(Baseline = true)]
    public void OpenAndSave()
    {
        using PdfDocument document = PdfDocument.Open(_bytes);
        document.Save(Stream.Null, new PdfSaveOptions());
    }

    /// <summary>The full save with font subsets merged.</summary>
    [Benchmark]
    public void OpenAndSaveMerged()
    {
        using PdfDocument document = PdfDocument.Open(_bytes);
        document.Save(Stream.Null, new PdfSaveOptions().WithMergeFontSubsets(true));
    }
}
