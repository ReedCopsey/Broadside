using System.Buffers;
using Broadside.Graphics;
using Broadside.Images;

namespace Broadside.Recoloring;

/// <summary>
/// Converts the decoded samples of an image to 8-bit samples of the target device space, row by row. The row buffers are kept
/// between images, so a warm recolorer allocates nothing per pixel, row or image.
/// </summary>
/// <remarks>
/// ISO 32000-2 §8.9.3 (sample layout), §8.9.5.2 (the Decode mapping) and §8.6.6.3 (an Indexed sample is an index). Rows of 8-bit
/// samples with the default Decode convert through the converter's 8-bit path, as rendering converts them; other depths and Decode
/// arrays are mapped to component values first and converted as numbers.
/// </remarks>
internal sealed class ImageRecolorer : IDisposable
{
    private ushort[] _raw = [];
    private float[] _values = [];
    private float[] _converted = [];
    private byte[] _rgb = [];

    /// <summary>Converts every row of <paramref name="decoded"/> into <paramref name="output"/>.</summary>
    /// <param name="decoded">The samples.</param>
    /// <param name="map">The image's Decode mapping for them (<see cref="PdfImage.CreateDecodeMap"/>).</param>
    /// <param name="defaultDecode">Whether the mapping is the space's default one, so 8-bit samples go through the 8-bit path.</param>
    /// <param name="converter">The converter of the samples' space, whose <see cref="PdfColorConverter.InputCount"/> is the samples' component count.</param>
    /// <param name="target">The target.</param>
    /// <param name="output">Width × height × <see cref="ColorTarget.Components"/> bytes.</param>
    public void Recolor(DecodedImage decoded, ImageDecodeMap map, bool defaultDecode, PdfColorConverter converter, ColorTarget target, Span<byte> output)
    {
        ImageGeometry geometry = decoded.Geometry;
        int width = geometry.Width;
        int components = geometry.Components;
        int count = width * components;
        int outputs = target.Components;
        int rowOutput = width * outputs;
        bool bytes = defaultDecode && decoded.StorageBits == 8 && !decoded.SamplesInverted;
        if (bytes)
        {
            Ensure(ref _rgb, width * 3);
        }
        else
        {
            Ensure(ref _raw, count);
            Ensure(ref _values, count);
            Ensure(ref _converted, width * Math.Max(target.ConverterComponents, converter.OutputCount));
        }

        for (int y = 0; y < geometry.Height; y++)
        {
            ReadOnlySpan<byte> row = decoded.GetRow(y);
            Span<byte> destination = output.Slice(y * rowOutput, rowOutput);
            if (bytes)
            {
                target.Convert(converter, row[..count], destination, width, _rgb);
                continue;
            }

            Span<ushort> raw = _raw.AsSpan(0, count);
            ImageRows.Unpack(row, decoded.StorageBits, count, raw);
            Span<float> values = _values.AsSpan(0, count);
            map.Map(raw, values);
            Span<float> converted = _converted;
            target.Convert(converter, values, converted, width);
            for (int i = 0; i < rowOutput; i++)
            {
                destination[i] = (byte)Math.Clamp((int)MathF.Round(converted[i] * 255f), 0, 255);
            }
        }
    }

    /// <summary>Gives back the row buffers.</summary>
    public void Dispose()
    {
        Return(ref _raw);
        Return(ref _values);
        Return(ref _converted);
        Return(ref _rgb);
    }

    private static void Ensure<T>(ref T[] buffer, int length)
    {
        if (buffer.Length >= length)
        {
            return;
        }

        if (buffer.Length > 0)
        {
            ArrayPool<T>.Shared.Return(buffer);
        }

        buffer = ArrayPool<T>.Shared.Rent(Math.Max(length, 1));
    }

    private static void Return<T>(ref T[] buffer)
    {
        if (buffer.Length > 0)
        {
            ArrayPool<T>.Shared.Return(buffer);
        }

        buffer = [];
    }
}
