using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace Broadside.Signatures;

/// <summary>A pointer from one trusted list to another (<c>OtherTSLPointer</c>).</summary>
/// <param name="Location">The <c>TSLLocation</c>.</param>
/// <param name="TerritoryCode">The <c>SchemeTerritory</c> of the list pointed to.</param>
/// <param name="ListType">The <c>TSLType</c> of the list pointed to.</param>
/// <param name="MimeType">The <c>MimeType</c> of the list pointed to, or empty.</param>
/// <param name="Certificates">The certificates that may sign the list pointed to.</param>
internal sealed record TrustedListPointer(string Location, string TerritoryCode, string ListType, string MimeType, IReadOnlyList<X509Certificate2> Certificates);

/// <summary>
/// Reads an ETSI TS 119 612 trusted list (<c>TrustServiceStatusList</c>) from XML: the scheme information (territory, type, issue time,
/// next update, pointers to other lists) and every <c>TSPService</c> with its status history and extensions. Lenient: a malformed service,
/// history instance or certificate is skipped and reported, never thrown.
/// </summary>
/// <remarks>ETSI TS 119 612 clause 5 (the fields), Annex B (the XML implementation) and Annex C (the XML schema). ISO 32000-2 §12.8.3.4.</remarks>
internal sealed class TrustedListDocument
{
    /// <summary>The namespace of the trusted list elements.</summary>
    public const string Namespace = "http://uri.etsi.org/02231/v2#";

    /// <summary>The namespace of the additional types (<c>MimeType</c>).</summary>
    public const string AdditionalTypesNamespace = "http://uri.etsi.org/02231/v2/additionaltypes#";

    /// <summary>The largest list read, in bytes (the largest national lists are about 15 MB).</summary>
    public const int MaxBytes = 64 * 1024 * 1024;

    private TrustedListDocument(XmlDocument xml) => Xml = xml;

    /// <summary>Gets the parsed XML.</summary>
    public XmlDocument Xml { get; }

    /// <summary>Gets the <c>SchemeTerritory</c>.</summary>
    public string TerritoryCode { get; private set; } = "";

    /// <summary>Gets the <c>TSLType</c>.</summary>
    public string ListType { get; private set; } = "";

    /// <summary>Gets the <c>TSLSequenceNumber</c>, or <see langword="null"/> when it is missing or not a number.</summary>
    public long? SequenceNumber { get; private set; }

    /// <summary>
    /// Gets the <c>SchemeInformationURI</c> values, in list order. In the EU list of trusted lists they begin, most recent first, with the
    /// locations of its pivot lists and the Official Journal publications they follow.
    /// </summary>
    public List<string> SchemeInformationUris { get; } = [];

    /// <summary>Gets the <c>ListIssueDateTime</c>.</summary>
    public DateTimeOffset IssuedAt { get; private set; }

    /// <summary>Gets the <c>NextUpdate</c>, or <see langword="null"/> for a closed list.</summary>
    public DateTimeOffset? NextUpdate { get; private set; }

    /// <summary>Gets the pointers to other lists.</summary>
    public List<TrustedListPointer> Pointers { get; } = [];

    /// <summary>Gets the services.</summary>
    public List<PdfTrustService> Services { get; } = [];

    /// <summary>Gets what was skipped.</summary>
    public List<PdfTrustedListProblem> Problems { get; } = [];

    /// <summary>Loads XML without resolving DTDs or external entities.</summary>
    /// <exception cref="InvalidDataException">The stream is not well-formed XML, or larger than <see cref="MaxBytes"/>.</exception>
    public static XmlDocument LoadXml(Stream stream)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxBytes,
            MaxCharactersFromEntities = 0,
        };
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(stream, settings);
            document.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException($"The trusted list is not well-formed XML: {exception.Message}", exception);
        }

        return document;
    }

    /// <summary>Reads the scheme information and services of <paramref name="xml"/>.</summary>
    /// <exception cref="InvalidDataException">The root is not a <c>TrustServiceStatusList</c>, or the scheme information is unusable.</exception>
    public static TrustedListDocument Read(XmlDocument xml)
    {
        XmlElement root = xml.DocumentElement is { LocalName: "TrustServiceStatusList", NamespaceURI: Namespace } element
            ? element
            : throw new InvalidDataException("The document is not an ETSI TS 119 612 trusted list (no TrustServiceStatusList root).");
        var list = new TrustedListDocument(xml);
        XmlElement scheme = Child(root, "SchemeInformation") ?? throw new InvalidDataException("The trusted list has no SchemeInformation.");
        list.TerritoryCode = Text(Child(scheme, "SchemeTerritory")) ?? throw new InvalidDataException("The trusted list has no SchemeTerritory.");
        list.ListType = Text(Child(scheme, "TSLType")) ?? "";
        list.SequenceNumber = long.TryParse(Text(Child(scheme, "TSLSequenceNumber")), NumberStyles.None, CultureInfo.InvariantCulture, out long sequence) ? sequence : null;
        foreach (XmlElement uri in Children(Child(scheme, "SchemeInformationURI"), "URI"))
        {
            if (Text(uri) is { } value)
            {
                list.SchemeInformationUris.Add(value);
            }
        }

        list.IssuedAt = Time(Text(Child(scheme, "ListIssueDateTime"))) ?? throw new InvalidDataException("The trusted list has no valid ListIssueDateTime.");
        list.NextUpdate = Time(Text(Child(Child(scheme, "NextUpdate"), "dateTime")));
        foreach (XmlElement pointer in Children(Child(scheme, "PointersToOtherTSL"), "OtherTSLPointer"))
        {
            list.ReadPointer(pointer);
        }

        foreach (XmlElement provider in Children(Child(root, "TrustServiceProviderList"), "TrustServiceProvider"))
        {
            string providerName = FirstName(Child(Child(provider, "TSPInformation"), "TSPName")) ?? "";
            foreach (XmlElement service in Children(Child(provider, "TSPServices"), "TSPService"))
            {
                list.ReadService(providerName, service);
            }
        }

        return list;
    }

    private void ReadPointer(XmlElement pointer)
    {
        string? location = Text(Child(pointer, "TSLLocation"));
        string? territory = null, type = null, mime = null;
        foreach (XmlElement information in Children(Child(pointer, "AdditionalInformation"), "OtherInformation"))
        {
            foreach (XmlElement value in information.ChildNodes.OfType<XmlElement>())
            {
                switch (value.LocalName)
                {
                    case "SchemeTerritory":
                        territory ??= Text(value);
                        break;
                    case "TSLType":
                        type ??= Text(value);
                        break;
                    case "MimeType":
                        mime ??= Text(value);
                        break;
                }
            }
        }

        if (location is null || territory is null)
        {
            Problems.Add(new(TerritoryCode, "A pointer to another trusted list has no TSLLocation or SchemeTerritory; it is skipped."));
            return;
        }

        // §5.3.13: the pointed-to list is authenticated with one of these identities, given as §5.5.3 says: certificates (a subject name or
        // key identifier alone cannot verify a signature, so only certificates are kept here).
        var certificates = new List<X509Certificate2>();
        foreach (XmlElement identity in Children(Child(pointer, "ServiceDigitalIdentities"), "ServiceDigitalIdentity"))
        {
            ReadIdentity(identity, certificates, null, $"the pointer to {territory}");
        }

        Pointers.Add(new TrustedListPointer(location, territory, type ?? "", mime ?? "", certificates));
    }

    private void ReadService(string providerName, XmlElement service)
    {
        XmlElement? information = Child(service, "ServiceInformation");
        string? type = Text(Child(information, "ServiceTypeIdentifier"));
        string? status = Text(Child(information, "ServiceStatus"));
        DateTimeOffset? starts = Time(Text(Child(information, "StatusStartingTime")));
        string name = FirstName(Child(information, "ServiceName")) ?? "";
        if (information is null || type is null || status is null || starts is null)
        {
            Problems.Add(new(TerritoryCode, $"The service '{name}' of '{providerName}' has no service type, status or valid status starting time; it is skipped."));
            return;
        }

        var certificates = new List<X509Certificate2>();
        var identities = new List<PdfTrustServiceIdentity>();
        ReadIdentity(Child(information, "ServiceDigitalIdentity"), certificates, identities, $"the service '{name}'");
        var history = new List<PdfTrustServiceStatusChange> { new(status, starts.Value) };
        foreach (XmlElement instance in Children(Child(service, "ServiceHistory"), "ServiceHistoryInstance"))
        {
            string? pastStatus = Text(Child(instance, "ServiceStatus"));
            DateTimeOffset? pastStarts = Time(Text(Child(instance, "StatusStartingTime")));
            if (pastStatus is null || pastStarts is null)
            {
                Problems.Add(new(TerritoryCode, $"A history instance of the service '{name}' has no status or valid starting time; it is skipped."));
                continue;
            }

            history.Add(new(pastStatus, pastStarts.Value));
            ReadIdentity(Child(instance, "ServiceDigitalIdentity"), certificates, identities, $"a history instance of the service '{name}'");
        }

        var qualifiers = new List<string>();
        var additional = new List<string>();
        foreach (XmlElement extension in Children(Child(information, "ServiceInformationExtensions"), "Extension"))
        {
            foreach (XmlElement content in extension.ChildNodes.OfType<XmlElement>())
            {
                if (content.LocalName == "AdditionalServiceInformation" && Text(Child(content, "URI")) is { } uri)
                {
                    additional.Add(uri);
                }
                else if (content.LocalName == "Qualifications")
                {
                    foreach (XmlElement qualifier in Descendants(content, "Qualifier"))
                    {
                        if (qualifier.GetAttribute("uri") is { Length: > 0 } value)
                        {
                            qualifiers.Add(value.Trim());
                        }
                    }
                }
            }
        }

        List<PdfTrustServiceIdentity> keyIdentities = DistinctIdentities(identities, certificates);
        if (certificates.Count == 0 && keyIdentities.Count > 0 && keyIdentities.TrueForAll(static identity => identity.SubjectKeyIdentifier.IsEmpty))
        {
            Problems.Add(new(TerritoryCode, $"The service '{name}' of '{providerName}' is identified only by subject name, which names no key (ETSI TS 119 612 §5.5.3); it can anchor nothing."));
        }

        Services.Add(new PdfTrustService(TerritoryCode, providerName, name, type, Distinct(certificates), history, qualifiers.Distinct(StringComparer.Ordinal), additional, keyIdentities));
    }

    /// <summary>
    /// Reads one <c>ServiceDigitalIdentity</c> (ETSI TS 119 612 §5.5.3): its <c>X509Certificate</c> digital identifiers into
    /// <paramref name="certificates"/>, and, when <paramref name="identities"/> is given, its <c>X509SKI</c> and <c>X509SubjectName</c>
    /// into one identity, as §5.6.3 history instances give them.
    /// </summary>
    private void ReadIdentity(XmlElement? identity, List<X509Certificate2> certificates, List<PdfTrustServiceIdentity>? identities, string owner)
    {
        byte[]? keyIdentifier = null;
        string? subjectName = null;
        foreach (XmlElement digitalId in Children(identity, "DigitalId"))
        {
            if (Text(Child(digitalId, "X509SKI")) is { } ski)
            {
                try
                {
                    keyIdentifier ??= Convert.FromBase64String(ski);
                }
                catch (FormatException exception)
                {
                    Problems.Add(new(TerritoryCode, $"A subject key identifier of {owner} cannot be read ({exception.Message}); it is skipped."));
                }
            }

            subjectName ??= Text(Child(digitalId, "X509SubjectName"));
            if (Text(Child(digitalId, "X509Certificate")) is not { } base64)
            {
                continue;
            }

            try
            {
                certificates.Add(Decoded(X509CertificateLoader.LoadCertificate(Convert.FromBase64String(base64))));
            }
            catch (Exception exception) when (exception is FormatException or CryptographicException)
            {
                Problems.Add(new(TerritoryCode, $"A certificate of {owner} cannot be read ({exception.Message}); it is skipped."));
            }
        }

        if (identities is not null && (keyIdentifier is not null || subjectName is not null))
        {
            identities.Add(new PdfTrustServiceIdentity(keyIdentifier ?? [], subjectName));
        }
    }

    /// <summary>
    /// The identities that add something to <paramref name="certificates"/>: one per subject key identifier, leaving out those of a listed
    /// certificate (its certificate already names the key), and subject names only when nothing else identifies the service.
    /// </summary>
    private static List<PdfTrustServiceIdentity> DistinctIdentities(List<PdfTrustServiceIdentity> identities, List<X509Certificate2> certificates)
    {
        var distinct = new List<PdfTrustServiceIdentity>();
        foreach (PdfTrustServiceIdentity identity in identities)
        {
            if (identity.SubjectKeyIdentifier.IsEmpty)
            {
                if (certificates.Count == 0 && !distinct.Exists(known => known.SubjectKeyIdentifier.IsEmpty && known.SubjectName == identity.SubjectName))
                {
                    distinct.Add(identity);
                }

                continue;
            }

            if (!certificates.Exists(certificate => certificate.Extensions["2.5.29.14"] is X509SubjectKeyIdentifierExtension own && own.SubjectKeyIdentifierBytes.Span.SequenceEqual(identity.SubjectKeyIdentifier.Span)) && !distinct.Exists(known => known.SubjectKeyIdentifier.Span.SequenceEqual(identity.SubjectKeyIdentifier.Span)))
            {
                distinct.Add(identity);
            }
        }

        return distinct;
    }

    /// <summary>
    /// Decodes the whole certificate now: some platforms (macOS) load it lazily and throw on the first field read, which must happen
    /// here, where a bad certificate is skipped and reported, not later during validation.
    /// </summary>
    internal static X509Certificate2 Decoded(X509Certificate2 certificate)
    {
        _ = certificate.RawDataMemory;
        _ = certificate.SubjectName.Name;
        _ = certificate.IssuerName.Name;
        _ = certificate.NotAfter;
        _ = certificate.Extensions.Count;
        _ = certificate.PublicKey.Oid;
        return certificate;
    }

    private static List<X509Certificate2> Distinct(List<X509Certificate2> certificates)
    {
        var distinct = new List<X509Certificate2>();
        foreach (X509Certificate2 certificate in certificates)
        {
            if (!distinct.Exists(known => known.RawDataMemory.Span.SequenceEqual(certificate.RawDataMemory.Span)))
            {
                distinct.Add(certificate);
            }
        }

        return distinct;
    }

    /// <summary>The first child element named <paramref name="name"/> in the trusted list namespace (or any namespace for extension content).</summary>
    internal static XmlElement? Child(XmlElement? parent, string name)
    {
        if (parent is null)
        {
            return null;
        }

        foreach (XmlNode node in parent.ChildNodes)
        {
            if (node is XmlElement element && element.LocalName == name)
            {
                return element;
            }
        }

        return null;
    }

    private static IEnumerable<XmlElement> Children(XmlElement? parent, string name) =>
        parent is null ? [] : parent.ChildNodes.OfType<XmlElement>().Where(element => element.LocalName == name);

    private static IEnumerable<XmlElement> Descendants(XmlElement parent, string name) =>
        parent.GetElementsByTagName("*").OfType<XmlElement>().Where(element => element.LocalName == name);

    private static string? Text(XmlElement? element) => element?.InnerText.Trim() is { Length: > 0 } text ? text : null;

    private static string? FirstName(XmlElement? names) => Text(Child(names, "Name"));

    private static DateTimeOffset? Time(string? text) =>
        text is not null && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time) ? time : null;
}
