using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Azure.Security.KeyVault.Keys.Cryptography;
using Broadside.Signatures;

#region azure-key-vault-signer
/// <summary>
/// Signs with a key in Azure Key Vault (or Managed HSM): the private key never leaves the vault. Key Vault signs a precomputed digest
/// with RS256/RS384/RS512 (RSA PKCS #1 v1.5), PS256/PS384/PS512 (RSASSA-PSS) or ES256/ES384/ES512 (ECDSA, returned as r and s,
/// which Broadside accepts). The certificate is the one issued for the key, with its chain.
/// </summary>
internal sealed class AzureKeyVaultSigner(
    CryptographyClient key,
    X509Certificate2 certificate,
    IReadOnlyList<X509Certificate2> chain,
    RSASignaturePadding? rsaSignaturePadding = null) : IPdfSigner
{
    public X509Certificate2 Certificate => certificate;

    public IReadOnlyList<X509Certificate2> CertificateChain => chain;

    public RSASignaturePadding RsaSignaturePadding { get; } = rsaSignaturePadding ?? RSASignaturePadding.Pkcs1;

    public byte[] SignDigest(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm) =>
        key.Sign(Algorithm(digestAlgorithm), digest.ToArray()).Signature;

    public async ValueTask<byte[]> SignDigestAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName digestAlgorithm, CancellationToken cancellationToken)
    {
        SignResult result = await key.SignAsync(Algorithm(digestAlgorithm), digest.ToArray(), cancellationToken);
        return result.Signature;
    }

    private SignatureAlgorithm Algorithm(HashAlgorithmName digest)
    {
        bool ecdsa = certificate.PublicKey.Oid.Value == "1.2.840.10045.2.1"; // id-ecPublicKey
        bool pss = RsaSignaturePadding == RSASignaturePadding.Pss;
        return (digest.Name, ecdsa, pss) switch
        {
            ("SHA256", true, _) => SignatureAlgorithm.ES256,
            ("SHA384", true, _) => SignatureAlgorithm.ES384,
            ("SHA512", true, _) => SignatureAlgorithm.ES512,
            ("SHA256", false, true) => SignatureAlgorithm.PS256,
            ("SHA384", false, true) => SignatureAlgorithm.PS384,
            ("SHA512", false, true) => SignatureAlgorithm.PS512,
            ("SHA256", false, false) => SignatureAlgorithm.RS256,
            ("SHA384", false, false) => SignatureAlgorithm.RS384,
            ("SHA512", false, false) => SignatureAlgorithm.RS512,
            _ => throw new NotSupportedException($"Key Vault does not sign {digest.Name} digests."),
        };
    }
}
#endregion
