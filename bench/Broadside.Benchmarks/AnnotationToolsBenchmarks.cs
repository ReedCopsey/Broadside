using BenchmarkDotNet.Attributes;
using Broadside.Viewer;

namespace Broadside.Benchmarks;

/// <summary>
/// Pointer moves of the ink tool (issue #637): a pen stroke of 256 moves on a page, each appending a point to the pooled stroke buffer
/// and raising the preview a shell draws. A shell runs this on every input event, so it must read <c>-</c> in <c>Allocated</c>;
/// <c>Broadside.Viewer.Tests.AnnotationToolsTests</c> fails the build if it regresses.
/// </summary>
[MemoryDiagnoser]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "BenchmarkDotNet releases them in [GlobalCleanup].")]
public class AnnotationToolsBenchmarks
{
    private const int Moves = 256;
    private DocumentSession? _session;
    private AnnotationTools? _tools;
    private double _drawn;

    [GlobalSetup]
    public void Setup()
    {
        using var document = PdfDocument.Create();
        using var stream = new MemoryStream();
        document.Save(stream);
        _session = DocumentSession.Open(stream.ToArray());
        var layer = new AnnotationLayer(_session);
        layer.ReadPageAsync(0).AsTask().GetAwaiter().GetResult();
        _tools = new AnnotationTools(layer, new TextSelection(_session)) { Active = AnnotationToolKind.Ink };
        _tools.PreviewChanged += (_, e) => _drawn += e.Preview is { } preview ? preview.Points.Length : 0;

        // One stroke first, so the stroke buffer has grown to its working size.
        Ink();
    }

    [GlobalCleanup]
    public void Cleanup() => _session?.Dispose();

    [Benchmark(OperationsPerInvoke = Moves)]
    public double Ink()
    {
        AnnotationTools tools = _tools!;
        tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Pen);
        for (int i = 0; i < Moves; i++)
        {
            tools.PointerMove(new PagePoint(0, 100 + (i % 64), 100 + (i / 64)));
        }

        tools.PointerCancel();
        return _drawn;
    }
}
