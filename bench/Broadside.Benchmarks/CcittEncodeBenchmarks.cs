using System.Buffers;
using BenchmarkDotNet.Attributes;
using Broadside.Filters;
using Broadside.TestSupport;

namespace Broadside.Benchmarks;

/// <summary>
/// Group 4 CCITTFaxDecode encoding of a synthesized 1728 x 2200 page (A4 at 200 dpi) into a reused buffer (ISO 32000-2 §7.4.6;
/// ITU-T T.6 §2.2). A codec hot path: <c>Allocated</c> must read <c>-</c>; <c>Broadside.Tests.Filters.CcittAllocationTests</c>
/// fails the build if it does not.
/// </summary>
[MemoryDiagnoser]
public class CcittEncodeBenchmarks
{
    private const int Columns = 1728;
    private const int Rows = 2200;

    private readonly CcittFaxEncoder _encoder = new(Columns);
    private readonly StreamEncoderContext _context = new();
    private readonly ArrayBufferWriter<byte> _output = new(64 * 1024);
    private byte[] _page = [];

    [GlobalSetup]
    public void Setup()
    {
        _page = CcittEncoder.Pack(CcittEncoder.SampleBitmap(Columns, Rows));
        if (Encode() == 0)
        {
            throw new InvalidOperationException("The page encoded to nothing.");
        }
    }

    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        _encoder.Encode(_page, _output, _context);
        return _output.WrittenCount;
    }
}
