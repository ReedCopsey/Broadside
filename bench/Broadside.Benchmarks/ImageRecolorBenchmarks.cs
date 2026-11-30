using BenchmarkDotNet.Attributes;
using Broadside.Graphics;
using Broadside.Images;
using Broadside.Recoloring;

namespace Broadside.Benchmarks;

/// <summary>
/// Converting an image's samples for <see cref="PdfDocument.ConvertColors(DeviceColorModel, PdfColorConversionOptions)"/> (issue
/// #670, ISO 32000-2 §8.9.5): a 512 x 512 DeviceRGB image to gray (through RGB and the luma) and to CMYK, at 8 bits per component
/// (the converter's 8-bit path) and 16 (unpacked, mapped through Decode and converted as numbers). The recolorer keeps its row
/// buffers, so <c>Allocated</c> must read <c>-</c>; <c>Broadside.Tests.Colors.ImageRecolorAllocationTests</c> fails the build if it
/// does not.
/// </summary>
[MemoryDiagnoser]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "BenchmarkDotNet releases them in [GlobalCleanup].")]
public class ImageRecolorBenchmarks
{
    private const int Size = 512;

    private PdfDocument? _document;
    private DecodedImage? _decoded;
    private ImageDecodeMap? _map;
    private PdfColorConverter? _converter;
    private ColorTarget? _target;
    private ImageRecolorer? _recolorer;
    private byte[] _output = [];

    /// <summary>The target model.</summary>
    [Params(DeviceColorModel.Gray, DeviceColorModel.Cmyk)]
    public DeviceColorModel Target { get; set; }

    /// <summary>The image's bits per component.</summary>
    [Params(8, 16)]
    public int Bits { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _document = PdfDocument.Create();
        int bytes = Bits / 8;
        byte[] samples = new byte[Size * Size * 3 * bytes];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (byte)((i * 31) ^ (i >> 9));
        }

        PdfImage image = _document.CreateImage(samples, new PdfImageLayout(Size, Size, PdfDeviceRgbColorSpace.Instance, Bits), PdfImageCompression.Flate);
        _decoded = image.Decode()!;
        _map = image.CreateDecodeMap(_decoded);
        _target = new ColorTarget(_document, Target, new PdfColorConversionOptions());
        _converter = _target.GetConverter(PdfDeviceRgbColorSpace.Instance, PdfDefaultColorSpaces.None, null);
        _recolorer = new ImageRecolorer();
        _output = new byte[Size * Size * _target.Components];
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _recolorer?.Dispose();
        _decoded?.Dispose();
        _document?.Dispose();
    }

    [Benchmark]
    public byte Recolor()
    {
        _recolorer!.Recolor(_decoded!, _map!, defaultDecode: true, _converter!, _target!, _output);
        return _output[^1];
    }
}
