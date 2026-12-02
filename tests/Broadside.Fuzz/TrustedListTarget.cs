using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using Broadside.Signatures;

namespace Broadside.Fuzz;

/// <summary>
/// The <c>tsl-parse</c> target (issue #677): the input is loaded as XML (no DTD, no external entities), checked for an enveloped XML
/// signature by a fixed certificate that never signed it, and read as an ETSI TS 119 612 trusted list whatever the check said. Malformed
/// XML or a document that is not a trusted list throws <see cref="InvalidDataException"/>, a signature that does not verify
/// <see cref="CryptographicException"/>: both are documented outcomes, anything else is a finding. Every service read answers
/// <see cref="PdfTrustService.StatusAt"/>, and the list survives a snapshot round trip.
/// </summary>
/// <remarks>ETSI TS 119 612; RFC 3275. ISO 32000-2 §12.8.3.4.</remarks>
internal static class TrustedListTarget
{
    private static readonly Lazy<X509Certificate2> Signer = new(static () =>
    {
        using var key = RSA.Create(2048);
        return new CertificateRequest("CN=Broadside fuzz list signer", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero));
    });

    private static readonly byte[] PinnedDigest = SHA256.HashData("Broadside fuzz pinned list signer"u8);

    public static void Target(ReadOnlySpan<byte> data)
    {
        XmlDocument xml;
        try
        {
            xml = TrustedListDocument.LoadXml(new MemoryStream(data.ToArray()));
        }
        catch (InvalidDataException)
        {
            return;
        }

        try
        {
            // A pinned digest too, so certificates the input offers in KeyInfo are hashed and compared (issue #677).
            TrustedListSignature.Verify(xml, new TrustedListSigners([Signer.Value], [PinnedDigest]));
        }
        catch (CryptographicException)
        {
            // Expected: the fixed certificate signed nothing. The checks before the key is tried are what is exercised.
        }

        TrustedListDocument list;
        try
        {
            list = TrustedListDocument.Read(xml);
        }
        catch (InvalidDataException)
        {
            return;
        }

        var trusted = new PdfTrustedList(list.TerritoryCode, list.IssuedAt, list.NextUpdate, list.Services, list.Problems);
        foreach (PdfTrustService service in trusted.Services)
        {
            _ = service.StatusAt(list.IssuedAt);
            _ = service.IsGrantedAt(DateTimeOffset.UnixEpoch);
        }

        using var cache = new MemoryStream();
        trusted.Save(cache);
        cache.Position = 0;
        PdfTrustedList reopened = PdfTrustedList.OpenSnapshot(cache);
        if (reopened.Services.Count != trusted.Services.Count || reopened.Problems.Count != trusted.Problems.Count)
        {
            throw new InvalidOperationException("The trusted list snapshot did not round-trip.");
        }
    }
}
