using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace Broadside.Signatures;

/// <summary>
/// Who may sign a trusted list: the certificates the pointing list names for it (ETSI TS 119 612 §5.3.13), and, for the list of trusted lists,
/// SHA-256 digests of the certificates the Official Journal of the European Union publishes (Annex A.1, note 4). A certificate matched by its
/// digest is taken from the list's <c>KeyInfo</c>, where §5.7.1 puts it.
/// </summary>
/// <param name="Certificates">The certificates allowed to sign.</param>
/// <param name="Sha256Digests">The SHA-256 digests of further certificates allowed to sign.</param>
internal sealed record TrustedListSigners(IReadOnlyList<X509Certificate2> Certificates, IReadOnlyList<byte[]> Sha256Digests)
{
    /// <summary>Signers given only by certificate.</summary>
    public static TrustedListSigners Of(IReadOnlyList<X509Certificate2> certificates) => new(certificates, []);
}

/// <summary>
/// Verifies the enveloped XAdES signature of a trusted list with one of the certificates allowed to sign it, refusing the shapes signature
/// wrapping attacks use: more than one signature, a signature that is not a child of the root, a reference to anything but the root (or the
/// signature's own signed properties), duplicate identifiers, and transforms other than enveloped signature and canonicalization. Accepts
/// RSA and ECDSA signatures. The XAdES signing-certificate property must name the certificate that verifies the signature, and a
/// <c>KeyInfo</c> certificate or key identifier must agree with it.
/// </summary>
/// <remarks>
/// ETSI TS 119 612 §5.7.1 (a XAdES-B-B enveloped signature, the scheme operator's certificate in <c>KeyInfo</c>), Annex B.1.0 (the reference
/// and canonicalization constraints), B.1.1 (the scheme operator identified by <c>xades:SigningCertificateV2</c>, with which <c>KeyInfo</c>
/// shall be consistent) and B.1.2 (the algorithms: those of XML Signature, ECDSA, SHA-2); ETSI EN 319 132-1 (XAdES signing certificate);
/// W3C XML Signature (RFC 3275), RFC 4051 §3.3 (ECDSA), Canonical XML 1.0 and Exclusive XML Canonicalization (RFC 3741).
/// ISO 32000-2 §12.8.3.4.
/// </remarks>
internal static class TrustedListSignature
{
    private const string SignedPropertiesType = "http://uri.etsi.org/01903#SignedProperties";
    private const string XadesNamespace = "http://uri.etsi.org/01903/v1.3.2#";

    private static readonly HashSet<string> AllowedTransforms =
    [
        SignedXml.XmlDsigEnvelopedSignatureTransformUrl,
        SignedXml.XmlDsigC14NTransformUrl,
        SignedXml.XmlDsigC14NWithCommentsTransformUrl,
        SignedXml.XmlDsigExcC14NTransformUrl,
        SignedXml.XmlDsigExcC14NWithCommentsTransformUrl,
    ];

    private static readonly HashSet<string> RsaMethods =
    [
        SignedXml.XmlDsigRSASHA1Url,
        SignedXml.XmlDsigRSASHA256Url,
        SignedXml.XmlDsigRSASHA384Url,
        SignedXml.XmlDsigRSASHA512Url,
    ];

    /// <summary>The ECDSA signature methods of RFC 4051 §2.3.6, with their digests.</summary>
    private static readonly Dictionary<string, HashAlgorithmName> EcdsaMethods = new(StringComparer.Ordinal)
    {
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha1"] = HashAlgorithmName.SHA1,
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256"] = HashAlgorithmName.SHA256,
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384"] = HashAlgorithmName.SHA384,
        ["http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512"] = HashAlgorithmName.SHA512,
    };

    /// <summary>The digest methods a XAdES <c>CertDigest</c> may use.</summary>
    private static readonly Dictionary<string, HashAlgorithmName> DigestMethods = new(StringComparer.Ordinal)
    {
        [SignedXml.XmlDsigSHA1Url] = HashAlgorithmName.SHA1,
        [SignedXml.XmlDsigSHA256Url] = HashAlgorithmName.SHA256,
        [SignedXml.XmlDsigSHA384Url] = HashAlgorithmName.SHA384,
        [SignedXml.XmlDsigSHA512Url] = HashAlgorithmName.SHA512,
    };

    /// <summary>Verifies <paramref name="document"/>'s signature with one of <paramref name="allowed"/>.</summary>
    /// <exception cref="CryptographicException">The signature is missing, malformed, wrapped, or not by an allowed certificate.</exception>
    public static X509Certificate2 Verify(XmlDocument document, IReadOnlyList<X509Certificate2> allowed) => Verify(document, TrustedListSigners.Of(allowed));

    /// <summary>Verifies <paramref name="document"/>'s signature and returns the allowed certificate that verifies it.</summary>
    /// <exception cref="CryptographicException">The signature is missing, malformed, wrapped, or not by an allowed certificate.</exception>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RSAPKCS1SignatureDeformatter))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA1Managed", "System.Security.Cryptography")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA256Managed", "System.Security.Cryptography")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA384Managed", "System.Security.Cryptography")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA512Managed", "System.Security.Cryptography")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "SignedXml creates the W3C transforms, digests and RSA signature descriptions from its own table of known names, which references them directly; the types it creates by name through CryptoConfig, the RSA PKCS #1 deformatter and the SHA-1 and SHA-2 digests, are kept by the DynamicDependency attributes above. ECDSA needs no name: its check is passed in as an object. Other names fail to resolve when trimmed, which refuses the signature. The trusted-list size probe verifies a list under Native AOT.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only the XSLT transform needs dynamic code, and it is refused before SignedXml runs.")]
    public static X509Certificate2 Verify(XmlDocument document, TrustedListSigners signers)
    {
        XmlElement root = document.DocumentElement ?? throw new CryptographicException("The trusted list has no root element.");
        XmlNodeList signatures = document.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl);
        if (signatures.Count != 1)
        {
            throw new CryptographicException($"The trusted list must carry exactly one XML signature; it carries {signatures.Count}.");
        }

        var signature = (XmlElement)signatures[0]!;
        if (!ReferenceEquals(signature.ParentNode, root))
        {
            throw new CryptographicException("The trusted list's XML signature is not a child of its root element.");
        }

        Dictionary<string, XmlElement> identifiers = Identifiers(document);
        var signed = new SignedXml(document);
        try
        {
            signed.LoadXml(signature);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or XmlException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            // SignedXml.LoadXml lets malformed content escape as more than CryptographicException (bad base64 in KeyInfo, missing parts).
            throw new CryptographicException($"The trusted list's XML signature is malformed: {exception.Message}", exception);
        }

        bool coversRoot = false;
        XmlElement? signedProperties = null;
        foreach (Reference reference in signed.SignedInfo!.References.OfType<Reference>())
        {
            for (int index = 0; index < reference.TransformChain.Count; index++)
            {
                Transform transform = reference.TransformChain[index];
                if (transform.Algorithm is not { } algorithm || !AllowedTransforms.Contains(algorithm))
                {
                    throw new CryptographicException($"The trusted list's XML signature uses the transform '{transform.Algorithm}', which is not allowed.");
                }
            }

            switch (reference.Uri)
            {
                case "":
                    coversRoot = true;
                    break;
                case ['#', .. string id] when identifiers.TryGetValue(id, out XmlElement? target):
                    if (ReferenceEquals(target, root))
                    {
                        coversRoot = true;
                    }
                    else if (reference.Type == SignedPropertiesType && IsWithin(target, signature) && target.LocalName == "SignedProperties" && target.NamespaceURI == XadesNamespace)
                    {
                        signedProperties = signedProperties is null ? target : throw new CryptographicException("The trusted list's XML signature references more than one set of signed properties.");
                    }
                    else
                    {
                        throw new CryptographicException($"The trusted list's XML signature references '#{id}', which is neither the list nor its own signed properties.");
                    }

                    break;
                default:
                    throw new CryptographicException($"The trusted list's XML signature references '{reference.Uri}', which is not in the list.");
            }
        }

        if (!coversRoot)
        {
            throw new CryptographicException("The trusted list's XML signature does not cover the list.");
        }

        if (!AllowedTransforms.Contains(signed.SignedInfo.CanonicalizationMethod))
        {
            throw new CryptographicException($"The trusted list's XML signature uses the canonicalization '{signed.SignedInfo.CanonicalizationMethod}', which is not allowed.");
        }

        string method = signed.SignedInfo.SignatureMethod ?? "";
        bool ecdsa = EcdsaMethods.TryGetValue(method, out HashAlgorithmName ecdsaDigest);
        if (!ecdsa && !RsaMethods.Contains(method))
        {
            // TS 119 612 B.1.2 allows the public-key algorithms of XML Signature and ECDSA; an HMAC or unknown method proves nothing.
            throw new CryptographicException($"The trusted list's XML signature uses the signature method '{method}', which is not an RSA or ECDSA method.");
        }

        if (signedProperties is null)
        {
            throw new CryptographicException("The trusted list's XML signature does not sign XAdES signed properties; ETSI TS 119 612 §5.7.1 asks for a XAdES-B-B signature naming its signing certificate.");
        }

        KeyInfoX509Data[] keyInfo = [.. signed.KeyInfo?.OfType<KeyInfoX509Data>() ?? []];
        List<X509Certificate2> offered = Offered(keyInfo);
        foreach (X509Certificate2 certificate in Candidates(signers, offered))
        {
            if (!Verifies(signed, certificate, ecdsa, ecdsaDigest))
            {
                continue;
            }

            // §5.7.1: KeyInfo carries the scheme operator's certificate; B.1.1: a key identifier there agrees with the signing certificate.
            if (offered.Count > 0 && !offered.Exists(candidate => candidate.RawDataMemory.Span.SequenceEqual(certificate.RawDataMemory.Span)))
            {
                throw new CryptographicException("The trusted list's KeyInfo names a certificate that is not one allowed to sign it.");
            }

            CheckKeyIdentifiers(keyInfo, certificate);
            CheckSigningCertificate(signedProperties, certificate);
            return certificate;
        }

        throw new CryptographicException("The trusted list's XML signature does not verify with any certificate allowed to sign it (it was changed, or signed by another key).");
    }

    /// <summary>The certificates allowed to sign: the given ones, then those <c>KeyInfo</c> offers whose digest is pinned.</summary>
    private static IEnumerable<X509Certificate2> Candidates(TrustedListSigners signers, List<X509Certificate2> offered)
    {
        foreach (X509Certificate2 certificate in signers.Certificates)
        {
            yield return certificate;
        }

        if (signers.Sha256Digests.Count == 0)
        {
            yield break;
        }

        foreach (X509Certificate2 certificate in offered)
        {
            byte[] digest = SHA256.HashData(certificate.RawDataMemory.Span);
            if (signers.Sha256Digests.Any(pinned => CryptographicOperations.FixedTimeEquals(pinned, digest)))
            {
                yield return certificate;
            }
        }
    }

    /// <summary>Whether <paramref name="certificate"/>'s key verifies the signature value and every reference digest.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "See Verify: the names SignedXml creates are kept or refuse the signature.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "See Verify: the XSLT transform is refused before SignedXml runs.")]
    private static bool Verifies(SignedXml signed, X509Certificate2 certificate, bool ecdsa, HashAlgorithmName ecdsaDigest)
    {
        try
        {
            if (!ecdsa)
            {
                using RSA? rsa = certificate.GetRSAPublicKey();
                return rsa is not null && signed.CheckSignature(rsa);
            }

            using ECDsa? key = certificate.GetECDsaPublicKey();
            if (key is null || signed.SignatureValue is not { Length: > 0 } value)
            {
                return false;
            }

            // SignedXml has no ECDSA method and CryptoConfig takes only public types, so the check goes in as a keyed hash: SignedXml feeds
            // it the canonical SignedInfo, compares what it returns with the signature value, then checks every reference digest.
            using var check = new EcdsaSignedInfoCheck(key, ecdsaDigest, value);
            return signed.CheckSignature(check);
        }
        catch (Exception exception) when (exception is CryptographicException or NotSupportedException or InvalidOperationException or NullReferenceException)
        {
            // SignedXml reports an algorithm it cannot create (a trimmed or unknown one) as a null reference; not verified.
            return false;
        }
    }

    /// <summary>ETSI TS 119 612 B.1.1: an <c>X509SKI</c> in <c>KeyInfo</c> agrees with the signing certificate.</summary>
    private static void CheckKeyIdentifiers(KeyInfoX509Data[] keyInfo, X509Certificate2 certificate)
    {
        byte[]? own = certificate.Extensions["2.5.29.14"] is X509SubjectKeyIdentifierExtension extension ? extension.SubjectKeyIdentifierBytes.ToArray() : null;
        foreach (KeyInfoX509Data data in keyInfo)
        {
            foreach (byte[] identifier in data.SubjectKeyIds?.OfType<byte[]>() ?? [])
            {
                if (own is null || !identifier.AsSpan().SequenceEqual(own))
                {
                    throw new CryptographicException("The trusted list's KeyInfo gives a subject key identifier that is not its signing certificate's.");
                }
            }
        }
    }

    /// <summary>
    /// ETSI TS 119 612 B.1.1 and ETSI EN 319 132-1: the signed <c>SigningCertificateV2</c> (or <c>SigningCertificate</c>) property names the
    /// certificate that verifies the signature by its digest.
    /// </summary>
    private static void CheckSigningCertificate(XmlElement signedProperties, X509Certificate2 certificate)
    {
        XmlElement? property = null;
        foreach (XmlElement element in signedProperties.GetElementsByTagName("*").OfType<XmlElement>())
        {
            if (element.NamespaceURI == XadesNamespace && element.LocalName is "SigningCertificateV2" or "SigningCertificate")
            {
                property = property is null ? element : throw new CryptographicException("The trusted list's XAdES signed properties name the signing certificate more than once.");
            }
        }

        if (property is null)
        {
            throw new CryptographicException("The trusted list's XAdES signed properties do not name the signing certificate (SigningCertificateV2).");
        }

        foreach (XmlElement cert in property.ChildNodes.OfType<XmlElement>().Where(static element => element.LocalName == "Cert" && element.NamespaceURI == XadesNamespace))
        {
            XmlElement? digest = cert.ChildNodes.OfType<XmlElement>().FirstOrDefault(static element => element.LocalName == "CertDigest" && element.NamespaceURI == XadesNamespace);
            XmlElement? method = digest?.ChildNodes.OfType<XmlElement>().FirstOrDefault(static element => element.LocalName == "DigestMethod" && element.NamespaceURI == SignedXml.XmlDsigNamespaceUrl);
            XmlElement? value = digest?.ChildNodes.OfType<XmlElement>().FirstOrDefault(static element => element.LocalName == "DigestValue" && element.NamespaceURI == SignedXml.XmlDsigNamespaceUrl);
            if (method is null || value is null || !DigestMethods.TryGetValue(method.GetAttribute("Algorithm"), out HashAlgorithmName algorithm))
            {
                continue;
            }

            byte[] expected;
            try
            {
                expected = Convert.FromBase64String(value.InnerText.Trim());
            }
            catch (FormatException)
            {
                continue;
            }

            if (expected.AsSpan().SequenceEqual(Hash(algorithm, certificate.RawDataMemory.Span)))
            {
                return;
            }
        }

        throw new CryptographicException("The trusted list's XAdES signing certificate property does not name the certificate that verifies its signature.");
    }

    private static byte[] Hash(HashAlgorithmName algorithm, ReadOnlySpan<byte> data) => algorithm.Name switch
    {
#pragma warning disable CA5350 // XAdES v1 SigningCertificate digests are commonly SHA-1; the digest only names a certificate already verified by key.
        "SHA1" => SHA1.HashData(data),
#pragma warning restore CA5350
        "SHA384" => SHA384.HashData(data),
        "SHA512" => SHA512.HashData(data),
        _ => SHA256.HashData(data),
    };

    /// <summary>Every <c>Id</c>, <c>ID</c> and <c>id</c> attribute value, refusing duplicates (a wrapping attack moves the signed element and plants a copy).</summary>
    private static Dictionary<string, XmlElement> Identifiers(XmlDocument document)
    {
        var identifiers = new Dictionary<string, XmlElement>(StringComparer.Ordinal);
        foreach (XmlElement element in document.GetElementsByTagName("*").OfType<XmlElement>())
        {
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (attribute.LocalName is "Id" or "ID" or "id" && !identifiers.TryAdd(attribute.Value, element))
                {
                    throw new CryptographicException($"The trusted list has more than one element with the identifier '{attribute.Value}'.");
                }
            }
        }

        return identifiers;
    }

    private static bool IsWithin(XmlNode node, XmlNode ancestor)
    {
        for (XmlNode? current = node; current is not null; current = current.ParentNode)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private static List<X509Certificate2> Offered(KeyInfoX509Data[] keyInfo)
    {
        var offered = new List<X509Certificate2>();
        foreach (KeyInfoX509Data data in keyInfo)
        {
            foreach (X509Certificate2 certificate in data.Certificates?.OfType<X509Certificate2>() ?? [])
            {
                try
                {
                    offered.Add(TrustedListDocument.Decoded(certificate));
                }
                catch (CryptographicException exception)
                {
                    throw new CryptographicException($"The trusted list's KeyInfo holds a certificate that cannot be read: {exception.Message}", exception);
                }
            }
        }

        return offered;
    }

    /// <summary>
    /// An ECDSA signature check SignedXml can run: it is handed to <see cref="SignedXml.CheckSignature(KeyedHashAlgorithm)"/>, which hashes the
    /// canonical <c>SignedInfo</c> with it and compares the result with the signature value. The "hash" verifies the ECDSA signature (r and s
    /// concatenated, RFC 4051 §3.3) over those bytes and returns the signature value when it holds, something else when not. SignedXml then
    /// checks the reference digests as for any other signature.
    /// </summary>
    private sealed class EcdsaSignedInfoCheck : KeyedHashAlgorithm
    {
        private readonly ECDsa _key;
        private readonly HashAlgorithmName _digest;
        private readonly byte[] _signature;
        private readonly MemoryStream _signedInfo = new();

        public EcdsaSignedInfoCheck(ECDsa key, HashAlgorithmName digest, byte[] signature)
        {
            _key = key;
            _digest = digest;
            _signature = signature;
            HashSizeValue = signature.Length * 8;
        }

        public override void Initialize() => _signedInfo.SetLength(0);

        protected override void HashCore(byte[] array, int ibStart, int cbSize) => _signedInfo.Write(array, ibStart, cbSize);

        protected override byte[] HashFinal()
        {
            bool verified;
            try
            {
                verified = _key.VerifyData(_signedInfo.GetBuffer().AsSpan(0, (int)_signedInfo.Length), _signature, _digest, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }
            catch (CryptographicException)
            {
                verified = false;
            }

            byte[] result = (byte[])_signature.Clone();
            if (!verified)
            {
                result[0] ^= 0xFF;
            }

            return result;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _signedInfo.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
