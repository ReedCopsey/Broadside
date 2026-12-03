using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using Broadside.Signatures;
using static Broadside.Tests.Signatures.TestTrustedLists;

namespace Broadside.Tests.Signatures;

/// <summary>
/// Reading ETSI TS 119 612 trusted lists through <see cref="PdfTrustedLists"/>: the enveloped XML signature is verified with an allowed
/// certificate only, shapes that signature wrapping uses are refused, services are read with their status history and qualifiers, and the
/// list of trusted lists is followed to the territories' lists. Every list is built and signed in the test and served from memory.
/// </summary>
public sealed class TrustedListTests
{
    private static readonly DateTimeOffset Year2020 = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_test_tsl_signed_by_a_test_lotl_loads()
    {
        using X509Certificate2 lotlSigner = ListSigner("CN=Broadside test LOTL signer");
        using X509Certificate2 beSigner = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        using var server = new TestListServer();
        server.Documents["https://lists.broadside.test/be.xml"] = Bytes(Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)], ["QCForESig"])]), beSigner));
        server.Documents["https://lotl.broadside.test/eu-lotl.xml"] = Bytes(Sign(Xml("EU", [], pointers:
        [
            new TestPointer("https://lotl.broadside.test/eu-lotl.xml", "EU", [lotlSigner], ListType: LotlType),
            new TestPointer("https://lists.broadside.test/be.xml", "BE", [beSigner]),
            new TestPointer("https://lists.broadside.test/be.pdf", "BE", [beSigner], MimeType: "application/pdf"),
        ], type: LotlType), lotlSigner));
        using var http = new HttpClient(server, disposeHandler: false);

        PdfTrustedList list = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions()
            .WithLotlLocation(new Uri("https://lotl.broadside.test/eu-lotl.xml"))
            .WithLotlSigningCertificates(lotlSigner), TestContext.Current.CancellationToken);

        Assert.Equal("EU", list.TerritoryCode);
        Assert.Empty(list.Problems);
        PdfTrustService service = Assert.Single(list.Services);
        Assert.Equal("BE", service.TerritoryCode);
        Assert.Equal("Broadside Test Provider", service.ProviderName);
        Assert.Equal(PdfTrustService.QualifiedCertificateAuthorityType, service.ServiceType);
        Assert.Equal(authority.Thumbprint, Assert.Single(service.Certificates).Thumbprint);
        Assert.Equal([QualifierPrefix + "QCForESig"], service.Qualifiers);

        // The pointer to the list of trusted lists itself and the one to a PDF list are not followed.
        Assert.Equal(["https://lotl.broadside.test/eu-lotl.xml", "https://lists.broadside.test/be.xml"], server.Requested);
    }

    [Fact]
    public async Task Territories_limit_which_lists_are_fetched_and_a_list_that_fails_to_verify_is_skipped_and_reported()
    {
        using X509Certificate2 lotlSigner = ListSigner("CN=Broadside test LOTL signer");
        using X509Certificate2 beSigner = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 frSigner = ListSigner("CN=Broadside test FR scheme operator");
        using X509Certificate2 impostor = ListSigner("CN=Broadside test impostor");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        using var server = new TestListServer();
        server.Documents["https://lists.broadside.test/be.xml"] = Bytes(Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)])]), beSigner));
        server.Documents["https://lists.broadside.test/fr.xml"] = Bytes(Sign(Xml("FR", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)])]), impostor));
        server.Documents["https://lotl.broadside.test/eu-lotl.xml"] = Bytes(Sign(Xml("EU", [], pointers:
        [
            new TestPointer("https://lists.broadside.test/be.xml", "BE", [beSigner]),
            new TestPointer("https://lists.broadside.test/fr.xml", "FR", [frSigner]),
            new TestPointer("https://lists.broadside.test/de.xml", "DE", [beSigner]),
        ], type: LotlType), lotlSigner));
        using var http = new HttpClient(server, disposeHandler: false);
        PdfTrustedListOptions options = new PdfTrustedListOptions()
            .WithLotlLocation(new Uri("https://lotl.broadside.test/eu-lotl.xml"))
            .WithLotlSigningCertificates(lotlSigner);

        PdfTrustedList all = await PdfTrustedLists.OpenEuAsync(http, options, TestContext.Current.CancellationToken);
        server.Requested.Clear();
        PdfTrustedList belgium = await PdfTrustedLists.OpenEuAsync(http, options.WithTerritories("be"), TestContext.Current.CancellationToken);

        Assert.Equal(["BE"], all.Services.Select(static service => service.TerritoryCode));
        Assert.Equal(["DE", "FR"], all.Problems.Select(static problem => problem.TerritoryCode).Order());
        Assert.Contains("does not verify", all.Problems.Single(static problem => problem.TerritoryCode == "FR").Message, StringComparison.Ordinal);
        Assert.Single(belgium.Services);
        Assert.Empty(belgium.Problems);
        Assert.Equal(["https://lotl.broadside.test/eu-lotl.xml", "https://lists.broadside.test/be.xml"], server.Requested);
    }

    [Fact]
    public async Task A_lotl_that_does_not_verify_throws_and_signing_certificates_are_required()
    {
        using X509Certificate2 lotlSigner = ListSigner("CN=Broadside test LOTL signer");
        using X509Certificate2 impostor = ListSigner("CN=Broadside test impostor");
        using var server = new TestListServer();
        server.Documents["https://lotl.broadside.test/eu-lotl.xml"] = Bytes(Sign(Xml("EU", [], type: LotlType), impostor));
        using var http = new HttpClient(server, disposeHandler: false);
        var location = new Uri("https://lotl.broadside.test/eu-lotl.xml");

        await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().WithLotlLocation(location).WithLotlSigningCertificates(lotlSigner), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() => PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().WithLotlLocation(location), TestContext.Current.CancellationToken));
        Assert.Equal(PdfTrustedListOptions.EuListOfTrustedListsLocation, new PdfTrustedListOptions().LotlLocation);
    }

    [Fact]
    public void One_list_reads_offline_with_its_services_history_and_skipped_entries()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        using X509Certificate2 tsa = ValidationCertificates.Authority("CN=Broadside test qualified TSA");
        DateTimeOffset nextUpdate = new(2031, 6, 1, 0, 0, 0, TimeSpan.Zero);
        const string malformed = """<tsl:TSPService><tsl:ServiceInformation><tsl:ServiceName><tsl:Name xml:lang="en">No type</tsl:Name></tsl:ServiceName></tsl:ServiceInformation></tsl:TSPService>""";
        string xml = Xml("BE", [
            new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Withdrawn, Year2020.AddYears(3)), (Granted, Year2020)], ["QCForESig", "QCWithQSCD"], Name: "Qualified CA"),
            new TestService(PdfTrustService.QualifiedTimestampAuthorityType, tsa, [(Granted, Year2020)], Name: "Qualified TSA"),
        ], nextUpdate: nextUpdate, extraServiceXml: malformed);

        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer))), [signer]);

        Assert.Equal("BE", list.TerritoryCode);
        Assert.Equal(nextUpdate, list.NextUpdate);
        Assert.Equal(["Qualified CA", "Qualified TSA"], list.Services.Select(static service => service.ServiceName));
        PdfTrustService ca = list.Services[0];
        Assert.Equal([PdfTrustServiceStatus.Granted, PdfTrustServiceStatus.Withdrawn], ca.History.Select(static change => change.Status));
        Assert.Equal([QualifierPrefix + "QCForESig", QualifierPrefix + "QCWithQSCD"], ca.Qualifiers);
        PdfTrustedListProblem problem = Assert.Single(list.Problems);
        Assert.Equal("BE", problem.TerritoryCode);
        Assert.Contains("No type", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Service_history_picks_the_status_at_a_time()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        string xml = Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority,
        [
            (Withdrawn, Year2020.AddYears(4)),
            ("http://uri.etsi.org/TrstSvc/TrustedList/Svcstatus/accredited", Year2020.AddYears(-5)),
            (Granted, Year2020),
        ])]);

        PdfTrustService service = Assert.Single(PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer))), [signer]).Services);

        Assert.Equal(PdfTrustServiceStatus.NotListed, service.StatusAt(Year2020.AddYears(-6)));
        Assert.Equal(PdfTrustServiceStatus.Accredited, service.StatusAt(Year2020.AddYears(-1)));
        Assert.Equal(PdfTrustServiceStatus.Granted, service.StatusAt(Year2020));
        Assert.Equal(PdfTrustServiceStatus.Granted, service.StatusAt(Year2020.AddYears(4).AddSeconds(-1)));
        Assert.Equal(PdfTrustServiceStatus.Withdrawn, service.StatusAt(Year2020.AddYears(4)));
        Assert.True(service.IsGrantedAt(Year2020.AddYears(-1)));
        Assert.True(service.IsGrantedAt(Year2020.AddYears(1)));
        Assert.False(service.IsGrantedAt(Year2020.AddYears(5)));
        Assert.False(service.IsGrantedAt(Year2020.AddYears(-6)));
    }

    [Fact]
    public void A_tampered_tsl_is_refused()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        XmlDocument document = Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Withdrawn, Year2020)])]), signer);
        XmlElement status = (XmlElement)document.GetElementsByTagName("ServiceStatus", "http://uri.etsi.org/02231/v2#")[0]!;
        status.InnerText = Granted;

        CryptographicException refused = Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(document)), [signer]));
        Assert.Contains("does not verify", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_is_trusted_only_with_an_allowed_certificate_whatever_its_key_info_offers()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 impostor = ListSigner("CN=Broadside test BE scheme operator");
        string xml = Xml("BE", []);

        // Signed by another key that offers itself in KeyInfo: not allowed.
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, impostor))), [signer]));

        // Signed by the allowed key, but KeyInfo names another certificate: refused rather than trusting KeyInfo.
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer, keyInfo: impostor))), [signer]));

        // No signature at all.
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), [signer]));

        Assert.Equal("BE", PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer))), [impostor, signer]).TerritoryCode);
    }

    [Fact]
    public void An_ecdsa_signed_list_verifies_and_a_tampered_one_is_refused()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using X509Certificate2 signer = new CertificateRequest("CN=Broadside test ECDSA scheme operator", key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using X509Certificate2 other = new CertificateRequest("CN=Broadside test ECDSA scheme operator", otherKey, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        XmlDocument document = Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Withdrawn, Year2020)])]), signer);

        // ETSI TS 119 612 B.1.2 allows ECDSA (RFC 4051 ecdsa-sha256 here).
        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(document)), [signer]);
        Assert.Equal("BE", list.TerritoryCode);
        Assert.Single(list.Services);

        // Another ECDSA key does not verify it.
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(document)), [other]));

        // A changed list: SignedInfo still verifies, but the reference digest does not.
        ((XmlElement)document.GetElementsByTagName("ServiceStatus", "http://uri.etsi.org/02231/v2#")[0]!).InnerText = Granted;
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(document)), [signer]));
    }

    [Fact]
    public void The_xades_signing_certificate_must_name_the_certificate_that_verifies_the_list()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 other = ListSigner("CN=Broadside test BE scheme operator");
        string xml = Xml("BE", []);

        // ETSI TS 119 612 §5.7.1 asks for XAdES-B-B, and B.1.1 secures the scheme operator's identity with SigningCertificateV2.
        CryptographicException unsigned = Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer, xades: false))), [signer]));
        Assert.Contains("XAdES", unsigned.Message, StringComparison.Ordinal);
        CryptographicException mismatch = Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer, signingCertificate: other))), [signer]));
        Assert.Contains("signing certificate", mismatch.Message, StringComparison.Ordinal);

        // The property is signed: changing the digest it holds breaks the signature.
        XmlDocument document = Sign(xml, signer);
        XmlElement digest = (XmlElement)document.GetElementsByTagName("DigestValue", SignedXml.XmlDsigNamespaceUrl).OfType<XmlElement>().Single(static element => element.ParentNode!.LocalName == "CertDigest");
        digest.InnerText = Convert.ToBase64String(SHA256.HashData(other.RawData));
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(document)), [signer, other]));

        Assert.Equal("BE", PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer))), [signer]).TerritoryCode);
    }

    [Fact]
    public async Task The_lotl_signer_can_be_pinned_by_the_digest_of_its_certificate()
    {
        using X509Certificate2 lotlSigner = ListSigner("CN=Broadside test LOTL signer");
        using X509Certificate2 impostor = ListSigner("CN=Broadside test LOTL signer");
        using X509Certificate2 beSigner = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        using var server = new TestListServer();
        server.Documents["https://lists.broadside.test/be.xml"] = Bytes(Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)])]), beSigner));
        string lotl = Xml("EU", [], pointers: [new TestPointer("https://lists.broadside.test/be.xml", "BE", [beSigner])], type: LotlType);
        server.Documents["https://lotl.broadside.test/eu-lotl.xml"] = Bytes(Sign(lotl, lotlSigner));
        server.Documents["https://lotl.broadside.test/forged.xml"] = Bytes(Sign(lotl, impostor));
        using var http = new HttpClient(server, disposeHandler: false);

        // As the Official Journal prints it: hexadecimal, grouped.
        string pinned = string.Join(' ', Convert.ToHexString(SHA256.HashData(lotlSigner.RawData)).Chunk(4).Select(static group => new string(group)));
        PdfTrustedListOptions Options(string location) => new PdfTrustedListOptions()
            .WithLotlLocation(new Uri("https://lotl.broadside.test/" + location))
            .WithLotlSigningCertificateDigests(pinned);

        PdfTrustedList list = await PdfTrustedLists.OpenEuAsync(http, Options("eu-lotl.xml"), TestContext.Current.CancellationToken);
        Assert.Empty(list.Problems);
        Assert.Equal("BE", Assert.Single(list.Services).TerritoryCode);

        // A list of trusted lists signed by a certificate whose digest is not pinned is refused, whatever its KeyInfo offers.
        await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, Options("forged.xml"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() => PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().WithLotlSigningCertificateDigests("not hex"), TestContext.Current.CancellationToken));

        // Offline, with the same pins.
        Assert.Equal("EU", PdfTrustedLists.OpenSigned(new MemoryStream(server.Documents["https://lotl.broadside.test/eu-lotl.xml"]), [], [pinned]).TerritoryCode);
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(server.Documents["https://lotl.broadside.test/forged.xml"]), [], [pinned]));
    }

    [Fact]
    public async Task A_territory_list_must_be_signed_by_a_certificate_its_pointer_names()
    {
        using X509Certificate2 lotlSigner = ListSigner("CN=Broadside test LOTL signer");
        using X509Certificate2 beSigner = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        using var server = new TestListServer();

        // Signed by the LOTL's own signer: trusted for the LOTL, but not named by the pointer to BE (ETSI TS 119 612 §5.3.13).
        server.Documents["https://lists.broadside.test/be.xml"] = Bytes(Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)])]), lotlSigner));
        server.Documents["https://lotl.broadside.test/eu-lotl.xml"] = Bytes(Sign(Xml("EU", [], pointers: [new TestPointer("https://lists.broadside.test/be.xml", "BE", [beSigner])], type: LotlType), lotlSigner));
        using var http = new HttpClient(server, disposeHandler: false);

        PdfTrustedList list = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions()
            .WithLotlLocation(new Uri("https://lotl.broadside.test/eu-lotl.xml"))
            .WithLotlSigningCertificates(lotlSigner), TestContext.Current.CancellationToken);

        Assert.Empty(list.Services);
        Assert.Equal("BE", Assert.Single(list.Problems).TerritoryCode);
    }

    [Fact]
    public void Service_identities_given_by_subject_key_identifier_and_name_are_kept()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        using X509Certificate2 tsa = ValidationCertificates.Authority("CN=Broadside test qualified TSA");
        const string nameOnly = """<tsl:TSPService><tsl:ServiceInformation><tsl:ServiceTypeIdentifier>http://uri.etsi.org/TrstSvc/Svctype/CA/QC</tsl:ServiceTypeIdentifier><tsl:ServiceName><tsl:Name xml:lang="en">Named only</tsl:Name></tsl:ServiceName><tsl:ServiceDigitalIdentity><tsl:DigitalId><tsl:X509SubjectName>CN=Somebody</tsl:X509SubjectName></tsl:DigitalId></tsl:ServiceDigitalIdentity><tsl:ServiceStatus>http://uri.etsi.org/TrstSvc/TrustedList/Svcstatus/granted</tsl:ServiceStatus><tsl:StatusStartingTime>2020-01-01T00:00:00Z</tsl:StatusStartingTime></tsl:ServiceInformation></tsl:TSPService>""";
        string xml = Xml("BE", [
            new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)], Name: "By key identifier", KeyIdentifierOnly: true),
            new TestService(PdfTrustService.QualifiedTimestampAuthorityType, tsa, [(Withdrawn, Year2020.AddYears(2)), (Granted, Year2020)], Name: "With history"),
        ], extraServiceXml: nameOnly);

        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer))), [signer]);

        PdfTrustService byKey = list.Services[0];
        Assert.Empty(byKey.Certificates);
        PdfTrustServiceIdentity identity = Assert.Single(byKey.KeyIdentities);
        Assert.Equal(KeyIdentifier(authority), identity.SubjectKeyIdentifier.ToArray());
        Assert.Equal(authority.Subject, identity.SubjectName);

        // The history instance names the same key as the certificate (§5.6.3): nothing to add.
        PdfTrustService withHistory = list.Services[1];
        Assert.Single(withHistory.Certificates);
        Assert.Empty(withHistory.KeyIdentities);

        // A subject name alone names no key (§5.5.3): kept, and reported as anchoring nothing.
        PdfTrustService named = list.Services[2];
        Assert.Equal("CN=Somebody", Assert.Single(named.KeyIdentities).SubjectName);
        Assert.Contains(list.Problems, static problem => problem.Message.Contains("Named only", StringComparison.Ordinal));

        // The snapshot keeps them.
        using var cache = new MemoryStream();
        list.Save(cache);
        cache.Position = 0;
        PdfTrustedList reopened = PdfTrustedList.OpenSnapshot(cache);
        Assert.Equal(KeyIdentifier(authority), Assert.Single(reopened.Services[0].KeyIdentities).SubjectKeyIdentifier.ToArray());
        Assert.Equal("CN=Somebody", Assert.Single(reopened.Services[2].KeyIdentities).SubjectName);
    }

    public static TheoryData<string> WrappingAttacks => ["second signature", "signature not under the root", "reference to a copy", "duplicate identifier", "xpath transform"];

    [Theory]
    [MemberData(nameof(WrappingAttacks))]
    public void Wrapping_attack_samples_are_refused(string attack)
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        string original = Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Withdrawn, Year2020)])]);
        string forged = original.Replace("/Svcstatus/withdrawn", "/Svcstatus/granted", StringComparison.Ordinal);
        XmlDocument document = attack switch
        {
            // The signed original is kept beside a forged list: two signatures.
            "second signature" => Twice(Sign(original, signer)),

            // The forged list carries the original's signature, moved into an extension where a careless verifier would find it.
            "signature not under the root" => Moved(Sign(original, signer, referenceUri: "#tsl-BE"), forged),

            // The signature references an element with the root's identifier that is a hidden copy of the original, not the root.
            "reference to a copy" => Copied(Sign(original, signer, referenceUri: "#tsl-BE"), forged),

            // Two elements carry the identifier the reference names.
            "duplicate identifier" => Duplicated(Sign(original, signer, referenceUri: "#tsl-BE")),
            _ => XPathTransform(original, signer),
        };

        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(document)), [signer]));
    }

    [Fact]
    public void A_snapshot_round_trips_without_the_xml()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        string xml = Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Withdrawn, Year2020.AddYears(3)), (Granted, Year2020)], ["QCForESig"])],
            extraServiceXml: """<tsl:TSPService><tsl:ServiceInformation/></tsl:TSPService>""");
        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, signer))), [signer]);
        using var cache = new MemoryStream();

        list.Save(cache);
        cache.Position = 0;
        PdfTrustedList reopened = PdfTrustedList.OpenSnapshot(cache);

        Assert.Equal(list.TerritoryCode, reopened.TerritoryCode);
        Assert.Equal(list.IssuedAt, reopened.IssuedAt);
        Assert.Equal(list.NextUpdate, reopened.NextUpdate);
        Assert.Equal(list.Problems.Select(static problem => problem.ToString()), reopened.Problems.Select(static problem => problem.ToString()));
        PdfTrustService service = Assert.Single(reopened.Services);
        Assert.Equal(authority.RawData, Assert.Single(service.Certificates).RawData);
        Assert.Equal(list.Services[0].History.Select(static change => change.ToString()), service.History.Select(static change => change.ToString()));
        Assert.Equal(list.Services[0].Qualifiers, service.Qualifiers);
        Assert.Throws<InvalidDataException>(() => PdfTrustedList.OpenSnapshot(new MemoryStream([.. cache.ToArray()[..^3]])));
        Assert.Throws<InvalidDataException>(() => PdfTrustedList.OpenSnapshot(new MemoryStream("not a snapshot"u8.ToArray())));
    }

    [Fact]
    public void A_document_that_is_not_a_trusted_list_or_not_xml_is_invalid_data()
    {
        using X509Certificate2 signer = ListSigner("CN=Broadside test BE scheme operator");
        XmlDocument other = Sign("<other Id=\"x\"/>", signer);

        Assert.Throws<InvalidDataException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(other)), [signer]));
        Assert.Throws<InvalidDataException>(() => PdfTrustedLists.OpenSigned(new MemoryStream("<tsl:"u8.ToArray()), [signer]));
        Assert.Throws<InvalidDataException>(() => PdfTrustedLists.OpenSigned(new MemoryStream("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><x>&e;</x>"u8.ToArray()), [signer]));
    }

    [Fact]
    public async Task The_real_eu_list_of_trusted_lists_loads_when_its_signing_certificates_are_given()
    {
        // Optional: set BROADSIDE_LOTL_CERTIFICATES to a PEM file of the certificates the Official Journal publishes for the list of
        // trusted lists. Without it, or without network access, the test is skipped; CI never sets it.
        string? path = Environment.GetEnvironmentVariable("BROADSIDE_LOTL_CERTIFICATES");
        Assert.SkipWhen(string.IsNullOrEmpty(path) || !File.Exists(path), "BROADSIDE_LOTL_CERTIFICATES is not set.");
        X509Certificate2Collection certificates = [];
        certificates.ImportFromPemFile(path!);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        PdfTrustedList list;
        try
        {
            list = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().WithLotlSigningCertificates(certificates).WithTerritories("BE"), TestContext.Current.CancellationToken);
        }
        catch (HttpRequestException exception)
        {
            Assert.Skip($"No network: {exception.Message}");
            return;
        }

        Assert.Contains(list.Services, static service => service.TerritoryCode == "BE" && service.ServiceType == PdfTrustService.QualifiedCertificateAuthorityType);
    }

    private static XmlDocument Twice(XmlDocument signed)
    {
        XmlNode signature = signed.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!;
        signed.DocumentElement!.AppendChild(signature.CloneNode(deep: true));
        return signed;
    }

    private static XmlDocument Moved(XmlDocument signed, string forged)
    {
        XmlNode signature = signed.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!;
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(forged);
        XmlElement scheme = (XmlElement)document.DocumentElement!.FirstChild!;
        scheme.AppendChild(document.ImportNode(signature, deep: true));
        return document;
    }

    private static XmlDocument Copied(XmlDocument signed, string forged)
    {
        // The forged root takes another identifier; a copy of the signed original, with the signed identifier, hides in the signature.
        XmlNode signature = signed.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!;
        XmlElement originalRoot = (XmlElement)signed.DocumentElement!.CloneNode(deep: true);
        originalRoot.RemoveChild(originalRoot.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(forged.Replace("Id=\"tsl-BE\"", "Id=\"forged\"", StringComparison.Ordinal));
        XmlNode moved = document.ImportNode(signature, deep: true);
        XmlElement holder = document.CreateElement("ds", "Object", SignedXml.XmlDsigNamespaceUrl);
        holder.AppendChild(document.ImportNode(originalRoot, deep: true));
        moved.AppendChild(holder);
        document.DocumentElement!.AppendChild(moved);
        return document;
    }

    private static XmlDocument Duplicated(XmlDocument signed)
    {
        XmlElement copy = signed.CreateElement("tsl", "Copy", "http://uri.etsi.org/02231/v2#");
        copy.SetAttribute("Id", "tsl-BE");
        signed.DocumentElement!.FirstChild!.AppendChild(copy);
        return signed;
    }

    private static XmlDocument XPathTransform(string xml, X509Certificate2 signer)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(xml);
        using RSA key = signer.GetRSAPrivateKey()!;
        var signed = new SignedXml(document) { SigningKey = key };
        signed.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signed.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        var reference = new Reference("") { DigestMethod = SignedXml.XmlDsigSHA256Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        var xpath = new XmlDocument();
        xpath.LoadXml("<XPath xmlns:tsl=\"http://uri.etsi.org/02231/v2#\">not(ancestor-or-self::tsl:ServiceStatus)</XPath>");
        var transform = new XmlDsigXPathTransform();
        transform.LoadInnerXml(xpath.ChildNodes);
        reference.AddTransform(transform);
        signed.AddReference(reference);
        signed.ComputeSignature();
        document.DocumentElement!.AppendChild(document.ImportNode(signed.GetXml(), deep: true));
        return document;
    }
}
