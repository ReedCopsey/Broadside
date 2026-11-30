using Broadside.Graphics;

namespace Broadside.Fuzz;

/// <summary>
/// The <c>color-convert</c> target (issue #670): opens the input as a whole file, converts its colors to the target the input's
/// last byte chooses (gray, RGB or CMYK; spot colors converted when that byte is odd), saves it and reopens it. Invariants:
/// converting throws only <see cref="InvalidOperationException"/>, for an encrypted file opened without owner access; the saved
/// file opens with the same page count and converts again without throwing. (Converting twice need not be a no-op on damaged input:
/// content the reader repaired, such as an operator inside an inline image's dictionary, reads differently once it is written again.)
/// </summary>
/// <remarks>ISO 32000-2 §8.6.8, §8.6.5.6, §8.6.6, §8.7.3, §8.7.4, §8.9.5, §11.6.5 and §11.6.6.</remarks>
internal static class ColorConvertTarget
{
    private static readonly PdfEngine Engine = new(new PdfOptions().UseSystemFontResolver(null));

    public static void Target(ReadOnlySpan<byte> data)
    {
        using PdfDocument? document = FuzzTargets.OpenOrNull(data, Engine);
        if (document is null)
        {
            return;
        }

        byte choice = data.IsEmpty ? (byte)0 : data[^1];
        var target = (DeviceColorModel)(choice % 3);
        PdfColorConversionOptions options = new PdfColorConversionOptions().WithConvertSpotColors((choice & 1) != 0);
        int pages = document.Pages.Count;
        if (document.Security is { Access: PdfAccessLevel.User })
        {
            try
            {
                _ = document.ConvertColors(target, options);
            }
            catch (InvalidOperationException)
            {
                return;
            }

            throw new InvalidOperationException("A document opened with the user password had its colors converted.");
        }

        _ = document.ConvertColors(target, options);
        if (document.IsEncrypted)
        {
            return;
        }

        using var output = new MemoryStream();
        document.Save(output);
        using PdfDocument saved = Engine.Open(output.ToArray());
        if (saved.Pages.Count != pages)
        {
            throw new InvalidOperationException($"The saved file has {saved.Pages.Count} pages; the input had {pages}.");
        }

        _ = saved.ConvertColors(target, options);
    }
}
