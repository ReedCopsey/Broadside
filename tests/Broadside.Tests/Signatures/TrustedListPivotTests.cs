using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Broadside.Signatures;
using static Broadside.Tests.Signatures.TestTrustedLists;

namespace Broadside.Tests.Signatures;

/// <summary>
/// Following the European Commission's pivot lists of trusted lists when the pinned signing certificates have been rotated (OJ C,
/// C/2026/1944, §2.2; the Commission's "LOTL Pivot Mechanism Explanation", §7.1). Every certificate is generated and every pivot is a
/// synthetic list served from memory, laid out as the live list lays them out: the current list's <c>SchemeInformationURI</c> names the pivots
/// most recent first, followed by the Official Journal publication; each pivot names itself first, and its <c>EU</c> pointer gives the
/// certificates that sign the next.
/// </summary>
public sealed class TrustedListPivotTests
{
    private const string Lotl = "https://lotl.broadside.test/eu-lotl.xml";
    private const string Be = "https://lists.broadside.test/be.xml";
    private const string OldJournal = "https://journal.broadside.test/2019/276";
    private const string NewJournal = "https://journal.broadside.test/2026/1944";

    private static readonly DateTimeOffset Year2020 = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static string Pivot(int number) => $"https://lotl.broadside.test/eu-lotl-pivot-{number}.xml";

    [Fact]
    public async Task A_caller_pinned_to_old_certificates_follows_the_pivots_to_the_current_ones()
    {
        using var keys = new Keys();
        using var server = Chain(keys);
        using var http = new HttpClient(server, disposeHandler: false);

        // Pinned to A: back from pivot 20 (signed by B) to pivot 10 (signed by A), then forward: 10 names B, 20 names C, C signs the list.
        PdfTrustedList list = await PdfTrustedLists.OpenEuAsync(http, Options(keys.A), TestContext.Current.CancellationToken);

        Assert.Equal("BE", Assert.Single(list.Services).TerritoryCode);
        Assert.Equal(3, list.Problems.Count);
        Assert.All(list.Problems, problem => Assert.Equal("EU", problem.TerritoryCode));
        Assert.Contains(Pivot(10), list.Problems[0].Message, StringComparison.Ordinal);
        Assert.Contains("pinned certificate", list.Problems[0].Message, StringComparison.Ordinal);
        Assert.Contains(Pivot(20), list.Problems[1].Message, StringComparison.Ordinal);
        Assert.Contains("2 pivot list(s)", list.Problems[2].Message, StringComparison.Ordinal);
        Assert.Equal([Lotl, Pivot(20), Pivot(10), Be], server.Requested);

        // Pinned to B: only the most recent pivot is needed.
        server.Requested.Clear();
        list = await PdfTrustedLists.OpenEuAsync(http, Options(keys.B), TestContext.Current.CancellationToken);
        Assert.Equal(2, list.Problems.Count);
        Assert.Equal([Lotl, Pivot(20), Be], server.Requested);

        // Pinned to C, by digest: the list verifies directly and no pivot is fetched.
        server.Requested.Clear();
        list = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().WithLotlLocation(new Uri(Lotl)).WithLotlSigningCertificateDigests(Convert.ToHexString(SHA256.HashData(keys.C.RawData))), TestContext.Current.CancellationToken);
        Assert.Empty(list.Problems);
        Assert.Equal([Lotl, Be], server.Requested);

        // Pinned by the digest of A: the pivot signed by A gives its certificate in KeyInfo.
        list = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions().WithLotlLocation(new Uri(Lotl)).WithLotlSigningCertificateDigests(Convert.ToHexString(SHA256.HashData(keys.A.RawData))), TestContext.Current.CancellationToken);
        Assert.Equal(3, list.Problems.Count);
    }

    [Fact]
    public async Task Following_pivots_can_be_turned_off()
    {
        using var keys = new Keys();
        using var server = Chain(keys);
        using var http = new HttpClient(server, disposeHandler: false);

        await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, Options(keys.A).WithMaxLotlPivots(0), TestContext.Current.CancellationToken));
        Assert.Equal([Lotl], server.Requested);
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfTrustedListOptions().WithMaxLotlPivots(-1));
        Assert.Equal(16, new PdfTrustedListOptions().MaxLotlPivots);
    }

    [Fact]
    public async Task A_broken_link_is_refused()
    {
        using var keys = new Keys();
        using X509Certificate2 impostor = ListSigner("CN=Broadside test LOTL impostor");

        // Pivot 20 is signed by a key pivot 10 does not name.
        using var server = Chain(keys, pivot20Signer: impostor);
        using var http = new HttpClient(server, disposeHandler: false);
        CryptographicException refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, Options(keys.A), TestContext.Current.CancellationToken));
        Assert.Contains("broken", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Be, server.Requested);

        // The current list is signed by a key the most recent pivot does not name.
        using var server2 = Chain(keys, lotlSigner: impostor);
        using var http2 = new HttpClient(server2, disposeHandler: false);
        refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http2, Options(keys.A), TestContext.Current.CancellationToken));
        Assert.Contains("broken", refused.Message, StringComparison.Ordinal);

        // No pivot is signed by the pinned key at all.
        using X509Certificate2 stranger = ListSigner("CN=Broadside test stranger");
        refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, Options(stranger), TestContext.Current.CancellationToken));
        Assert.Contains("none of its pivots", refused.Message, StringComparison.Ordinal);

        // A pivot that cannot be fetched breaks the chain.
        using var server3 = Chain(keys);
        server3.Documents.Remove(Pivot(10));
        using var http3 = new HttpClient(server3, disposeHandler: false);
        await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http3, Options(keys.A), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_loop_is_refused()
    {
        using var keys = new Keys();

        // The current list names a pivot twice.
        using var server = Chain(keys, lotlUris: [Pivot(20), Pivot(10), Pivot(20), OldJournal]);
        using var http = new HttpClient(server, disposeHandler: false);
        CryptographicException refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, Options(keys.A), TestContext.Current.CancellationToken));
        Assert.Contains("loops", refused.Message, StringComparison.Ordinal);

        // The pivots' sequence numbers go back (pivot 20 is older than pivot 10 claims to be).
        using var server2 = Chain(keys, pivot20Sequence: 5);
        using var http2 = new HttpClient(server2, disposeHandler: false);
        refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http2, Options(keys.A), TestContext.Current.CancellationToken));
        Assert.Contains("loops or rolls back", refused.Message, StringComparison.Ordinal);

        // The current list is older than its most recent pivot.
        using var server3 = Chain(keys, lotlSequence: 20);
        using var http3 = new HttpClient(server3, disposeHandler: false);
        refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http3, Options(keys.A), TestContext.Current.CancellationToken));
        Assert.Contains("loops or rolls back", refused.Message, StringComparison.Ordinal);

        // Another validly signed pivot served in pivot 20's place (it names itself, pivot 10, first).
        using var server4 = Chain(keys);
        server4.Documents[Pivot(20)] = server4.Documents[Pivot(10)];
        using var http4 = new HttpClient(server4, disposeHandler: false);
        refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http4, Options(keys.A), TestContext.Current.CancellationToken));
        Assert.Contains("own location", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chain_deeper_than_allowed_is_refused()
    {
        using var keys = new Keys();
        using var server = Chain(keys);
        using var http = new HttpClient(server, disposeHandler: false);

        CryptographicException refused = await Assert.ThrowsAsync<CryptographicException>(() => PdfTrustedLists.OpenEuAsync(http, Options(keys.A).WithMaxLotlPivots(1), TestContext.Current.CancellationToken));
        Assert.Contains("1 most recent", refused.Message, StringComparison.Ordinal);
        Assert.Equal([Lotl, Pivot(20)], server.Requested);

        // Exactly as deep as allowed is accepted.
        PdfTrustedList list = await PdfTrustedLists.OpenEuAsync(http, Options(keys.A).WithMaxLotlPivots(2), TestContext.Current.CancellationToken);
        Assert.Single(list.Services);
    }

    private static PdfTrustedListOptions Options(X509Certificate2 pinned) =>
        new PdfTrustedListOptions().WithLotlLocation(new Uri(Lotl)).WithLotlSigningCertificates(pinned);

    /// <summary>
    /// The certificates A (2019 journal), B and C rotated in by pivots 10 and 20, and the list's state after the 2026 journal: pivot 20 was
    /// published after it, pivot 10 before (the explanation's transition state, §5 and §8).
    /// </summary>
    private static TestListServer Chain(
        Keys keys,
        X509Certificate2? pivot20Signer = null,
        X509Certificate2? lotlSigner = null,
        string[]? lotlUris = null,
        long pivot20Sequence = 20,
        long lotlSequence = 25)
    {
        X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside test qualified CA");
        var server = new TestListServer();
        server.Documents[Be] = Bytes(Sign(Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, Year2020)])]), keys.BeSigner));
        TestPointer be = new(Be, "BE", [keys.BeSigner]);
        static TestPointer Self(X509Certificate2 signer) => new(Lotl, "EU", [signer], ListType: LotlType);

        server.Documents[Pivot(10)] = Bytes(Sign(Xml("EU", [], [Self(keys.B), be], type: LotlType, sequence: 10, schemeUris: [Pivot(10), OldJournal]), keys.A));
        server.Documents[Pivot(20)] = Bytes(Sign(Xml("EU", [], [Self(keys.C), be], type: LotlType, sequence: pivot20Sequence, schemeUris: [Pivot(20), NewJournal, Pivot(10), OldJournal]), pivot20Signer ?? keys.B));
        server.Documents[Lotl] = Bytes(Sign(Xml("EU", [], [Self(keys.C), be], type: LotlType, sequence: lotlSequence, schemeUris: lotlUris ?? [Pivot(20), NewJournal, Pivot(10), OldJournal, "https://lotl.broadside.test/legal-notice.html"]), lotlSigner ?? keys.C));
        return server;
    }

    private sealed class Keys : IDisposable
    {
        public X509Certificate2 A { get; } = ListSigner("CN=Broadside test LOTL signer A");

        public X509Certificate2 B { get; } = ListSigner("CN=Broadside test LOTL signer B");

        public X509Certificate2 C { get; } = ListSigner("CN=Broadside test LOTL signer C");

        public X509Certificate2 BeSigner { get; } = ListSigner("CN=Broadside test BE scheme operator");

        public void Dispose()
        {
            A.Dispose();
            B.Dispose();
            C.Dispose();
            BeSigner.Dispose();
        }
    }
}
