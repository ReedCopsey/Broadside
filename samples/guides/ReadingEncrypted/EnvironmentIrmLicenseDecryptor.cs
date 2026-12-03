using Broadside.Security;

/// <summary>
/// For checking the handler against a real protected file: returns the content key and rights given in <c>BROADSIDE_IRM_CONTENT_KEY</c>
/// (hexadecimal) and <c>BROADSIDE_IRM_RIGHTS</c> (comma-separated, <c>VIEW</c> by default), obtained from the MIP SDK outside the sample.
/// Without a key it denies access, so the sample still reports how large the license it found is.
/// </summary>
internal sealed class EnvironmentIrmLicenseDecryptor : IIrmLicenseDecryptor
{
    /// <inheritdoc/>
    public IrmLicense Decrypt(ReadOnlySpan<byte> publishingLicense)
    {
        Console.WriteLine($"Publishing license: {publishingLicense.Length} bytes");
        string? key = Environment.GetEnvironmentVariable("BROADSIDE_IRM_CONTENT_KEY");
        if (string.IsNullOrEmpty(key))
        {
            throw new PdfPasswordException("BROADSIDE_IRM_CONTENT_KEY is not set, so the license cannot be used.");
        }

        string rights = Environment.GetEnvironmentVariable("BROADSIDE_IRM_RIGHTS") is { Length: > 0 } given ? given : IrmRights.View;
        return new IrmLicense(Convert.FromHexString(key), rights.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }
}
