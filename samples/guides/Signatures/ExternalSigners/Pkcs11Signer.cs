using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Broadside.Signatures;
using Net.Pkcs11Interop.Common;
using Net.Pkcs11Interop.HighLevelAPI;
using Net.Pkcs11Interop.HighLevelAPI.Factories;

#region pkcs11-signer
/// <summary>
/// Signs with a private key on a PKCS #11 token or HSM through the vendor's module (a native library: softhsm2.so, a smart card
/// middleware, a network HSM client), using Pkcs11Interop. RSA signs with <c>CKM_RSA_PKCS</c> over the digest's DER
/// <c>DigestInfo</c>; ECDSA with <c>CKM_ECDSA</c> over the digest, returning r and s, which Broadside accepts. The certificate is
/// read from the token, the object with the key's label. A PKCS #11 session is not thread-safe: sign one document at a time.
/// </summary>
internal sealed class Pkcs11Signer : IPdfSigner, IDisposable
{
    private readonly IPkcs11Library _library;
    private readonly ISession _session;
    private readonly IObjectHandle _key;
    private readonly IMechanismFactory _mechanisms;
    private readonly bool _ecdsa;

    private Pkcs11Signer(IPkcs11Library library, ISession session, IObjectHandle key, IMechanismFactory mechanisms, X509Certificate2 certificate)
    {
        _library = library;
        _session = session;
        _key = key;
        _mechanisms = mechanisms;
        Certificate = certificate;
        _ecdsa = certificate.PublicKey.Oid.Value == "1.2.840.10045.2.1"; // id-ecPublicKey
    }

    public X509Certificate2 Certificate { get; }

    public IReadOnlyList<X509Certificate2> CertificateChain => [];

    /// <summary>Loads the module, logs in to the token and finds the private key and certificate labeled <paramref name="label"/>.</summary>
    public static Pkcs11Signer Open(string modulePath, string? tokenLabel, string pin, string label)
    {
        var factories = new Pkcs11InteropFactories();
        IPkcs11Library library = factories.Pkcs11LibraryFactory.LoadPkcs11Library(factories, modulePath, AppType.MultiThreaded);
        try
        {
            ISlot slot = library.GetSlotList(SlotsType.WithTokenPresent)
                .First(candidate => tokenLabel is null || candidate.GetTokenInfo().Label == tokenLabel);
            ISession session = slot.OpenSession(SessionType.ReadOnly);
            session.Login(CKU.CKU_USER, pin);

            IObjectHandle key = session.FindAllObjects(
            [
                factories.ObjectAttributeFactory.Create(CKA.CKA_CLASS, CKO.CKO_PRIVATE_KEY),
                factories.ObjectAttributeFactory.Create(CKA.CKA_LABEL, label),
            ]).Single();
            IObjectHandle certificateObject = session.FindAllObjects(
            [
                factories.ObjectAttributeFactory.Create(CKA.CKA_CLASS, CKO.CKO_CERTIFICATE),
                factories.ObjectAttributeFactory.Create(CKA.CKA_LABEL, label),
            ]).Single();
            byte[] der = session.GetAttributeValue(certificateObject, [CKA.CKA_VALUE])[0].GetValueAsByteArray();
            return new Pkcs11Signer(library, session, key, factories.MechanismFactory, X509CertificateLoader.LoadCertificate(der));
        }
        catch
        {
            library.Dispose();
            throw;
        }
    }

    // Called by Sign and, through the interface's default, by SignAsync: the token is local, so there is nothing to await.
    public byte[] SignDigest(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm)
    {
        using IMechanism mechanism = _mechanisms.Create(_ecdsa ? CKM.CKM_ECDSA : CKM.CKM_RSA_PKCS);
        byte[] data = _ecdsa ? digest.ToArray() : DigestInfo(digest, digestAlgorithm);
        return _session.Sign(mechanism, _key, data);
    }

    public void Dispose()
    {
        _session.Logout();
        _session.Dispose();
        _library.Dispose();
        Certificate.Dispose();
    }

    // RFC 8017 §9.2: CKM_RSA_PKCS pads what it is given, so the DigestInfo naming the digest algorithm is built here.
    private static byte[] DigestInfo(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm)
    {
        string oid = digestAlgorithm.Name switch
        {
            "SHA256" => "2.16.840.1.101.3.4.2.1",
            "SHA384" => "2.16.840.1.101.3.4.2.2",
            "SHA512" => "2.16.840.1.101.3.4.2.3",
            _ => throw new NotSupportedException($"This sample signs SHA-2 digests, not {digestAlgorithm.Name}."),
        };
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(oid);
                writer.WriteNull();
            }

            writer.WriteOctetString(digest);
        }

        return writer.Encode();
    }
}
#endregion
