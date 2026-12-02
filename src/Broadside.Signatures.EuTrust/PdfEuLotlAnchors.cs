namespace Broadside.Signatures;

// The notice, its digests and the type's documentation are in PdfEuLotlAnchors.Notice.g.cs, which tools/EuLotlAnchors writes.
public static partial class PdfEuLotlAnchors
{
    /// <summary>Gets the Official Journal reference of the notice the digests come from, such as <c>C/2026/1944</c>.</summary>
    /// <remarks>ETSI TS 119 612 Annex A.1, note 4. ISO 32000-2 §12.8.3.4.</remarks>
    public static string NoticeReference => Reference;

    /// <summary>Gets the date the Official Journal published the notice.</summary>
    /// <remarks>ETSI TS 119 612 Annex A.1, note 4. ISO 32000-2 §12.8.3.4.</remarks>
    public static DateOnly NoticeDate { get; } = new(PublishedYear, PublishedMonth, PublishedDay);

    /// <summary>Gets the notice's address on EUR-Lex.</summary>
    /// <remarks>ETSI TS 119 612 Annex A.1, note 4, and §5.3.7 (the list of trusted lists' scheme information names it). ISO 32000-2 §12.8.3.4.</remarks>
    public static Uri NoticeLocation { get; } = new(Location);

    // Made on first use: static initializers of the partial declarations run in an order that depends on the files.
    /// <summary>
    /// Gets the SHA-256 digests, in lowercase hexadecimal, of the certificates the notice allows to sign the list of trusted lists, in the
    /// notice's order.
    /// </summary>
    /// <remarks>ETSI TS 119 612 Annex A.1, note 4, and §5.3.13. ISO 32000-2 §12.8.3.4.</remarks>
    public static IReadOnlyList<string> SigningCertificateDigests => field ??= Array.AsReadOnly(Digests);
}
