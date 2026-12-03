namespace Broadside.Signatures;

/// <summary>Wires the bundled EU list of trusted lists' signing-certificate anchors into <see cref="PdfTrustedListOptions"/>.</summary>
/// <remarks>ETSI TS 119 612 Annex A.1, note 4. ISO 32000-2 §12.8.3.4.</remarks>
public static class EuTrustTrustedListOptionsExtensions
{
    /// <summary>
    /// Pins the list of trusted lists' signers to the certificates the Official Journal of the European Union publishes
    /// (<see cref="PdfEuLotlAnchors.SigningCertificateDigests"/>, from notice <see cref="PdfEuLotlAnchors.NoticeReference"/>): adds their
    /// SHA-256 digests to <see cref="PdfTrustedListOptions.LotlSigningCertificateDigests"/>, keeping any digest already there, so a
    /// digest you pin yourself (from a newer notice) still counts. A later
    /// <see cref="PdfTrustedListOptions.WithLotlSigningCertificateDigests"/> replaces them.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <returns>These options.</returns>
    /// <remarks>
    /// ETSI TS 119 612 Annex A.1, note 4, and §5.3.13. ISO 32000-2 §12.8.3.4. The anchors are only as current as this package: when the
    /// Commission publishes a new notice, upgrade, or a list signed by a certificate only the new notice names is refused.
    /// </remarks>
    public static PdfTrustedListOptions UseEuLotlAnchors(this PdfTrustedListOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        IReadOnlyList<string> pinned = options.LotlSigningCertificateDigests ?? [];
        options.LotlSigningCertificateDigests = [.. pinned.Concat(PdfEuLotlAnchors.SigningCertificateDigests).Distinct(StringComparer.OrdinalIgnoreCase)];
        return options;
    }
}
