using System.Security.Cryptography.X509Certificates;

namespace Broadside.Signatures;

/// <summary>
/// What <see cref="PdfTrustedLists.OpenEuAsync"/> trusts and fetches: the certificates allowed to sign the list of trusted lists, where
/// that list is, and which territories' lists to follow.
/// </summary>
/// <remarks>
/// ETSI TS 119 612 (the list of trusted lists and its pointers). ISO 32000-2 §12.8.3.3.1 ("the policy of how to establish trusted
/// identity lists ... is up to the validation signature handler") and §12.8.3.4.
/// </remarks>
public sealed class PdfTrustedListOptions
{
    /// <summary>The European Commission's list of trusted lists.</summary>
    /// <remarks>ETSI TS 119 612, <c>TSLLocation</c>. ISO 32000-2 §12.8.3.4.</remarks>
    public static readonly Uri EuListOfTrustedListsLocation = new("https://ec.europa.eu/tools/lotl/eu-lotl.xml");

    private IReadOnlyList<X509Certificate2>? _lotlSigningCertificates;
    private IReadOnlyList<string>? _lotlSigningCertificateDigests;
    private IReadOnlyList<string>? _territories;
    private int _maxLotlPivots = 16;

    /// <summary>
    /// Gets or sets the certificates allowed to sign the list of trusted lists: those the European Commission publishes in the Official
    /// Journal of the European Union. This or <see cref="LotlSigningCertificateDigests"/> is required: no set is built in, because the
    /// Commission replaces them, and a stale pinned set would refuse every list. When neither is set (the default),
    /// <see cref="PdfTrustedLists.OpenEuAsync"/> throws.
    /// </summary>
    /// <remarks>ETSI TS 119 612 §5.3.13 (the list of trusted lists' signers "as published in the Official Journal") and Annex A.1, note 4. ISO 32000-2 §12.8.3.4.</remarks>
    public IReadOnlyList<X509Certificate2>? LotlSigningCertificates
    {
        get => _lotlSigningCertificates;
        set => _lotlSigningCertificates = value is null ? null : [.. value];
    }

    /// <summary>
    /// Gets or sets the SHA-256 digests (hexadecimal; spaces and colons are ignored) of the certificates allowed to sign the list of trusted
    /// lists, as the Official Journal of the European Union publishes them. The certificate itself is taken from the list's <c>KeyInfo</c>,
    /// where ETSI TS 119 612 §5.7.1 puts it, and used only when its digest is one of these. Pins add to
    /// <see cref="LotlSigningCertificates"/>; <see langword="null"/> (the default) for none.
    /// </summary>
    /// <remarks>
    /// ETSI TS 119 612 Annex A.1, note 4 (validate the list of trusted lists "once having verified that the digest of the LOTL scheme operator
    /// public key certificate ... maps one of the digests ... published in OJEU") and §5.7.1. ISO 32000-2 §12.8.3.4.
    /// </remarks>
    public IReadOnlyList<string>? LotlSigningCertificateDigests
    {
        get => _lotlSigningCertificateDigests;
        set => _lotlSigningCertificateDigests = value is null ? null : [.. value];
    }

    /// <summary>
    /// Gets or sets the territories whose lists are fetched, as ISO 3166-1 alpha-2 codes (<c>EL</c> for Greece) compared without regard
    /// to case; <see langword="null"/> (the default) for all.
    /// </summary>
    /// <remarks>ETSI TS 119 612, <c>SchemeTerritory</c>. ISO 32000-2 §12.8.3.4.</remarks>
    public IReadOnlyList<string>? Territories
    {
        get => _territories;
        set => _territories = value is null ? null : [.. value];
    }

    /// <summary>
    /// Gets or sets the most pivot lists <see cref="PdfTrustedLists.OpenEuAsync"/> fetches when the pinned certificates no longer sign the list
    /// of trusted lists; 16 by default, 0 to refuse the list instead. The European Commission rotates its signing certificates by publishing a
    /// "pivot" list of trusted lists that names the new ones and is signed with the old; the current list names its pivots, most recent first.
    /// They are followed back to one a pinned certificate signs, then forward: each must be signed by a certificate the previous one names,
    /// and the current list by one the last names. A break, a loop, or a chain longer than this refuses the list.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>
    /// Not in ETSI TS 119 612: the Commission's notice in OJ C, C/2026/1944 (15.4.2026), §2.1 and §2.2 (replacing OJ C 276, 16.8.2019, p. 1),
    /// and its "LOTL Pivot Mechanism Explanation" (https://ec.europa.eu/tools/lotl/pivot-lotl-explanation.html), §4 and §7.1.
    /// ISO 32000-2 §12.8.3.4.
    /// </remarks>
    public int MaxLotlPivots
    {
        get => _maxLotlPivots;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _maxLotlPivots = value;
        }
    }

    /// <summary>Gets or sets where the list of trusted lists is fetched from; <see cref="EuListOfTrustedListsLocation"/> by default.</summary>
    /// <remarks>ETSI TS 119 612, <c>TSLLocation</c>. ISO 32000-2 §12.8.3.4.</remarks>
    public Uri LotlLocation { get; set; } = EuListOfTrustedListsLocation;

    /// <summary>Sets <see cref="LotlSigningCertificates"/>.</summary>
    /// <param name="certificates">The certificates allowed to sign the list of trusted lists.</param>
    /// <returns>These options.</returns>
    /// <remarks>ETSI TS 119 612 §5.3.13. ISO 32000-2 §12.8.3.4.</remarks>
    public PdfTrustedListOptions WithLotlSigningCertificates(params IEnumerable<X509Certificate2> certificates)
    {
        LotlSigningCertificates = [.. certificates];
        return this;
    }

    /// <summary>Sets <see cref="LotlSigningCertificateDigests"/>.</summary>
    /// <param name="sha256Digests">The SHA-256 digests, in hexadecimal, of the certificates allowed to sign the list of trusted lists.</param>
    /// <returns>These options.</returns>
    /// <remarks>ETSI TS 119 612 Annex A.1, note 4. ISO 32000-2 §12.8.3.4.</remarks>
    public PdfTrustedListOptions WithLotlSigningCertificateDigests(params IEnumerable<string> sha256Digests)
    {
        LotlSigningCertificateDigests = [.. sha256Digests];
        return this;
    }

    /// <summary>Sets <see cref="Territories"/>.</summary>
    /// <param name="codes">The ISO 3166-1 alpha-2 codes of the territories to fetch.</param>
    /// <returns>These options.</returns>
    /// <remarks>ETSI TS 119 612, <c>SchemeTerritory</c>. ISO 32000-2 §12.8.3.4.</remarks>
    public PdfTrustedListOptions WithTerritories(params IEnumerable<string> codes)
    {
        Territories = [.. codes];
        return this;
    }

    /// <summary>Sets <see cref="MaxLotlPivots"/>.</summary>
    /// <param name="count">The most pivot lists fetched; 0 to follow none.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <remarks>The Commission's notice in OJ C, C/2026/1944, §2.2. ISO 32000-2 §12.8.3.4.</remarks>
    public PdfTrustedListOptions WithMaxLotlPivots(int count)
    {
        MaxLotlPivots = count;
        return this;
    }

    /// <summary>Sets <see cref="LotlLocation"/>.</summary>
    /// <param name="location">Where the list of trusted lists is fetched from.</param>
    /// <returns>These options.</returns>
    /// <remarks>ETSI TS 119 612, <c>TSLLocation</c>. ISO 32000-2 §12.8.3.4.</remarks>
    public PdfTrustedListOptions WithLotlLocation(Uri location)
    {
        ArgumentNullException.ThrowIfNull(location);
        LotlLocation = location;
        return this;
    }
}
