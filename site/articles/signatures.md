---
title: "Signatures"
---

# Signatures

This guide signs documents at each PAdES baseline level, adds timestamps and long-term validation data, signs with a key held elsewhere, and validates signatures. The code comes from the [`Signatures`](https://github.com/michaelstonis/Broadside/tree/main/samples/guides/Signatures) sample; CI builds and runs it on every change, checks its files with `qpdf --check`, and verifies the signed ones with poppler's `pdfsig`.

**Nothing in the library goes to the network on its own.** Every option that needs a time-stamping authority or revocation data takes an `HttpClient` you supply, so your application decides about proxies, timeouts, retries and logging. The sample's certification and time-stamping authorities run inside its own process ([`InProcessServices.cs`](https://github.com/michaelstonis/Broadside/blob/main/samples/guides/Signatures/InProcessServices.cs)), behind the `HttpClient` it passes, so it never touches the network either.

| Feature | Minimum PDF version |
|---|---|
| A signature field and a byte-range signature (`adbe.pkcs7.detached`) | 1.3 |
| An RSA key over 1024 bits, a certification signature, a field lock | 1.5 |
| A SHA-256 digest, a signature time-stamp | 1.6 |
| A PAdES signature (`ETSI.CAdES.detached`), an ECDSA key, a document timestamp, a document security store | 2.0 |

A signature is written as an incremental update, after the document's bytes: signing never changes what is already in the file, so earlier signatures stay valid.

## Signing (PAdES B-B)

`Sign` writes the document and its signature to a stream. `PdfCertificateSigner` signs with a certificate's private key (RSA or ECDSA), and embeds the chain you give it. `PdfSignatureSubFilter.EtsiCadesDetached` makes a PAdES signature; `AdobePkcs7Detached`, the default, suits readers older than PDF 2.0. `WithAppearance` draws the signature on a page; without it the signature is invisible.

<!-- snippet: samples/guides/Signatures/Program.cs#sign -->
```csharp
using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
var signer = new PdfCertificateSigner(certificate, [root]); // the certificate with its private key, and its chain
PdfSignatureOptions options = new PdfSignatureOptions()
    .WithSubFilter(PdfSignatureSubFilter.EtsiCadesDetached) // PAdES; AdobePkcs7Detached for readers older than PDF 2.0
    .WithReason("Approved")
    .WithLocation("London")
    .WithAppearance(new PdfSignatureAppearance(pageIndex: 0, new PdfRectangle(72, 600, 272, 650)).WithText("Approved by Ada Lovelace"));

using FileStream output = File.Create("signed-b-b.pdf");
document.Sign(output, signer, options); // writes the document and the signature as an incremental update
```
<!-- endsnippet -->

`WithCertification` makes a certification signature, which says what later changes are allowed, and `WithFieldLock` locks form fields when the signature is applied.

### Creating a test digital ID

Signing needs a certificate with its private key. To try signing, for tests, or for documents signed and checked within your own organization, `PdfDigitalId.CreateSelfSigned` makes one: a certificate for document signing (key usage `digitalSignature` and `nonRepudiation`, Adobe's document-signing extended key usage) with a new RSA or ECDSA key. `SavePfx` saves it as a PKCS #12 file encrypted with AES-256 under the password you give; Broadside never keeps or logs the password, and a `null` password leaves the key readable by anyone who gets the file.

<!-- snippet: samples/guides/Signatures/Program.cs#digital-id -->
```csharp
// A self-signed ID for trying out signing and for documents checked within your own organization: no one else trusts it.
using X509Certificate2 id = PdfDigitalId.CreateSelfSigned(new PdfDigitalIdOptions()
    .WithCommonName("Ada Lovelace")
    .WithOrganization("Analytical Engines Ltd")
    .WithEmail("ada@example.com")
    .WithCountryCode("GB")); // an RSA 3072 key, valid for five years; WithKeyType and WithValidity change both

string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)); // in an application: a password the user chose
using (FileStream pfx = File.Create("ada-lovelace.pfx"))
{
    PdfDigitalId.SavePfx(id, pfx, password); // PKCS #12, AES-256
}

using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
using (FileStream output = File.Create("signed-digital-id.pdf"))
{
    document.Sign(output, new PdfCertificateSigner(id));
}

// Valid only for a validator that trusts the ID; without it the path is untrusted (ChainUntrusted).
using PdfDocument signed = PdfDocument.Open("signed-digital-id.pdf");
PdfSignatureValidation validation = signed.ValidateSignatures(new PdfSignatureValidationOptions().WithTrustAnchors(id))[0];
```
<!-- endsnippet -->

A self-signed ID is trusted by no one but you. `ValidateSignatures` reports its signatures with a `ChainUntrusted` problem unless the certificate is one of your `WithTrustAnchors`, and other readers show the signer as unknown until their user trusts the certificate. Sign documents that others must trust with a certificate a certificate authority issued. The browser cannot create or export IDs: .NET on WebAssembly has no X.509 support. In a viewer, an app can create an ID in its `CertificateRequested` handler and pass a `PdfCertificateSigner` for it.

## Timestamps (PAdES B-T)

A time-stamp from a trusted authority proves the signature existed at that time, which a validator uses instead of the signer's own clock. `PdfTimestampClient` speaks RFC 3161 through the `HttpClient` you give it:

<!-- snippet: samples/guides/Signatures/Program.cs#timestamp -->
```csharp
using PdfDocument document = PdfDocument.Open("text-standard14.pdf");
var timestamps = new PdfTimestampClient(http, InProcessServices.TimestampAddress); // the client is injected, never created
PdfSignatureOptions options = new PdfSignatureOptions()
    .WithSubFilter(PdfSignatureSubFilter.EtsiCadesDetached)
    .WithTimestampClient(timestamps); // PAdES B-T: a trusted time on the signature

using FileStream output = File.Create("signed-b-t.pdf");
document.Sign(output, new PdfCertificateSigner(certificate, [root]), options);
```
<!-- endsnippet -->

## Long-term validation (PAdES B-LT)

A signature can only be checked while its certificates and their revocation status can be found. `AddValidationData` gathers them now (the chains, CRLs and OCSP responses for the signer and the time-stamp authority) and stores them in the document's security store in an incremental update, so the file can be validated later without the network. Revocation data comes from the responses you pass in `WithOcspResponses` and `WithCertificateRevocationLists`, and is fetched only when `UseOnlineRevocation` gives a client:

<!-- snippet: samples/guides/Signatures/Program.cs#ltv -->
```csharp
// PAdES B-LT: the certificates and revocation data every signature needs, in a document security store, so the file can be
// validated later without the network. Revocation data is fetched through the client given, and only through it.
using PdfDocument document = PdfDocument.Open("signed-b-t.pdf");
PdfSignatureValidationOptions options = new PdfSignatureValidationOptions()
    .WithTrustAnchors(root)
    .UseOnlineRevocation(http);

using FileStream output = File.Create("signed-b-lt.pdf");
document.AddValidationData(output, options);
```
<!-- endsnippet -->

## Archiving (PAdES B-LTA)

A document timestamp covers the whole file, validation data included, and keeps it verifiable after the signer's certificate expires. Add another, with new validation data, before the last timestamp's certificate expires:

<!-- snippet: samples/guides/Signatures/Program.cs#archive -->
```csharp
// PAdES B-LTA: a document timestamp over everything, the validation data included. Repeat it before the timestamp's own
// certificate expires to keep the file verifiable.
using PdfDocument document = PdfDocument.Open("signed-b-lt.pdf");
using FileStream output = File.Create("signed-b-lta.pdf");
document.Timestamp(output, new PdfTimestampClient(http, InProcessServices.TimestampAddress));
```
<!-- endsnippet -->

## External signers

When the private key is in a hardware token, a smart card, a cloud key service or a signing server, implement `IPdfSigner`. The library computes the digest of what is signed and calls `SignDigest` (from `Sign`) or `SignDigestAsync` (from `SignAsync`); you send the digest to the key and return the raw signature value. The private key never has to be in the process:

<!-- snippet: samples/guides/Signatures/Program.cs#external-signer-class -->
```csharp
/// <summary>A signer whose private key is somewhere else: a hardware token, a cloud key service or a signing server.</summary>
internal sealed class RemoteSigner(X509Certificate2 certificate, IReadOnlyList<X509Certificate2> chain, RSA remoteKey) : IPdfSigner
{
    public X509Certificate2 Certificate => certificate;

    public IReadOnlyList<X509Certificate2> CertificateChain => chain;

    // Called by Sign. Send the digest to the service and return the raw signature value it computes.
    public byte[] SignDigest(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm) =>
        remoteKey.SignHash(digest.ToArray(), digestAlgorithm, RSASignaturePadding.Pkcs1);

    // Called by SignAsync: await the service here instead of blocking a thread.
    public async ValueTask<byte[]> SignDigestAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName digestAlgorithm, CancellationToken cancellationToken)
    {
        await Task.Yield(); // stands in for the round trip to the service
        return SignDigest(digest.Span, digestAlgorithm);
    }
}
```
<!-- endsnippet -->

<!-- snippet: samples/guides/Signatures/Program.cs#external-signer -->
```csharp
using PdfDocument document = await PdfDocument.OpenAsync("text-standard14.pdf");
var signer = new RemoteSigner(publicOnly, [root], remoteKey);
await using FileStream output = File.Create("signed-external.pdf");
await document.SignAsync(output, signer, new PdfSignatureOptions().WithSubFilter(PdfSignatureSubFilter.EtsiCadesDetached));
```
<!-- endsnippet -->

For an RSA key, `RsaSignaturePadding` chooses PKCS #1 v1.5 (the default) or PSS; an ECDSA signer returns the DER-encoded signature value, or `r` and `s` concatenated (what PKCS #11 tokens and Azure Key Vault return).

### Remote signing services (CSC API)

`PdfCscSigner` is a ready-made signer for remote signing services that implement the [Cloud Signature Consortium API](https://cloudsignatureconsortium.org/wp-content/uploads/2023/04/csc-api-v2.0.0.2.pdf) v2, the interface of eIDAS remote qualified signature creation devices. It uses only the `HttpClient` you give it. `CreateAsync` reads the credential's certificate chain and key algorithms (`credentials/info`). Each digest is then signed by `signatures/signHash`, RSA PKCS #1 v1.5, RSASSA-PSS or ECDSA, after `credentials/authorize` when the credential needs Signature Activation Data:

<!-- snippet: samples/guides/Signatures/Program.cs#csc -->
```csharp
// A remote signing service that speaks the Cloud Signature Consortium API v2 (eIDAS remote qualified signatures). Your app
// obtains the OAuth access token; the signer reads the credential's certificates and signs each digest through the service.
PdfCscAuthorization authorization = PdfCscAuthorization.FromAccessToken(InProcessServices.CscAccessToken)
    .WithAuthenticationData((hash, cancellationToken) =>
        // Called once per hash: ask the user for the PIN (and the one-time password, if the credential needs one).
        ValueTask.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["PIN"] = InProcessServices.CscPin }));
PdfCscSigner signer = await PdfCscSigner.CreateAsync(
    http, InProcessServices.CscAddress, InProcessServices.CscCredentialId, authorization);

using PdfDocument document = await PdfDocument.OpenAsync("text-standard14.pdf");
await using FileStream output = File.Create("signed-csc.pdf");
await document.SignAsync(output, signer, new PdfSignatureOptions().WithSubFilter(PdfSignatureSubFilter.EtsiCadesDetached));
```
<!-- endsnippet -->

- Your app obtains the OAuth access token; the library runs no OAuth flow.
- A credential with explicit authorization gets one `credentials/authorize` per hash. `WithAuthenticationData` supplies the PIN or one-time password for that request. When your app obtains the SAD another way (a push to the user's phone, a credential-scoped OAuth code flow), return it from `WithCredentialAuthorization` instead. Either callback is called once per hash, which is what a SCAL 2 credential requires.
- Every signature value the service returns is checked against the certificate for the digest and algorithm sent. A value made over another digest or with another hash algorithm is refused.
- Errors, including an access token that expires mid-sign (HTTP 401), surface as `PdfCscException` with the service's `error` and `error_description`. Nothing is retried, and nothing is written.
- The signer is asynchronous only: sign with `SignAsync`.

### Cloud keys and hardware tokens

The Azure Key Vault, AWS KMS and PKCS #11 signers need their vendors' SDKs. The core package depends only on the .NET libraries, so these signers are maintained samples to copy into your app rather than packages. Each signs a precomputed digest. The signatures sample runs each one only when its environment variables name a real key:

- [`AzureKeyVaultSigner`](https://github.com/michaelstonis/Broadside/blob/main/samples/guides/Signatures/ExternalSigners/AzureKeyVaultSigner.cs) calls `CryptographyClient.SignAsync` with RS256 to RS512, PS256 to PS512, or ES256 to ES512 (`BROADSIDE_AZURE_KEY_ID`, `BROADSIDE_AZURE_CERTIFICATES`).
- [`AwsKmsSigner`](https://github.com/michaelstonis/Broadside/blob/main/samples/guides/Signatures/ExternalSigners/AwsKmsSigner.cs) calls `SignAsync` with `MessageType.DIGEST` (`BROADSIDE_AWS_KMS_KEY_ID`, `BROADSIDE_AWS_KMS_CERTIFICATES`).
- [`Pkcs11Signer`](https://github.com/michaelstonis/Broadside/blob/main/samples/guides/Signatures/ExternalSigners/Pkcs11Signer.cs) calls `C_Sign` through Pkcs11Interop. It uses `CKM_RSA_PKCS` over the digest's `DigestInfo`, or `CKM_ECDSA` (`BROADSIDE_PKCS11_MODULE`, `BROADSIDE_PKCS11_PIN`, `BROADSIDE_PKCS11_LABEL`).

<!-- snippet: samples/guides/Signatures/Program.cs#azure-key-vault -->
```csharp
var key = new CryptographyClient(new Uri(azureKey), new DefaultAzureCredential());
var signer = new AzureKeyVaultSigner(key, certificate, chain);
using PdfDocument document = await PdfDocument.OpenAsync("text-standard14.pdf");
await using (FileStream output = File.Create("signed-azure-key-vault.pdf"))
{
    await document.SignAsync(output, signer, new PdfSignatureOptions().WithSubFilter(PdfSignatureSubFilter.EtsiCadesDetached));
}
```
<!-- endsnippet -->

## Deferred signing

Some signing services answer minutes or days later, in another process: a qualified signature creation device, a cloud signing service, a smart card in the user's browser, an approval workflow. `PrepareSignature` does everything `Sign` does before it asks the signer: it places the field, draws the appearance, writes the prepared file with the signature's `Contents` zero-filled, and returns a `PdfPreparedSignature`. Send its `DataToSign` (the digest of the CMS signed attributes, what `IPdfSigner.SignDigest` receives) to the service, and save its state with `Save`. The state is a small, versioned, opaque blob with the certificates and the byte ranges' digest; it holds no private key and none of the document.

<!-- snippet: samples/guides/Signatures/Program.cs#deferred-prepare -->
```csharp
// Step 1: reserve the signature and keep the prepared file and the state; neither holds a private key.
using (PdfDocument document = PdfDocument.Open("text-standard14.pdf"))
using (FileStream prepared = File.Create("signed-deferred.pdf"))
using (FileStream state = File.Create("signed-deferred.state"))
{
    PdfPreparedSignature signature = document.PrepareSignature(prepared, publicOnly, [root]);
    signature.Save(state);
    // Send signature.DataToSign (with signature.DigestAlgorithm) to the signing service.
}
```
<!-- endsnippet -->

When the value comes back, `Open` the state and call `CompleteSignature` (or `CompleteSignatureAsync`) on the prepared file, opened for reading and writing. It hashes the byte ranges again and refuses a file that changed after preparation or was already completed, checks the value against the certificate, builds the CMS object, and writes it in place. Nothing is written unless every check passes.

<!-- snippet: samples/guides/Signatures/Program.cs#deferred-complete -->
```csharp
// Step 2, later and anywhere: open the state, and write the value the service returned into the prepared file in place.
PdfPreparedSignature pending;
using (FileStream state = File.OpenRead("signed-deferred.state"))
{
    pending = PdfPreparedSignature.Open(state);
}

byte[] signatureValue = remoteKey.SignHash(pending.DataToSign.ToArray(), pending.DigestAlgorithm, pending.RsaSignaturePadding!);
await using FileStream file = new("signed-deferred.pdf", FileMode.Open, FileAccess.ReadWrite);
await PdfDocument.CompleteSignatureAsync(file, pending, signatureValue);
```
<!-- endsnippet -->

To time-stamp the signature (PAdES B-T), set `PdfSignatureOptions.TimestampClient` when preparing, which reserves the room, and pass the client to `CompleteSignature`, which asks the authority. A service that returns a whole CMS `SignedData` instead of a signature value goes through `CompleteSignatureWithCms`, which checks that the object signs the prepared byte ranges' digest with the prepared certificate. A document protected by an ISO/TS 32004 integrity MAC cannot be signed in two steps; sign it with `Sign`.

## Validation

`ValidateSignatures` checks every signature and document timestamp: the digest over the signed bytes, the signature value, the certificate path to a trust anchor you choose, revocation, the time-stamp, and every change made after the signature (each listed in `Modifications`, permitted or not). There are no trust anchors by default, so no certificate path is trusted until you pass the anchors you trust.

<!-- snippet: samples/guides/Signatures/Program.cs#validate -->
```csharp
using PdfDocument document = PdfDocument.Open("signed-b-lta.pdf");
PdfSignatureValidationOptions options = new PdfSignatureValidationOptions()
    .WithTrustAnchors(root)                 // no path is trusted until you name the anchors you trust
    .WithRequireRevocationStatus(true);     // the store in the file must answer for every certificate; nothing is fetched

foreach (PdfSignatureValidation signature in document.ValidateSignatures(options))
{
    Console.WriteLine($"{signature.FieldName}: {signature.Status}, signed by {signature.SignerCertificate?.Subject}");
    Console.WriteLine($"  timestamp: {signature.Timestamp?.Time:u} ({signature.Timestamp?.Status})");
    foreach (PdfSignatureProblem problem in signature.Problems)
    {
        Console.WriteLine($"  problem: {problem.Message}");
    }
}
```
<!-- endsnippet -->

`Status` is `Valid`, `Invalid` (the file was changed or the signature is wrong) or `Indeterminate` (it could not be decided, for example without a trusted path or revocation status), and `Problems` says why. `ValidateSignaturesAsync` does the same without blocking while it fetches revocation data through `UseOnlineRevocation`.

### EU trusted lists

Whether an EU signature is qualified depends on its certification authority being listed, with the status granted, in its member state's trusted list (ETSI TS 119 612), which the European Commission's list of trusted lists points to. The `Broadside.Signatures.TrustedLists` package reads them; it is separate from the core because XML signatures need `System.Security.Cryptography.Xml`. `PdfTrustedLists.OpenEuAsync` fetches the list of trusted lists through the `HttpClient` you pass, verifies its XML signature with the certificates the Official Journal publishes (you pin them, as certificates with `WithLotlSigningCertificates` or as the SHA-256 digests the Journal prints with `WithLotlSigningCertificateDigests`; the core package builds none in, because the Commission replaces them, and the `Broadside.Signatures.EuTrust` package below carries the published digests), then fetches and verifies each territory's list with the certificates the list of trusted lists gives for it. A certificate pinned by digest is taken from the list's `KeyInfo`; other certificates there are never trusted. The list's XAdES signing-certificate property must name the certificate that verifies it, and a list with more than one signature, a signature outside its root or a reference to anything but the list and its signed properties is refused. `PdfTrustedLists.OpenSigned` reads one list offline. Lists signed with RSA or ECDSA verify. Nothing is fetched unless you call `OpenEuAsync`.

<!-- snippet: samples/guides/Signatures/Program.cs#trusted-lists -->
```csharp
// The certificates the European Commission publishes in the Official Journal for the list of trusted lists.
X509Certificate2Collection lotlSigners = [];
lotlSigners.ImportFromPemFile(lotlCertificatesPem);

// Fetched once, verified, and saved: the snapshot is not verified again, so keep it where only your app can write.
using var http = new HttpClient();
PdfTrustedList trustedList = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions()
    .WithLotlSigningCertificates(lotlSigners)
    .WithTerritories("BE", "DE", "FR"));
using (FileStream cache = File.Create("eu-trusted-lists.bin"))
{
    trustedList.Save(cache);
}

using PdfDocument document = await PdfDocument.OpenAsync("signed-b-lta.pdf");
foreach (PdfSignatureValidation signature in await document.ValidateSignaturesAsync(new PdfSignatureValidationOptions().WithTrustedList(trustedList)))
{
    Console.WriteLine($"{signature.FieldName}: {signature.Status}, qualified: {signature.IsQualified}, by {signature.TrustService?.ProviderName}");
}
```
<!-- endsnippet -->

The `Broadside.Signatures.EuTrust` package carries those digests so you don't have to copy them: `UseEuLotlAnchors()` adds the SHA-256 digests the Official Journal of the European Union publishes for the list of trusted lists' signers to `LotlSigningCertificateDigests`, keeping any you pinned before it. `PdfEuLotlAnchors` names the notice they come from (`NoticeReference`, `NoticeDate`, `NoticeLocation`; now C/2026/1944 of 15 April 2026), and the package's version is that notice's date, independent of the core's.

<!-- snippet: samples/guides/Signatures/Program.cs#eu-lotl-anchors -->
```csharp
using var http = new HttpClient();
PdfTrustedList trustedList = await PdfTrustedLists.OpenEuAsync(http, new PdfTrustedListOptions()
    .UseEuLotlAnchors()
    .WithTerritories("BE", "DE", "FR"));
```
<!-- endsnippet -->

The package is only as current as its latest release. When the Commission publishes a new notice, a release with the new digests follows (a weekly job compares the package with the notice the live list names); until you upgrade, a list of trusted lists signed by a certificate only the new notice names is refused, so validation fails closed, and a certificate the Commission withdraws stays trusted on older versions. The Commission can also change the certificates between notices with a "pivot" list of trusted lists, which the package does not follow; pin the new digest yourself with `WithLotlSigningCertificateDigests` before `UseEuLotlAnchors()` until a release carries it.

With `WithTrustedList`, the certificates of the list's qualified certification authorities (`CA/QC`) are trust anchors beside `TrustAnchors`, but only at times their status was granted: the time of a valid signature time-stamp, or the validation time when there is none. A signature made after the authority's status was withdrawn is not trusted unless a time-stamp shows it existed before. `TrustService` names the service the path reached, and `IsQualified` is true when the signature is valid, the service is granted, and the signer's certificate is qualified for electronic signatures with its key in a qualified device, by its QC statements (ETSI EN 319 412-5) or the service's qualifiers (`QCStatement`, `QCForESig`, `QCWithQSCD`); a `NotQualified` or `QCForESeal` qualifier rules it out, and the qualifications' criteria lists are not evaluated.

A service is matched by its certificates, by another certificate of the same key and subject, or by a subject key identifier alone (as history instances give it) when the signature carries the certificate of that key; a subject name alone matches nothing.

A territory whose list cannot be fetched or does not verify is skipped and listed in `PdfTrustedList.Problems`, as are malformed entries; the other territories still load. When the Commission rotates its signing certificates, it publishes "pivot" lists of trusted lists that name the new certificates and are signed with the old ones; the current list names them. If your pinned certificates no longer sign the list, `OpenEuAsync` follows those pivots back to one a pinned certificate signs, checks that each later pivot and finally the list are signed by certificates the previous pivot names, and adds each step to `Problems`, so you know to re-pin from the latest Official Journal publication. A broken chain, a loop or more than `MaxLotlPivots` pivots (16 by default; `WithMaxLotlPivots(0)` turns this off) refuses the list. If the list of trusted lists itself does not verify, `OpenEuAsync` throws. A list used after its next update was due still counts, and each signature it anchors gets a `TrustedListExpired` problem that is only a warning (`IsWarning`): the status stays `Valid`.

`Save` writes the verified list to a stream and `PdfTrustedList.OpenSnapshot` reads it back without the package and without verifying anything again, so store the snapshot where only your application can write it.

## Removing signatures

To reuse a signed contract as a template, strip a test signature, or remove a certification so a form can be edited again, `RemoveSignatures` clears every signed field: the field's value goes, its widgets get the empty appearance of a new signature field, the catalog's certification (`Perms` `DocMDP`) goes with its signature, and the form's `SigFlags` is recomputed. The fields stay, ready to be signed again, unless `WithRemoveFields(true)` removes them with their widgets. Document timestamps are removed too unless `WithIncludeDocumentTimestamps(false)` keeps them, and the document security store (`DSS`) goes once no signature is left. For one field, call `PdfSignatureField.ClearSignature` or `PdfAcroForm.RemoveField`.

<!-- snippet: samples/guides/Signatures/Program.cs#remove -->
```csharp
using PdfDocument document = PdfDocument.Open("signed-b-lta.pdf");
PdfSignatureRemoval removal = document.RemoveSignatures(); // keeps the emptied fields; WithRemoveFields(true) removes them

// A full rewrite without unreachable objects: an incremental save would keep the signatures in the earlier revision.
using FileStream output = File.Create("unsigned.pdf");
document.Save(output, removal.CreateSaveOptions());
```
<!-- endsnippet -->

Removing a signature does not remove its bytes from the file you opened. An incremental save appends to that file, so the earlier revision still holds every signature and a validator can still find them; save with `CreateSaveOptions`, a full rewrite that leaves out the objects nothing reaches any more. A certification that permits no changes does not prevent removal: it is your copy, and modification detection is a validation concern.

Conformance: [ISO 32000-2 §12.8 (digital signatures), §12.7.5.5 (signature fields)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-32000-2.md), [ISO/TS 32001 (SHA-3)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-ts-32001.md) and [ISO/TS 32002 (ECDSA)](https://github.com/michaelstonis/Broadside/blob/main/docs/conformance/iso-ts-32002.md).
