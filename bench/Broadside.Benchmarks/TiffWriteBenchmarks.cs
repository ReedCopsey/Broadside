using BenchmarkDotNet.Attributes;
using Broadside.Rendering;

namespace Broadside.Benchmarks;

/// <summary>
/// One rendered-size page (1700 x 2200, letter at 200 dpi, text-like strokes on white) added to a <see cref="TiffWriter"/>: LZW RGB,
/// thresholded Group 4, and Floyd-Steinberg Group 4, so the row conversions, the binarizers, the TIFF LZW coder and the Group 4
/// encoder are timed together (TIFF 6.0 §13; ITU-T T.6). The writer and its pooled buffers are reused, and the stream discards
/// what is written, so a page allocates nothing; <c>Broadside.Rendering.Tests.RasterExportAllocationTests</c> fails the build if a
/// row does.
/// </summary>
[MemoryDiagnoser]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "BenchmarkDotNet releases them in [GlobalCleanup].")]
public class TiffWriteBenchmarks
{
    private const int Width = 1700;
    private const int Height = 2200;

    private Bitmap? _bitmap;
    private TiffWriter? _writer;

    /// <summary>The page format: <c>lzw-rgb</c>, <c>g4-threshold</c> or <c>g4-dither</c>.</summary>
    [Params("lzw-rgb", "g4-threshold", "g4-dither")]
    public string Format { get; set; } = "lzw-rgb";

    [GlobalSetup]
    public void Setup()
    {
        _bitmap = new Bitmap(Width, Height);
        Span<byte> pixels = _bitmap.Pixels;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = (y * Width * 4) + (x * 4);
                bool ink = (y / 24) % 2 == 0 && ((x * 7) + (y * 3)) % 23 < 5;
                byte value = ink ? (byte)(30 + (x % 60)) : (byte)255;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
                pixels[i + 3] = 255;
            }
        }

        TiffOptions options = Format switch
        {
            "g4-threshold" => new TiffOptions().WithCompression(TiffCompression.CcittGroup4).WithColor(TiffColor.Bitonal),
            "g4-dither" => new TiffOptions().WithCompression(TiffCompression.CcittGroup4).WithColor(TiffColor.Bitonal).WithBinarization(Binarization.FloydSteinberg),
            _ => new TiffOptions(),
        };
        _writer = new TiffWriter(new DiscardStream(), options);
        AddPage();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _writer?.Dispose();
        _bitmap?.Dispose();
    }

    [Benchmark]
    public int AddPage()
    {
        _writer!.AddPage(_bitmap!);
        return _writer.PageCount;
    }

    /// <summary>A seekable stream that keeps nothing and never grows, so offsets stay small however many pages are added.</summary>
    private sealed class DiscardStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => 8;

        public override long Position { get; set; }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => Position = offset;

        public override void SetLength(long value)
        {
        }
    }
}
