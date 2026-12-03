using System.Formats.Asn1;
using System.Globalization;
using System.Net;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Broadside.Signatures;

namespace Broadside.Tests.Signatures;

/// <summary>One <c>TSPService</c> of a hand-built trusted list: its current status first, then its history.</summary>
/// <remarks>
/// History instances name the service by subject key identifier and subject name, never by certificate (ETSI TS 119 612 §5.6.3);
/// <c>KeyIdentifierOnly</c> names the current service that way too.
/// </remarks>
internal sealed record TestService(string Type, X509Certificate2 Certificate, (string Status, DateTimeOffset Starts)[] Statuses, string[]? Qualifiers = null, string Name = "Broadside test service", bool KeyIdentifierOnly = false);

/// <summary>One <c>OtherTSLPointer</c> of a hand-built list of trusted lists.</summary>
internal sealed record TestPointer(string Location, string Territory, X509Certificate2[] Certificates, string MimeType = "application/vnd.etsi.tsl+xml", string ListType = "http://uri.etsi.org/TrstSvc/TrustedList/TSLType/EUgeneric");

/// <summary>
/// Small ETSI TS 119 612 trusted lists built in the test, signed with <see cref="SignedXml"/> (enveloped, exclusive canonicalization,
/// RSA or ECDSA with SHA-256) by generated certificates; and an <see cref="HttpMessageHandler"/> that serves them, so nothing is fetched
/// from the EU's servers.
/// </summary>
internal static class TestTrustedLists
{
    public const string Granted = "http://uri.etsi.org/TrstSvc/TrustedList/Svcstatus/granted";
    public const string Withdrawn = "http://uri.etsi.org/TrstSvc/TrustedList/Svcstatus/withdrawn";
    public const string QualifierPrefix = "http://uri.etsi.org/TrstSvc/TrustedList/SvcInfoExt/";
    public const string LotlType = "http://uri.etsi.org/TrstSvc/TrustedList/TSLType/EUlistofthelists";
    public const string GenericType = "http://uri.etsi.org/TrstSvc/TrustedList/TSLType/EUgeneric";

    public const string XadesNamespace = "http://uri.etsi.org/01903/v1.3.2#";

    private static int _serial = 0x6770;

    /// <summary>The XML of a list for <paramref name="territory"/>, unsigned.</summary>
    public static string Xml(string territory, IEnumerable<TestService> services, IEnumerable<TestPointer>? pointers = null, DateTimeOffset? issued = null, DateTimeOffset? nextUpdate = null, string type = GenericType, string extraServiceXml = "", long sequence = 1, IEnumerable<string>? schemeUris = null)
    {
        DateTimeOffset issuedAt = issued ?? DateTimeOffset.UtcNow.AddDays(-1);
        DateTimeOffset next = nextUpdate ?? DateTimeOffset.UtcNow.AddMonths(6);
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<tsl:TrustServiceStatusList xmlns:tsl="http://uri.etsi.org/02231/v2#" xmlns:tslx="http://uri.etsi.org/02231/v2/additionaltypes#" xmlns:ecc="http://uri.etsi.org/TrstSvc/SvcInfoExt/eSigDir-1999-93-EC-TrustedList/#" Id="tsl-{territory}" TSLTag="http://uri.etsi.org/19612/TSLTag">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<tsl:SchemeInformation><tsl:TSLVersionIdentifier>5</tsl:TSLVersionIdentifier><tsl:TSLSequenceNumber>{sequence}</tsl:TSLSequenceNumber><tsl:TSLType>{type}</tsl:TSLType><tsl:SchemeTerritory>{territory}</tsl:SchemeTerritory><tsl:ListIssueDateTime>{Time(issuedAt)}</tsl:ListIssueDateTime><tsl:NextUpdate><tsl:dateTime>{Time(next)}</tsl:dateTime></tsl:NextUpdate>""");
        if (schemeUris is not null)
        {
            xml.Append("<tsl:SchemeInformationURI>");
            foreach (string uri in schemeUris)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<tsl:URI xml:lang="en">{SecurityElement.Escape(uri)}</tsl:URI>""");
            }

            xml.Append("</tsl:SchemeInformationURI>");
        }

        if (pointers is not null)
        {
            xml.Append("<tsl:PointersToOtherTSL>");
            foreach (TestPointer pointer in pointers)
            {
                xml.Append("<tsl:OtherTSLPointer><tsl:ServiceDigitalIdentities>");
                foreach (X509Certificate2 certificate in pointer.Certificates)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"<tsl:ServiceDigitalIdentity>{DigitalId(certificate)}</tsl:ServiceDigitalIdentity>");
                }

                xml.Append(CultureInfo.InvariantCulture, $"""</tsl:ServiceDigitalIdentities><tsl:TSLLocation>{pointer.Location}</tsl:TSLLocation><tsl:AdditionalInformation><tsl:OtherInformation><tsl:TSLType>{pointer.ListType}</tsl:TSLType></tsl:OtherInformation><tsl:OtherInformation><tsl:SchemeTerritory>{pointer.Territory}</tsl:SchemeTerritory></tsl:OtherInformation><tsl:OtherInformation><tslx:MimeType>{pointer.MimeType}</tslx:MimeType></tsl:OtherInformation></tsl:AdditionalInformation></tsl:OtherTSLPointer>""");
            }

            xml.Append("</tsl:PointersToOtherTSL>");
        }

        xml.Append("</tsl:SchemeInformation><tsl:TrustServiceProviderList>");
        xml.Append("""<tsl:TrustServiceProvider><tsl:TSPInformation><tsl:TSPName><tsl:Name xml:lang="en">Broadside Test Provider</tsl:Name></tsl:TSPName></tsl:TSPInformation><tsl:TSPServices>""");
        foreach (TestService service in services)
        {
            (string status, DateTimeOffset starts) = service.Statuses[0];
            xml.Append(CultureInfo.InvariantCulture, $"""<tsl:TSPService><tsl:ServiceInformation><tsl:ServiceTypeIdentifier>{service.Type}</tsl:ServiceTypeIdentifier><tsl:ServiceName><tsl:Name xml:lang="en">{service.Name}</tsl:Name></tsl:ServiceName><tsl:ServiceDigitalIdentity>{(service.KeyIdentifierOnly ? KeyIdentifierId(service.Certificate) : DigitalId(service.Certificate))}</tsl:ServiceDigitalIdentity><tsl:ServiceStatus>{status}</tsl:ServiceStatus><tsl:StatusStartingTime>{Time(starts)}</tsl:StatusStartingTime>""");
            if (service.Qualifiers is { Length: > 0 } qualifiers)
            {
                xml.Append("<tsl:ServiceInformationExtensions><tsl:Extension Critical=\"true\"><ecc:Qualifications><ecc:QualificationElement><ecc:Qualifiers>");
                foreach (string qualifier in qualifiers)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"""<ecc:Qualifier uri="{QualifierPrefix}{qualifier}"/>""");
                }

                xml.Append("</ecc:Qualifiers><ecc:CriteriaList assert=\"all\"/></ecc:QualificationElement></ecc:Qualifications></tsl:Extension></tsl:ServiceInformationExtensions>");
            }

            xml.Append("</tsl:ServiceInformation>");
            if (service.Statuses.Length > 1)
            {
                xml.Append("<tsl:ServiceHistory>");
                foreach ((string pastStatus, DateTimeOffset pastStarts) in service.Statuses[1..])
                {
                    xml.Append(CultureInfo.InvariantCulture, $"""<tsl:ServiceHistoryInstance><tsl:ServiceTypeIdentifier>{service.Type}</tsl:ServiceTypeIdentifier><tsl:ServiceName><tsl:Name xml:lang="en">{service.Name}</tsl:Name></tsl:ServiceName><tsl:ServiceDigitalIdentity>{KeyIdentifierId(service.Certificate)}</tsl:ServiceDigitalIdentity><tsl:ServiceStatus>{pastStatus}</tsl:ServiceStatus><tsl:StatusStartingTime>{Time(pastStarts)}</tsl:StatusStartingTime></tsl:ServiceHistoryInstance>""");
                }

                xml.Append("</tsl:ServiceHistory>");
            }

            xml.Append("</tsl:TSPService>");
        }

        xml.Append(extraServiceXml);
        xml.Append("</tsl:TSPServices></tsl:TrustServiceProvider></tsl:TrustServiceProviderList></tsl:TrustServiceStatusList>");
        return xml.ToString();
    }

    /// <summary>
    /// Signs <paramref name="xml"/> with an enveloped XAdES signature by <paramref name="signer"/> (whose certificate, or
    /// <paramref name="keyInfo"/>, goes in <c>KeyInfo</c>), referencing <paramref name="referenceUri"/>. The signed properties name
    /// <paramref name="signingCertificate"/> (by default the signer) in <c>SigningCertificateV2</c>; <paramref name="xades"/> false leaves
    /// them out.
    /// </summary>
    public static XmlDocument Sign(string xml, X509Certificate2 signer, string referenceUri = "", X509Certificate2? keyInfo = null, bool xades = true, X509Certificate2? signingCertificate = null)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(xml);
        CryptoConfig.AddAlgorithm(typeof(EcdsaSha256Signing), "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256");
        AsymmetricAlgorithm key = (AsymmetricAlgorithm?)signer.GetRSAPrivateKey() ?? signer.GetECDsaPrivateKey()!;
        string id = string.Create(CultureInfo.InvariantCulture, $"xades-{Interlocked.Increment(ref _serial)}");
        XmlDocument? holder = null;
        if (xades)
        {
            holder = new XmlDocument { PreserveWhitespace = true };
            string digest = Convert.ToBase64String(SHA256.HashData((signingCertificate ?? signer).RawData));
            holder.LoadXml($"""<xades:QualifyingProperties xmlns:xades="{XadesNamespace}" xmlns:ds="http://www.w3.org/2000/09/xmldsig#" Target="#sig-{id}"><xades:SignedProperties Id="{id}"><xades:SignedSignatureProperties><xades:SigningCertificateV2><xades:Cert><xades:CertDigest><ds:DigestMethod Algorithm="http://www.w3.org/2001/04/xmlenc#sha256"/><ds:DigestValue>{digest}</ds:DigestValue></xades:CertDigest></xades:Cert></xades:SigningCertificateV2></xades:SignedSignatureProperties></xades:SignedProperties></xades:QualifyingProperties>""");
        }

        var signed = new XadesSignedXml(document, (XmlElement?)holder?.DocumentElement!.FirstChild) { SigningKey = key };
        signed.Signature.Id = "sig-" + id;
        signed.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signed.SignedInfo.SignatureMethod = key is RSA ? SignedXml.XmlDsigRSASHA256Url : "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256";
        var reference = new Reference(referenceUri) { DigestMethod = SignedXml.XmlDsigSHA256Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        reference.AddTransform(new XmlDsigExcC14NTransform());
        signed.AddReference(reference);
        if (holder is not null)
        {
            signed.AddObject(new DataObject { Data = holder.ChildNodes });
            var properties = new Reference("#" + id) { DigestMethod = SignedXml.XmlDsigSHA256Url, Type = "http://uri.etsi.org/01903#SignedProperties" };
            properties.AddTransform(new XmlDsigExcC14NTransform());
            signed.AddReference(properties);
        }

        var info = new KeyInfo();
        info.AddClause(new KeyInfoX509Data(keyInfo ?? signer));
        signed.KeyInfo = info;
        signed.ComputeSignature();
        document.DocumentElement!.AppendChild(document.ImportNode(signed.GetXml(), deep: true));
        return document;
    }

    /// <summary>The bytes of <paramref name="document"/>, as a file would hold them.</summary>
    public static byte[] Bytes(XmlDocument document) => Encoding.UTF8.GetBytes(document.OuterXml);

    /// <summary>A self-signed certificate with an RSA key, for signing lists.</summary>
    public static X509Certificate2 ListSigner(string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddYears(2));
    }

    /// <summary>
    /// A signer certificate issued by <paramref name="issuer"/> carrying the QC statements of ETSI EN 319 412-5 asked for: QcCompliance,
    /// QcSSCD and a QcType of esign.
    /// </summary>
    public static X509Certificate2 QualifiedSigner(X509Certificate2 issuer, string subject, bool compliance = true, bool sscd = true, bool esign = true)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.NonRepudiation, critical: true));
        if (compliance || sscd || esign)
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                if (compliance)
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("0.4.0.1862.1.1");
                    }
                }

                if (sscd)
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("0.4.0.1862.1.4");
                    }
                }

                if (esign)
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("0.4.0.1862.1.6");
                        using (writer.PushSequence())
                        {
                            writer.WriteObjectIdentifier("0.4.0.1862.1.6.1");
                        }
                    }
                }
            }

            request.CertificateExtensions.Add(new X509Extension("1.3.6.1.5.5.7.1.3", writer.Encode(), critical: false));
        }

        byte[] serial = BitConverter.GetBytes(Interlocked.Increment(ref _serial));
        using X509Certificate2 issued = request.Create(issuer, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddMonths(6), serial);
        return issued.CopyWithPrivateKey(rsa);
    }

    private static string DigitalId(X509Certificate2 certificate) =>
        $"<tsl:DigitalId><tsl:X509Certificate>{Convert.ToBase64String(certificate.RawData)}</tsl:X509Certificate></tsl:DigitalId>";

    /// <summary>A digital identity by subject name and subject key identifier only (ETSI TS 119 612 §5.6.3).</summary>
    public static string KeyIdentifierId(X509Certificate2 certificate) =>
        $"<tsl:DigitalId><tsl:X509SubjectName>{SecurityElement.Escape(certificate.Subject)}</tsl:X509SubjectName></tsl:DigitalId><tsl:DigitalId><tsl:X509SKI>{Convert.ToBase64String(KeyIdentifier(certificate))}</tsl:X509SKI></tsl:DigitalId>";

    /// <summary>The certificate's subject key identifier, or the SHA-1 hash of its key (RFC 5280 §4.2.1.2 method 1) when it has none.</summary>
#pragma warning disable CA5350 // RFC 5280 §4.2.1.2 method 1 defines the identifier as a SHA-1 hash.
    public static byte[] KeyIdentifier(X509Certificate2 certificate) =>
        certificate.Extensions["2.5.29.14"] is X509SubjectKeyIdentifierExtension extension
            ? extension.SubjectKeyIdentifierBytes.ToArray()
            : SHA1.HashData(certificate.PublicKey.EncodedKeyValue.RawData);
#pragma warning restore CA5350

    private static string Time(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

/// <summary><see cref="SignedXml"/> that finds the XAdES signed properties in the signature object it is building.</summary>
internal sealed class XadesSignedXml(XmlDocument document, XmlElement? properties) : SignedXml(document)
{
    public override XmlElement? GetIdElement(XmlDocument? document, string idValue) =>
        base.GetIdElement(document, idValue) ?? (properties?.GetAttribute("Id") == idValue ? properties : null);
}

/// <summary>ECDSA with SHA-256 for <see cref="SignedXml"/>, which has none, to sign test lists (r and s concatenated, RFC 4051 §3.3).</summary>
public sealed class EcdsaSha256Signing : SignatureDescription
{
    /// <summary>Initializes a new instance of the <see cref="EcdsaSha256Signing"/> class.</summary>
    public EcdsaSha256Signing()
    {
        KeyAlgorithm = typeof(ECDsa).AssemblyQualifiedName;
        DigestAlgorithm = "SHA256";
    }

    /// <inheritdoc/>
    public override HashAlgorithm CreateDigest() => SHA256.Create();

    /// <inheritdoc/>
    public override AsymmetricSignatureFormatter CreateFormatter(AsymmetricAlgorithm key) => new Formatter((ECDsa)key);

    /// <inheritdoc/>
    public override AsymmetricSignatureDeformatter CreateDeformatter(AsymmetricAlgorithm key) => throw new NotSupportedException();

    private sealed class Formatter(ECDsa key) : AsymmetricSignatureFormatter
    {
        public override void SetKey(AsymmetricAlgorithm key) => throw new NotSupportedException();

        public override void SetHashAlgorithm(string strName)
        {
        }

        public override byte[] CreateSignature(byte[] rgbHash) => key.SignHash(rgbHash);
    }
}

/// <summary>Serves documents from memory by URL and records what was asked for; anything else is a 404.</summary>
internal sealed class TestListServer : HttpMessageHandler
{
    public Dictionary<string, byte[]> Documents { get; } = new(StringComparer.Ordinal);

    public List<string> Requested { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string address = request.RequestUri!.AbsoluteUri;
        lock (Requested)
        {
            Requested.Add(address);
        }

        return Task.FromResult(Documents.TryGetValue(address, out byte[]? body)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
