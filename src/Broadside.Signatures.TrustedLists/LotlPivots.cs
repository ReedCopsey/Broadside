using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace Broadside.Signatures;

/// <summary>
/// Authenticates a list of trusted lists that the pinned certificates no longer sign, by following the pivot lists the European Commission
/// publishes when it changes the list's signing certificates or location. The list's <c>SchemeInformationURI</c> names the pivots, most
/// recent first. Going back from the most recent, pivots are fetched until one verifies with a pinned certificate. From that pivot forward,
/// each pivot must verify with the certificates its predecessor's <c>EU</c> pointer names, and the list must verify with the last pivot's.
/// The chain is refused on any break: a signature that does not verify, a pivot that does not name its own location first, a sequence number
/// that does not increase (a loop or a rollback), a location named twice, or more pivots than allowed.
/// </summary>
/// <remarks>
/// Not part of ETSI TS 119 612; this is the procedure of the Commission's notice "Information related to data on Member States' trusted lists"
/// (OJ C, C/2026/1944, 15.4.2026, §2.1 and §2.2, replacing OJ C 276, 16.8.2019, p. 1) and of its "LOTL Pivot Mechanism Explanation"
/// (https://ec.europa.eu/tools/lotl/pivot-lotl-explanation.html, §3, §4, §7.1 and §8). ETSI TS 119 612 §5.3.13 (the <c>OtherTSLPointer</c>
/// to the list of trusted lists gives its signing certificates) and §5.7.1. ISO 32000-2 §12.8.3.4.
/// </remarks>
internal static class LotlPivots
{
    private const string LotlTypeSuffix = "EUlistofthelists";

    /// <summary>
    /// Verifies <paramref name="lotl"/> through its pivots and returns one step per pivot used, for <see cref="PdfTrustedList.Problems"/>.
    /// </summary>
    /// <param name="lotl">The list of trusted lists, which did not verify with <paramref name="pinned"/>.</param>
    /// <param name="pinned">The pinned signers.</param>
    /// <param name="maxPivots">The most pivots fetched.</param>
    /// <param name="fetch">Fetches a pivot.</param>
    /// <param name="direct">Why the list did not verify with the pinned signers.</param>
    /// <param name="cancellationToken">Cancels the fetches.</param>
    /// <exception cref="CryptographicException">The chain of pivots does not authenticate the list.</exception>
    /// <exception cref="InvalidDataException">The list of trusted lists is not a trusted list.</exception>
    public static async Task<List<PdfTrustedListProblem>> AuthenticateAsync(
        XmlDocument lotl,
        TrustedListSigners pinned,
        int maxPivots,
        Func<Uri, CancellationToken, Task<Stream>> fetch,
        CryptographicException direct,
        CancellationToken cancellationToken)
    {
        // Unverified: only its pivot locations are used, to find lists that are each verified before anything in them is trusted.
        TrustedListDocument current = TrustedListDocument.Read(lotl);
        List<Uri> locations = Locations(current.SchemeInformationUris, direct);
        if (locations.Count == 0)
        {
            throw new CryptographicException($"{direct.Message} It names no pivot list of trusted lists to follow.", direct);
        }

        // Back from the most recent pivot until one is signed by a pinned certificate.
        var pivots = new List<XmlDocument>();
        int anchor = -1;
        for (int index = 0; index < locations.Count && anchor < 0; index++)
        {
            if (index == maxPivots)
            {
                throw new CryptographicException($"The list of trusted lists does not verify with the pinned certificates, and no pivot among the {maxPivots} most recent is signed by one; pin the certificates of the latest Official Journal publication.", direct);
            }

            XmlDocument pivot = await FetchAsync(fetch, locations[index], cancellationToken).ConfigureAwait(false);
            pivots.Add(pivot);
            if (Verifies(pivot, pinned))
            {
                anchor = index;
            }
        }

        if (anchor < 0)
        {
            throw new CryptographicException("The list of trusted lists does not verify with the pinned certificates, and none of its pivots is signed by one; pin the certificates of the latest Official Journal publication.", direct);
        }

        // Forward, oldest first: each pivot names the certificates that sign the next.
        var steps = new List<PdfTrustedListProblem>();
        TrustedListSigners signers = pinned;
        long previous = long.MinValue;
        for (int index = anchor; index >= 0; index--)
        {
            Uri location = locations[index];
            if (index != anchor)
            {
                try
                {
                    TrustedListSignature.Verify(pivots[index], signers);
                }
                catch (CryptographicException exception)
                {
                    throw new CryptographicException($"The chain of pivot lists is broken: the pivot at '{location}' is not signed by a certificate the previous pivot names. {exception.Message}", exception);
                }
            }

            TrustedListDocument pivot = Read(pivots[index], location);
            if (!pivot.TerritoryCode.Equals("EU", StringComparison.OrdinalIgnoreCase) || !pivot.ListType.EndsWith(LotlTypeSuffix, StringComparison.OrdinalIgnoreCase))
            {
                throw new CryptographicException($"The pivot at '{location}' is not a list of trusted lists.");
            }

            // Explanation §7.1: a pivot's first SchemeInformationURI entry locates the pivot itself.
            if (Locations(pivot.SchemeInformationUris, null) is not [Uri self, ..] || self != location)
            {
                throw new CryptographicException($"The pivot at '{location}' does not name its own location first; it may be another list served in its place.");
            }

            previous = Next(previous, pivot.SequenceNumber, location.ToString());
            List<X509Certificate2> certificates = SigningCertificates(pivot);
            if (certificates.Count == 0)
            {
                throw new CryptographicException($"The pivot at '{location}' names no certificate for the list of trusted lists.");
            }

            signers = TrustedListSigners.Of(certificates);
            steps.Add(new PdfTrustedListProblem("EU", string.Create(CultureInfo.InvariantCulture,
                $"The list of trusted lists' signing certificates were followed through the pivot at '{location}' (sequence number {pivot.SequenceNumber}), signed by {(index == anchor ? "a pinned certificate" : "a certificate the previous pivot names")}; it names {certificates.Count} signing certificates.")));
        }

        try
        {
            TrustedListSignature.Verify(lotl, signers);
        }
        catch (CryptographicException exception)
        {
            throw new CryptographicException($"The chain of pivot lists is broken: the list of trusted lists is not signed by a certificate the most recent pivot names. {exception.Message}", exception);
        }

        _ = Next(previous, current.SequenceNumber, "the list of trusted lists");
        steps.Add(new PdfTrustedListProblem("EU", string.Create(CultureInfo.InvariantCulture,
            $"The list of trusted lists was verified with certificates announced by {anchor + 1} pivot list(s), not the pinned ones; pin the certificates of the latest Official Journal publication.")));
        return steps;
    }

    /// <summary>The pivot locations among <c>SchemeInformationURI</c> values: absolute http or https addresses ending in <c>.xml</c>, in order.</summary>
    private static List<Uri> Locations(List<string> uris, CryptographicException? direct)
    {
        var locations = new List<Uri>();
        foreach (string uri in uris)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? location) || (location.Scheme != Uri.UriSchemeHttps && location.Scheme != Uri.UriSchemeHttp)
                || !location.AbsolutePath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                // Official Journal publications and legal notices: the explanation's states (§5) skip them.
                continue;
            }

            if (locations.Contains(location))
            {
                throw new CryptographicException($"The list of trusted lists names the pivot '{location}' more than once: the chain of pivots loops.", direct);
            }

            locations.Add(location);
        }

        return locations;
    }

    /// <summary>The certificates the pivot's <c>OtherTSLPointer</c> to the list of trusted lists (territory <c>EU</c>) gives.</summary>
    private static List<X509Certificate2> SigningCertificates(TrustedListDocument pivot)
    {
        var certificates = new List<X509Certificate2>();
        foreach (TrustedListPointer pointer in pivot.Pointers)
        {
            if (pointer.TerritoryCode.Equals("EU", StringComparison.OrdinalIgnoreCase) && pointer.ListType.EndsWith(LotlTypeSuffix, StringComparison.OrdinalIgnoreCase))
            {
                certificates.AddRange(pointer.Certificates);
            }
        }

        return certificates;
    }

    /// <summary>Refuses a sequence number that is missing or does not increase: the chain loops or rolls back.</summary>
    private static long Next(long previous, long? sequence, string what)
    {
        if (sequence is not { } value || value <= previous)
        {
            throw new CryptographicException($"The sequence number of {what} ({sequence?.ToString(CultureInfo.InvariantCulture) ?? "missing"}) does not follow the previous pivot's ({previous.ToString(CultureInfo.InvariantCulture)}): the chain of pivots loops or rolls back.");
        }

        return value;
    }

    private static bool Verifies(XmlDocument document, TrustedListSigners signers)
    {
        try
        {
            TrustedListSignature.Verify(document, signers);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static TrustedListDocument Read(XmlDocument document, Uri location)
    {
        try
        {
            return TrustedListDocument.Read(document);
        }
        catch (InvalidDataException exception)
        {
            throw new CryptographicException($"The pivot at '{location}' cannot be read: {exception.Message}", exception);
        }
    }

    private static async Task<XmlDocument> FetchAsync(Func<Uri, CancellationToken, Task<Stream>> fetch, Uri location, CancellationToken cancellationToken)
    {
        try
        {
            using Stream stream = await fetch(location, cancellationToken).ConfigureAwait(false);
            return TrustedListDocument.LoadXml(stream);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or IOException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new CryptographicException($"The pivot list at '{location}' cannot be fetched or read: {exception.Message}", exception);
        }
    }
}
