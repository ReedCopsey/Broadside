using System.Security.Cryptography;
using System.Text;
using Broadside.Security;

/// <summary>
/// A stand-in for the MIP SDK, for <c>encrypted-custom-handler.pdf</c> (tests/Corpus): its license is plain text
/// (<c>BroadsideTestLicense;rights=VIEW,PRINT,EXTRACT</c>) and its keys are the fixed ones the corpus generator used. A real license
/// is a signed, encrypted document only the rights-management service can open.
/// </summary>
internal sealed class FakeIrmLicenseDecryptor : IIrmLicenseDecryptor
{
    /// <inheritdoc/>
    public IrmLicense Decrypt(ReadOnlySpan<byte> publishingLicense)
    {
        string text = Encoding.ASCII.GetString(publishingLicense);
        const string prefix = "BroadsideTestLicense;rights=";
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new PdfPasswordException("This license was not issued to the signed-in user.");
        }

        return new IrmLicense(Key("file-key"), text[prefix.Length..].Split(','))
        {
            CryptFilterKeys = new Dictionary<string, ReadOnlyMemory<byte>> { ["AttachmentCF"] = Key("attachment-key") },
        };
    }

    private static byte[] Key(string label) => SHA256.HashData(Encoding.ASCII.GetBytes($"broadside-corpus:encrypted-custom-handler:{label}:0"));
}
