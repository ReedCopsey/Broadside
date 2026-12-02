using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace Broadside.Signatures;

/// <summary>
/// Reads ETSI TS 119 612 trusted lists after verifying their XML signatures: one list from a stream (offline), or the European
/// Commission's list of trusted lists and the member states' lists it points to, fetched through an <see cref="HttpClient"/> the caller
/// passes. Nothing is fetched unless <see cref="OpenEuAsync"/> is called. The result goes on
/// <see cref="PdfSignatureValidationOptions.TrustedList"/>; save it with <see cref="PdfTrustedList.Save"/> to validate offline later.
/// </summary>
/// <remarks>
/// ETSI TS 119 612 (trusted lists); ETSI EN 319 132-1 and the W3C XML Signature recommendation (RFC 3275) for the lists' signatures.
/// ISO 32000-2 §12.8.3.3.1 and §12.8.3.4.
/// </remarks>
public static class PdfTrustedLists
{
    private const string XmlMimeType = "application/vnd.etsi.tsl+xml";
    private const int MaxPointers = 128;

    /// <summary>
    /// Verifies and reads one trusted list: its enveloped XML signature must verify with one of <paramref name="signingCertificates"/>
    /// (certificates the list's <c>KeyInfo</c> offers are not trusted). Malformed services are skipped and reported in
    /// <see cref="PdfTrustedList.Problems"/>.
    /// </summary>
    /// <param name="tsl">The list's XML.</param>
    /// <param name="signingCertificates">The certificates allowed to sign it: those the list of trusted lists publishes for its territory.</param>
    /// <returns>The list.</returns>
    /// <exception cref="CryptographicException">The signature is missing, does not verify with an allowed certificate, or has a shape signature wrapping uses.</exception>
    /// <exception cref="InvalidDataException">The stream is not well-formed XML or not a trusted list.</exception>
    /// <remarks>ETSI TS 119 612; RFC 3275. ISO 32000-2 §12.8.3.4.</remarks>
    public static PdfTrustedList OpenSigned(Stream tsl, IReadOnlyList<X509Certificate2> signingCertificates)
    {
        ArgumentNullException.ThrowIfNull(tsl);
        ArgumentNullException.ThrowIfNull(signingCertificates);
        TrustedListDocument list = OpenVerified(tsl, TrustedListSigners.Of(signingCertificates));
        return new PdfTrustedList(list.TerritoryCode, list.IssuedAt, list.NextUpdate, list.Services, list.Problems);
    }

    /// <summary>
    /// Verifies and reads one trusted list whose signer is pinned by certificate or by the SHA-256 digest of its certificate, as the Official
    /// Journal of the European Union publishes those of the list of trusted lists. A certificate pinned by digest is taken from the list's
    /// <c>KeyInfo</c>; any other certificate there is not trusted.
    /// </summary>
    /// <param name="tsl">The list's XML.</param>
    /// <param name="signingCertificates">The certificates allowed to sign it.</param>
    /// <param name="signingCertificateDigests">The SHA-256 digests (hexadecimal; spaces and colons are ignored) of further certificates allowed to sign it.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentException">A digest is not 32 bytes of hexadecimal.</exception>
    /// <exception cref="CryptographicException">The signature is missing, does not verify with an allowed certificate, or has a shape signature wrapping uses.</exception>
    /// <exception cref="InvalidDataException">The stream is not well-formed XML or not a trusted list.</exception>
    /// <remarks>ETSI TS 119 612 §5.7.1 and Annex A.1, note 4. ISO 32000-2 §12.8.3.4.</remarks>
    public static PdfTrustedList OpenSigned(Stream tsl, IReadOnlyList<X509Certificate2> signingCertificates, IReadOnlyList<string> signingCertificateDigests)
    {
        ArgumentNullException.ThrowIfNull(tsl);
        ArgumentNullException.ThrowIfNull(signingCertificates);
        ArgumentNullException.ThrowIfNull(signingCertificateDigests);
        TrustedListDocument list = OpenVerified(tsl, new TrustedListSigners(signingCertificates, Digests(signingCertificateDigests, nameof(signingCertificateDigests))));
        return new PdfTrustedList(list.TerritoryCode, list.IssuedAt, list.NextUpdate, list.Services, list.Problems);
    }

    /// <summary>
    /// Fetches the list of trusted lists from <see cref="PdfTrustedListOptions.LotlLocation"/>, verifies it with
    /// <see cref="PdfTrustedListOptions.LotlSigningCertificates"/>, then fetches each XML trusted list it points to (of
    /// <see cref="PdfTrustedListOptions.Territories"/>) and verifies it with the certificates the list of trusted lists publishes for that
    /// territory. When the pinned certificates no longer sign the list of trusted lists because the European Commission has rotated them, the
    /// pivot lists it names are followed back to one a pinned certificate signs, and each step is reported in
    /// <see cref="PdfTrustedList.Problems"/>. A territory whose list cannot be fetched, read or verified is skipped and reported in <see cref="PdfTrustedList.Problems"/>;
    /// pointers to lists in PDF are skipped.
    /// </summary>
    /// <param name="httpClient">The client the lists are fetched through.</param>
    /// <param name="options">
    /// The options; <see cref="PdfTrustedListOptions.LotlSigningCertificates"/> or <see cref="PdfTrustedListOptions.LotlSigningCertificateDigests"/>
    /// is required.
    /// </param>
    /// <param name="cancellationToken">Cancels the fetches.</param>
    /// <returns>The services of every list read, with the territory <c>EU</c>, the list of trusted lists' issue time and the earliest next update.</returns>
    /// <exception cref="ArgumentException">
    /// Neither <see cref="PdfTrustedListOptions.LotlSigningCertificates"/> nor <see cref="PdfTrustedListOptions.LotlSigningCertificateDigests"/>
    /// is set, or a digest is not 32 bytes of hexadecimal.
    /// </exception>
    /// <exception cref="CryptographicException">
    /// The list of trusted lists' signature does not verify with the pinned certificates, nor through an unbroken chain of its pivot lists
    /// (see <see cref="PdfTrustedListOptions.MaxLotlPivots"/>): nothing it points to can be trusted.
    /// </exception>
    /// <exception cref="InvalidDataException">The list of trusted lists is not well-formed XML or not a trusted list.</exception>
    /// <exception cref="HttpRequestException">The list of trusted lists cannot be fetched.</exception>
    /// <remarks>
    /// ETSI TS 119 612 §5.3.13 (<c>PointersToOtherTSL</c>: one of a pointer's digital identities authenticates the list pointed to), §5.7.1,
    /// and Annex A.1, note 4 (the procedure); RFC 3275. Pivot lists: the Commission's notice in OJ C, C/2026/1944 (15.4.2026), §2.1 and §2.2,
    /// and its "LOTL Pivot Mechanism Explanation", §7.1. ISO 32000-2 §12.8.3.4.
    /// </remarks>
    public static async Task<PdfTrustedList> OpenEuAsync(HttpClient httpClient, PdfTrustedListOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        options ??= new PdfTrustedListOptions();
        IReadOnlyList<X509Certificate2> pinnedCertificates = options.LotlSigningCertificates ?? [];
        List<byte[]> pinnedDigests = Digests(options.LotlSigningCertificateDigests ?? [], nameof(options));
        if (pinnedCertificates.Count == 0 && pinnedDigests.Count == 0)
        {
            throw new ArgumentException("LotlSigningCertificates or LotlSigningCertificateDigests must pin the certificates the European Commission publishes for the list of trusted lists.", nameof(options));
        }

        var lotlSigners = new TrustedListSigners(pinnedCertificates, pinnedDigests);

        XmlDocument lotlXml;
        using (Stream stream = await FetchAsync(httpClient, options.LotlLocation, cancellationToken).ConfigureAwait(false))
        {
            lotlXml = TrustedListDocument.LoadXml(stream);
        }

        List<PdfTrustedListProblem> pivotSteps = [];
        try
        {
            TrustedListSignature.Verify(lotlXml, lotlSigners);
        }
        catch (CryptographicException direct) when (options.MaxLotlPivots > 0)
        {
            // The Commission may have rotated its signing certificates since they were pinned: follow its pivot lists.
            pivotSteps = await LotlPivots.AuthenticateAsync(lotlXml, lotlSigners, options.MaxLotlPivots, (location, token) => FetchAsync(httpClient, location, token), direct, cancellationToken).ConfigureAwait(false);
        }

        TrustedListDocument lotl = TrustedListDocument.Read(lotlXml);
        var problems = new List<PdfTrustedListProblem>(pivotSteps);
        problems.AddRange(lotl.Problems);
        DateTimeOffset? nextUpdate = lotl.NextUpdate;
        HashSet<string>? territories = options.Territories is { } codes ? new(codes, StringComparer.OrdinalIgnoreCase) : null;
        var pointers = lotl.Pointers
            .Where(pointer => !pointer.ListType.EndsWith("EUlistofthelists", StringComparison.OrdinalIgnoreCase))
            .Where(pointer => territories is null || territories.Contains(pointer.TerritoryCode))
            .Take(MaxPointers)
            .ToList();
        Task<Fetched>[] fetches = [.. pointers.Select(pointer => FetchListAsync(httpClient, pointer, cancellationToken))];
        Fetched[] lists = await Task.WhenAll(fetches).ConfigureAwait(false);

        var services = new List<PdfTrustService>();
        foreach (Fetched fetched in lists)
        {
            problems.AddRange(fetched.Problems);
            if (fetched.List is { } list)
            {
                services.AddRange(list.Services);
                if (list.NextUpdate is { } next && (nextUpdate is null || next < nextUpdate))
                {
                    nextUpdate = next;
                }
            }
        }

        return new PdfTrustedList(lotl.TerritoryCode, lotl.IssuedAt, nextUpdate, services, problems);
    }

    /// <summary>Loads, verifies and reads a list.</summary>
    internal static TrustedListDocument OpenVerified(Stream stream, TrustedListSigners signers)
    {
        XmlDocument xml = TrustedListDocument.LoadXml(stream);
        TrustedListSignature.Verify(xml, signers);
        return TrustedListDocument.Read(xml);
    }

    /// <summary>Fetches, verifies and reads the list one pointer names; problems instead of exceptions.</summary>
    private static async Task<Fetched> FetchListAsync(HttpClient httpClient, TrustedListPointer pointer, CancellationToken cancellationToken)
    {
        string territory = pointer.TerritoryCode;
        bool xml = pointer.MimeType.Length > 0
            ? pointer.MimeType.Equals(XmlMimeType, StringComparison.OrdinalIgnoreCase) || pointer.MimeType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
            : !pointer.Location.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
        if (!xml)
        {
            return new Fetched(null, []);
        }

        if (pointer.Certificates.Count == 0)
        {
            return new Fetched(null, [new(territory, "The list of trusted lists gives no certificate for this territory's list; it is skipped.")]);
        }

        if (!Uri.TryCreate(pointer.Location, UriKind.Absolute, out Uri? location) || (location.Scheme != Uri.UriSchemeHttps && location.Scheme != Uri.UriSchemeHttp))
        {
            return new Fetched(null, [new(territory, $"The list's location '{pointer.Location}' is not an http or https address; it is skipped.")]);
        }

        try
        {
            using Stream stream = await FetchAsync(httpClient, location, cancellationToken).ConfigureAwait(false);
            TrustedListDocument list = OpenVerified(stream, TrustedListSigners.Of(pointer.Certificates));
            if (!string.Equals(list.TerritoryCode, territory, StringComparison.OrdinalIgnoreCase))
            {
                return new Fetched(null, [new(territory, $"The list at '{location}' is for the territory '{list.TerritoryCode}', not the one pointed to; it is skipped.")]);
            }

            return new Fetched(list, list.Problems);
        }
        catch (Exception exception) when (exception is HttpRequestException or CryptographicException or InvalidDataException or IOException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new Fetched(null, [new(territory, $"The list at '{location}' was not used: {exception.Message}")]);
        }
    }

    /// <summary>Fetches a document into memory, refusing one larger than <see cref="TrustedListDocument.MaxBytes"/>.</summary>
    private static async Task<Stream> FetchAsync(HttpClient httpClient, Uri location, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await httpClient.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > TrustedListDocument.MaxBytes)
        {
            throw new InvalidDataException($"The list at '{location}' is larger than {TrustedListDocument.MaxBytes} bytes.");
        }

        var buffer = new MemoryStream();
        Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            byte[] chunk = new byte[81920];
            int read;
            while ((read = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > TrustedListDocument.MaxBytes)
                {
                    throw new InvalidDataException($"The list at '{location}' is larger than {TrustedListDocument.MaxBytes} bytes.");
                }

                buffer.Write(chunk.AsSpan(0, read));
            }
        }

        buffer.Position = 0;
        return buffer;
    }

    /// <summary>Decodes hexadecimal SHA-256 digests, ignoring spaces and colons.</summary>
    private static List<byte[]> Digests(IReadOnlyList<string> hex, string parameter)
    {
        var digests = new List<byte[]>(hex.Count);
        foreach (string text in hex)
        {
            string compact = string.Concat((text ?? "").Where(static c => c is not (' ' or ':')));
            byte[] digest;
            try
            {
                digest = Convert.FromHexString(compact);
            }
            catch (FormatException)
            {
                digest = [];
            }

            if (digest.Length != 32)
            {
                throw new ArgumentException($"'{text}' is not a SHA-256 digest in hexadecimal.", parameter);
            }

            digests.Add(digest);
        }

        return digests;
    }

    private sealed record Fetched(TrustedListDocument? List, IReadOnlyList<PdfTrustedListProblem> Problems);
}
