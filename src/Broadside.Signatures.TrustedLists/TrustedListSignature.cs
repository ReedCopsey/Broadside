using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace Broadside.Signatures;

/// <summary>
/// Verifies the enveloped XML signature of a trusted list with one of the certificates allowed to sign it, refusing the shapes signature
/// wrapping attacks use: more than one signature, a signature that is not a child of the root, a reference to anything but the root (or,
/// for XAdES, the signature's own signed properties), duplicate identifiers, and transforms other than enveloped signature and
/// canonicalization. Certificates in <c>KeyInfo</c> are never trusted.
/// </summary>
/// <remarks>
/// ETSI TS 119 612 (the list's enveloped XAdES signature) and ETSI EN 319 132-1; W3C XML Signature Syntax and Processing, with Canonical XML
/// 1.0 and Exclusive XML Canonicalization (RFC 3275, RFC 3741). ISO 32000-2 §12.8.3.4.
/// </remarks>
internal static class TrustedListSignature
{
    private const string SignedPropertiesType = "http://uri.etsi.org/01903#SignedProperties";

    private static readonly HashSet<string> AllowedTransforms =
    [
        SignedXml.XmlDsigEnvelopedSignatureTransformUrl,
        SignedXml.XmlDsigC14NTransformUrl,
        SignedXml.XmlDsigC14NWithCommentsTransformUrl,
        SignedXml.XmlDsigExcC14NTransformUrl,
        SignedXml.XmlDsigExcC14NWithCommentsTransformUrl,
    ];

    /// <summary>Verifies <paramref name="document"/>'s signature and returns the allowed certificate that verifies it.</summary>
    /// <exception cref="CryptographicException">The signature is missing, malformed, wrapped, or not by an allowed certificate.</exception>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RSAPKCS1SignatureDeformatter))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA1Managed", "System.Security.Cryptography")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA256Managed", "System.Security.Cryptography")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA384Managed", "System.Security.Cryptography")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Security.Cryptography.SHA512Managed", "System.Security.Cryptography")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "SignedXml creates the W3C transforms, digests and RSA signature descriptions from its own table of known names, which references them directly; the types it creates by name through CryptoConfig, the RSA PKCS #1 deformatter and the SHA-1 and SHA-2 digests, are kept by the DynamicDependency attributes above. Other names fail to resolve when trimmed, which refuses the signature. The trusted-list size probe verifies a list under Native AOT.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only the XSLT transform needs dynamic code, and it is refused before SignedXml runs.")]
    public static X509Certificate2 Verify(XmlDocument document, IReadOnlyList<X509Certificate2> allowed)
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
                    else if (!(reference.Type == SignedPropertiesType && IsWithin(target, signature)))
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

        if (signed.SignedInfo.SignatureMethod?.Contains("ecdsa", StringComparison.OrdinalIgnoreCase) == true)
        {
            // SignedXml has no ECDSA signature method, and CryptoConfig accepts only public types to add one (issue #677 defers it).
            throw new CryptographicException($"The trusted list is signed with '{signed.SignedInfo.SignatureMethod}'; ECDSA XML signatures are not supported yet.");
        }

        List<X509Certificate2> offered = Offered(signed);
        foreach (X509Certificate2 certificate in allowed)
        {
            bool verified;
            try
            {
                using AsymmetricAlgorithm? key = (AsymmetricAlgorithm?)certificate.GetRSAPublicKey() ?? certificate.GetECDsaPublicKey();
                verified = key is not null && signed.CheckSignature(key);
            }
            catch (Exception exception) when (exception is CryptographicException or NotSupportedException or InvalidOperationException or NullReferenceException)
            {
                // SignedXml reports an algorithm it cannot create (a trimmed or unknown one) as a null reference; not verified.
                continue;
            }

            if (!verified)
            {
                continue;
            }

            if (offered.Count > 0 && !offered.Exists(candidate => candidate.RawDataMemory.Span.SequenceEqual(certificate.RawDataMemory.Span)))
            {
                throw new CryptographicException("The trusted list's KeyInfo names a certificate that is not one allowed to sign it.");
            }

            return certificate;
        }

        throw new CryptographicException("The trusted list's XML signature does not verify with any certificate allowed to sign it (it was changed, or signed by another key).");
    }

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

    private static List<X509Certificate2> Offered(SignedXml signed)
    {
        var offered = new List<X509Certificate2>();
        foreach (KeyInfoX509Data data in signed.KeyInfo?.OfType<KeyInfoX509Data>() ?? [])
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
}
