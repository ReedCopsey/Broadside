using BenchmarkDotNet.Attributes;
using Broadside.TestSupport;

namespace Broadside.Benchmarks;

/// <summary>
/// Opens a merge of copies of <c>duplicate-font-subsets.pdf</c>, whose pages each carry their own subset of one TrueType program,
/// and saves it in full with and without <see cref="PdfSaveOptions.MergeFontSubsets"/> (issue #731; ISO 32000-2 §9.9.2). Merging
/// decodes each candidate font's program, ToUnicode CMap and CIDToGIDMap once, compares the glyphs of the CIDs the fonts share and
/// writes one program per set. Saving builds output by design, so <c>Allocated</c> is a baseline to watch, not a zero to assert; the
/// difference between the two methods is the merge pass.
/// </summary>
[MemoryDiagnoser]
public class FontSubsetMergeBenchmarks
{
    private byte[] _bytes = [];

    /// <summary>How many copies of the corpus file the merged file holds (three subsets each).</summary>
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
                sources.Add(PdfDocument.Open(Path.Combine(CorpusLocator.CorpusDirectory, "duplicate-font-subsets.pdf")));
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
