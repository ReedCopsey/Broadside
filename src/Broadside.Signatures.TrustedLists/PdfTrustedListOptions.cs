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
    private IReadOnlyList<string>? _territories;

    /// <summary>
    /// Gets or sets the certificates allowed to sign the list of trusted lists: those the European Commission publishes in the Official
    /// Journal of the European Union. Required: no set is built in, because the Commission replaces them, and a stale pinned set would
    /// refuse every list. <see langword="null"/> (the default) makes <see cref="PdfTrustedLists.OpenEuAsync"/> throw.
    /// </summary>
    /// <remarks>ETSI TS 119 612 (the list of trusted lists' signer). ISO 32000-2 §12.8.3.4.</remarks>
    public IReadOnlyList<X509Certificate2>? LotlSigningCertificates
    {
        get => _lotlSigningCertificates;
        set => _lotlSigningCertificates = value is null ? null : [.. value];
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

    /// <summary>Gets or sets where the list of trusted lists is fetched from; <see cref="EuListOfTrustedListsLocation"/> by default.</summary>
    /// <remarks>ETSI TS 119 612, <c>TSLLocation</c>. ISO 32000-2 §12.8.3.4.</remarks>
    public Uri LotlLocation { get; set; } = EuListOfTrustedListsLocation;

    /// <summary>Sets <see cref="LotlSigningCertificates"/>.</summary>
    /// <param name="certificates">The certificates allowed to sign the list of trusted lists.</param>
    /// <returns>These options.</returns>
    /// <remarks>ETSI TS 119 612. ISO 32000-2 §12.8.3.4.</remarks>
    public PdfTrustedListOptions WithLotlSigningCertificates(params IEnumerable<X509Certificate2> certificates)
    {
        LotlSigningCertificates = [.. certificates];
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
