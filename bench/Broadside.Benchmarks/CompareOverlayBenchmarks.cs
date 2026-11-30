using BenchmarkDotNet.Attributes;
using Broadside.Rendering;
using Broadside.Viewer;

namespace Broadside.Benchmarks;

/// <summary>
/// The compare view's overlay composer (issue #680): <see cref="CompareOverlay.Compose"/> blending an original and a revised tile of
/// 512 × 512 pixels into one, the per-tile step of overlay mode. It must read <c>-</c> in <c>Allocated</c>;
/// <c>Broadside.Viewer.Tests.CompareOverlayAllocationTests</c> fails the build if it regresses.
/// </summary>
[MemoryDiagnoser]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "BenchmarkDotNet releases them in [GlobalCleanup].")]
public class CompareOverlayBenchmarks
{
    private const int Size = 512;

    private Bitmap? _original;
    private Bitmap? _revised;
    private Bitmap? _result;

    [GlobalSetup]
    public void Setup()
    {
        _original = new Bitmap(Size, Size);
        _revised = new Bitmap(Size, Size);
        _result = new Bitmap(Size, Size);

        // Paper with ink stripes that half overlap: every branch-free path of the blend sees ink, paper and both.
        for (int y = 0; y < Size; y++)
        {
            Span<byte> a = _original.GetRow(y), b = _revised.GetRow(y);
            for (int x = 0; x < Size; x++)
            {
                byte old = (byte)((x / 8) % 2 == 0 ? 0 : 255), @new = (byte)(((x + 4) / 8) % 2 == 0 ? 0 : 255);
                a[(x * 4)..((x * 4) + 3)].Fill(old);
                b[(x * 4)..((x * 4) + 3)].Fill(@new);
                a[(x * 4) + 3] = 255;
                b[(x * 4) + 3] = 255;
            }
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _original?.Dispose();
        _revised?.Dispose();
        _result?.Dispose();
    }

    [Benchmark]
    public int ComposeTile()
    {
        CompareOverlay.Compose(_original!, _revised!, _result!, 0.75);
        return _result!.Pixels[(Size / 2 * _result.Stride) + 2];
    }
}
