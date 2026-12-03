using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Broadside.Signatures;

#region aws-kms-signer
/// <summary>
/// Signs with an asymmetric AWS KMS key (key usage SIGN_VERIFY): the private key never leaves KMS. The digest is sent with
/// <c>MessageType.DIGEST</c>, so KMS does not hash it again. RSA keys sign RSASSA-PKCS1-v1_5 or RSASSA-PSS, ECC_NIST keys ECDSA (a DER
/// value). KMS holds no certificate: the certificate is the one a certification authority issued for the key's public key.
/// </summary>
internal sealed class AwsKmsSigner(
    IAmazonKeyManagementService kms,
    string keyId,
    X509Certificate2 certificate,
    IReadOnlyList<X509Certificate2> chain,
    RSASignaturePadding? rsaSignaturePadding = null) : IPdfSigner
{
    public X509Certificate2 Certificate => certificate;

    public IReadOnlyList<X509Certificate2> CertificateChain => chain;

    public RSASignaturePadding RsaSignaturePadding { get; } = rsaSignaturePadding ?? RSASignaturePadding.Pkcs1;

    // The AWS SDK is asynchronous only: sign with PdfDocument.SignAsync.
    public byte[] SignDigest(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm) =>
        throw new NotSupportedException("AWS KMS signs asynchronously; use PdfDocument.SignAsync.");

    public async ValueTask<byte[]> SignDigestAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName digestAlgorithm, CancellationToken cancellationToken)
    {
        using var message = new MemoryStream(digest.ToArray());
        SignResponse response = await kms.SignAsync(
            new SignRequest
            {
                KeyId = keyId,
                Message = message,
                MessageType = MessageType.DIGEST,
                SigningAlgorithm = Algorithm(digestAlgorithm),
            },
            cancellationToken);
        return response.Signature.ToArray();
    }

    private SigningAlgorithmSpec Algorithm(HashAlgorithmName digest)
    {
        bool ecdsa = certificate.PublicKey.Oid.Value == "1.2.840.10045.2.1"; // id-ecPublicKey
        bool pss = RsaSignaturePadding == RSASignaturePadding.Pss;
        return (digest.Name, ecdsa, pss) switch
        {
            ("SHA256", true, _) => SigningAlgorithmSpec.ECDSA_SHA_256,
            ("SHA384", true, _) => SigningAlgorithmSpec.ECDSA_SHA_384,
            ("SHA512", true, _) => SigningAlgorithmSpec.ECDSA_SHA_512,
            ("SHA256", false, true) => SigningAlgorithmSpec.RSASSA_PSS_SHA_256,
            ("SHA384", false, true) => SigningAlgorithmSpec.RSASSA_PSS_SHA_384,
            ("SHA512", false, true) => SigningAlgorithmSpec.RSASSA_PSS_SHA_512,
            ("SHA256", false, false) => SigningAlgorithmSpec.RSASSA_PKCS1_V1_5_SHA_256,
            ("SHA384", false, false) => SigningAlgorithmSpec.RSASSA_PKCS1_V1_5_SHA_384,
            ("SHA512", false, false) => SigningAlgorithmSpec.RSASSA_PKCS1_V1_5_SHA_512,
            _ => throw new NotSupportedException($"AWS KMS does not sign {digest.Name} digests."),
        };
    }
}
#endregion
