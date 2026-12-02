using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Broadside.Signatures;
using static Broadside.Tests.Signatures.TestTrustedLists;

namespace Broadside.Tests.Signatures;

/// <summary>
/// The bundled EU list of trusted lists' signing-certificate anchors (<see cref="PdfEuLotlAnchors"/>, package
/// Broadside.Signatures.EuTrust, #815): they verify the list of trusted lists as the European Commission published it (a recorded copy,
/// <c>Data/eu-lotl.xml</c>, which names the same Official Journal notice), a changed copy is refused, and
/// <see cref="EuTrustTrustedListOptionsExtensions.UseEuLotlAnchors"/> applies them. The live list is checked only when
/// <c>BROADSIDE_LIVE_LOTL=1</c>.
/// </summary>
public sealed class EuLotlAnchorsTests
{
    private const string LiveVariable = "BROADSIDE_LIVE_LOTL";

    private static byte[] RecordedLotl => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Signatures", "Data", "eu-lotl.xml"));

    [Fact]
    public void The_anchors_are_the_sha256_digests_of_the_notice_the_recorded_lotl_names()
    {
        Assert.NotEmpty(PdfEuLotlAnchors.SigningCertificateDigests);
        Assert.All(PdfEuLotlAnchors.SigningCertificateDigests, digest => Assert.Matches("^[0-9a-f]{64}$", digest));
        Assert.Equal(PdfEuLotlAnchors.SigningCertificateDigests.Count, PdfEuLotlAnchors.SigningCertificateDigests.Distinct(StringComparer.Ordinal).Count());

        // The list of trusted lists names the latest Official Journal notice first among the addresses in its scheme information.
        (Uri notice, string signer) = Read(RecordedLotl);
        Assert.Equal(PdfEuLotlAnchors.NoticeLocation, notice);
        Assert.Equal($"https://eur-lex.europa.eu/eli/{PdfEuLotlAnchors.NoticeReference}/oj", PdfEuLotlAnchors.NoticeLocation.AbsoluteUri);
        Assert.Contains(signer, PdfEuLotlAnchors.SigningCertificateDigests);

        // The package version is the notice's date.
        Version version = typeof(PdfEuLotlAnchors).Assembly.GetName().Version!;
        Assert.Equal(PdfEuLotlAnchors.NoticeDate, new DateOnly(version.Major, version.Minor, version.Build));
    }

    [Fact]
    public void The_recorded_lotl_verifies_with_the_anchors_and_a_changed_copy_is_refused()
    {
        byte[] recorded = RecordedLotl;
        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(recorded), [], PdfEuLotlAnchors.SigningCertificateDigests);
        Assert.Equal("EU", list.TerritoryCode);

        // One more in the sequence number: the signature no longer verifies.
        string xml = Encoding.UTF8.GetString(recorded);
        Match sequence = Regex.Match(xml, "<(?:\\w+:)?TSLSequenceNumber>(\\d+)<", RegexOptions.CultureInvariant);
        Assert.True(sequence.Success);
        Group number = sequence.Groups[1];
        string tampered = string.Concat(xml.AsSpan(0, number.Index), (int.Parse(number.Value, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture), xml.AsSpan(number.Index + number.Length));
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(Encoding.UTF8.GetBytes(tampered)), [], PdfEuLotlAnchors.SigningCertificateDigests));

        // Without the anchor of the certificate that signed it, the unchanged copy is refused too.
        (_, string signer) = Read(recorded);
        string[] others = [.. PdfEuLotlAnchors.SigningCertificateDigests.Where(digest => digest != signer)];
        Assert.Throws<CryptographicException>(() => PdfTrustedLists.OpenSigned(new MemoryStream(recorded), [], others));
    }

    [Fact]
    public async Task Use_eu_lotl_anchors_verifies_the_recorded_lotl_and_refuses_one_signed_by_another_certificate()
    {
        using X509Certificate2 impostor = ListSigner("CN=EU List of Trusted Lists signer");
        using var server = new TestListServer();
        server.Documents[PdfTrustedListOptions.EuListOfTrustedListsLocation.AbsoluteUri] = RecordedLotl;
        server.Documents["https://lotl.broadside.test/forged.xml"] = Bytes(Sign(Xml("EU", [], type: LotlType), impostor));
        using var http = new HttpClient(server, disposeHandler: false);

        // No territory: only the list of trusted lists itself is fetched and verified.
        PdfTrustedList list = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().UseEuLotlAnchors().WithTerritories(), TestContext.Current.CancellationToken);
        Assert.Equal("EU", list.TerritoryCode);
        Assert.Empty(list.Services);
        Assert.Equal([PdfTrustedListOptions.EuListOfTrustedListsLocation.AbsoluteUri], server.Requested);

        await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(
            http,
            new PdfTrustedListOptions().UseEuLotlAnchors().WithTerritories().WithLotlLocation(new Uri("https://lotl.broadside.test/forged.xml")),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Use_eu_lotl_anchors_keeps_digests_already_pinned_and_a_later_with_replaces_them()
    {
        string own = Convert.ToHexStringLower(SHA256.HashData("a newer notice's certificate"u8));
        string sameAsBundled = PdfEuLotlAnchors.SigningCertificateDigests[0].ToUpperInvariant();

        PdfTrustedListOptions options = new PdfTrustedListOptions().WithLotlSigningCertificateDigests(own, sameAsBundled).UseEuLotlAnchors();
        Assert.Equal([own, sameAsBundled, .. PdfEuLotlAnchors.SigningCertificateDigests.Skip(1)], options.LotlSigningCertificateDigests);

        Assert.Equal(PdfEuLotlAnchors.SigningCertificateDigests, new PdfTrustedListOptions().UseEuLotlAnchors().LotlSigningCertificateDigests);
        Assert.Equal([own], new PdfTrustedListOptions().UseEuLotlAnchors().WithLotlSigningCertificateDigests(own).LotlSigningCertificateDigests);
        Assert.Throws<ArgumentNullException>(() => EuTrustTrustedListOptionsExtensions.UseEuLotlAnchors(null!));
    }

    [Fact]
    public async Task The_live_lotl_verifies_with_the_anchors_and_names_their_notice()
    {
        if (Environment.GetEnvironmentVariable(LiveVariable) != "1")
        {
            Assert.Skip($"Fetches the EU list of trusted lists over the network; set {LiveVariable}=1 to run it.");
        }

        using var http = new HttpClient();
        byte[] live = await http.GetByteArrayAsync(PdfTrustedListOptions.EuListOfTrustedListsLocation, TestContext.Current.CancellationToken);
        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(live), [], PdfEuLotlAnchors.SigningCertificateDigests);
        Assert.Equal("EU", list.TerritoryCode);

        // A newer notice means a newer package is due (tools/EuLotlAnchors records it).
        Assert.Equal(PdfEuLotlAnchors.NoticeLocation, Read(live).Notice);
    }

    /// <summary>The first Official Journal address in the list's scheme information, and the SHA-256 of the certificate its signature carries.</summary>
    private static (Uri Notice, string Signer) Read(byte[] lotl)
    {
        var xml = new XmlDocument { XmlResolver = null };
        using (var reader = XmlReader.Create(new MemoryStream(lotl), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            xml.Load(reader);
        }

        var names = new XmlNamespaceManager(xml.NameTable);
        names.AddNamespace("tsl", "http://uri.etsi.org/02231/v2#");
        names.AddNamespace("ds", "http://www.w3.org/2000/09/xmldsig#");
        string notice = xml.SelectNodes("/tsl:TrustServiceStatusList/tsl:SchemeInformation/tsl:SchemeInformationURI/tsl:URI", names)!
            .Cast<XmlNode>()
            .Select(node => node.InnerText.Trim())
            .First(uri => uri.Contains("eur-lex.europa.eu", StringComparison.Ordinal));
        string certificate = xml.SelectSingleNode("/tsl:TrustServiceStatusList/ds:Signature/ds:KeyInfo/ds:X509Data/ds:X509Certificate", names)!.InnerText;
        return (new Uri(notice), Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(certificate))));
    }
}
