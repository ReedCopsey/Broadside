using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Broadside.Signatures;
using static Broadside.Tests.Signatures.RevocationTestSupport;
using static Broadside.Tests.Signatures.TestTrustedLists;

namespace Broadside.Tests.Signatures;

/// <summary>
/// Signature validation with <see cref="PdfSignatureValidationOptions.TrustedList"/>: a qualified certification authority's certificate
/// is a trust anchor only at times its status is granted (the time of a valid signature time-stamp token, else the validation time),
/// <see cref="PdfSignatureValidation.TrustService"/> names it, <see cref="PdfSignatureValidation.IsQualified"/> adds the QC statements
/// and qualifiers, and a list past its next update gives a warning.
/// </summary>
public sealed class TrustedListValidationTests
{
    private static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_signature_chaining_to_a_granted_ca_qc_validates_as_qualified()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using X509Certificate2 signer = QualifiedSigner(authority, "CN=Broadside qualified signer");
        using X509Certificate2 listSigner = ListSigner("CN=Broadside test BE scheme operator");
        string xml = Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, LongAgo)], Name: "Qualified CA")]);
        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, listSigner))), [listSigner]);
        byte[] signed = Signed(signer, [authority]);

        PdfSignatureValidation untrusted = ValidateSingle(signed, new PdfSignatureValidationOptions());
        PdfSignatureValidation validation = ValidateSingle(signed, new PdfSignatureValidationOptions().WithTrustedList(list));

        Assert.Equal(PdfSignatureStatus.Indeterminate, untrusted.Status);
        Assert.Null(untrusted.TrustService);
        Assert.False(untrusted.IsQualified);
        Assert.Equal(PdfSignatureStatus.Valid, validation.Status);
        Assert.Empty(validation.Problems);
        Assert.Equal("Qualified CA", validation.TrustService?.ServiceName);
        Assert.Equal(authority.Thumbprint, validation.CertificatePath[^1].Thumbprint);
        Assert.True(validation.IsQualified);
    }

    [Fact]
    public void One_signed_after_withdrawal_is_untrusted_and_a_timestamp_before_it_keeps_it_trusted()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using X509Certificate2 signer = QualifiedSigner(authority, "CN=Broadside qualified signer");
        using var timestamps = new TestTimestampAuthority();
        DateTimeOffset withdrawal = DateTimeOffset.UtcNow.AddHours(1);
        PdfTrustedList list = List(new PdfTrustService("BE", "Provider", "Qualified CA", PdfTrustService.QualifiedCertificateAuthorityType, [authority],
            [new(Granted, LongAgo), new(Withdrawn, withdrawal)], [], []));
        PdfSignatureValidationOptions afterWithdrawal = new PdfSignatureValidationOptions()
            .WithTrustedList(list)
            .WithTrustAnchors(TestTimestampAuthority.Root)
            .WithValidationTime(withdrawal.AddHours(1));

        PdfSignatureValidation before = ValidateSingle(Signed(signer, [authority]), new PdfSignatureValidationOptions().WithTrustedList(list));
        PdfSignatureValidation after = ValidateSingle(Signed(signer, [authority]), afterWithdrawal);
        PdfSignatureValidation timestamped = ValidateSingle(Signed(signer, [authority], after: cms => AddTimestamp(cms, timestamps)), afterWithdrawal);

        Assert.Equal(PdfSignatureStatus.Valid, before.Status);
        Assert.Equal(PdfSignatureStatus.Indeterminate, after.Status);
        Assert.Contains(after.Problems, static problem => problem.Kind == PdfSignatureProblemKind.ChainUntrusted);
        Assert.Null(after.TrustService);
        Assert.False(after.IsQualified);

        // The token proves the signature existed while the status was granted (§12.8.3.4.8).
        Assert.Equal(PdfSignatureStatus.Valid, timestamped.Status);
        Assert.True(timestamped.ValidationTime < withdrawal);
        Assert.Equal("Qualified CA", timestamped.TrustService?.ServiceName);
    }

    [Fact]
    public void An_expired_list_gives_trusted_list_expired_as_a_warning()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using X509Certificate2 signer = QualifiedSigner(authority, "CN=Broadside qualified signer");
        var list = new PdfTrustedList("BE", LongAgo, DateTimeOffset.UtcNow.AddDays(-1), [Service(authority)], []);

        PdfSignatureValidation validation = ValidateSingle(Signed(signer, [authority]), new PdfSignatureValidationOptions().WithTrustedList(list));

        PdfSignatureProblem warning = Assert.Single(validation.Problems);
        Assert.Equal(PdfSignatureProblemKind.TrustedListExpired, warning.Kind);
        Assert.True(warning.IsWarning);
        Assert.Equal(PdfSignatureStatus.Valid, validation.Status);
        Assert.True(validation.IsQualified);
    }

    [Fact]
    public void Qualified_needs_qc_statements_or_qualifiers_and_no_qualifier_against_it()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using X509Certificate2 plain = QualifiedSigner(authority, "CN=Broadside signer without QC statements", compliance: false, sscd: false, esign: false);
        using X509Certificate2 noDevice = QualifiedSigner(authority, "CN=Broadside signer without QSCD", sscd: false);
        using X509Certificate2 qualified = QualifiedSigner(authority, "CN=Broadside qualified signer");
        PdfSignatureValidationOptions Options(params string[] qualifiers) =>
            new PdfSignatureValidationOptions().WithTrustedList(List(Service(authority, [.. qualifiers.Select(static name => QualifierPrefix + name)])));

        Assert.False(ValidateSingle(Signed(plain, [authority]), Options()).IsQualified);
        Assert.False(ValidateSingle(Signed(noDevice, [authority]), Options()).IsQualified);
        Assert.True(ValidateSingle(Signed(noDevice, [authority]), Options("QCWithQSCD")).IsQualified);
        Assert.True(ValidateSingle(Signed(plain, [authority]), Options("QCStatement", "QCForESig", "QCWithQSCD")).IsQualified);
        Assert.False(ValidateSingle(Signed(qualified, [authority]), Options("NotQualified")).IsQualified);
        Assert.False(ValidateSingle(Signed(qualified, [authority]), Options("QCForESeal")).IsQualified);

        PdfSignatureValidation valid = ValidateSingle(Signed(plain, [authority]), Options());
        Assert.Equal(PdfSignatureStatus.Valid, valid.Status);
        Assert.NotNull(valid.TrustService);
    }

    [Fact]
    public void Only_qualified_certification_authorities_are_anchors()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside non-qualified CA");
        using X509Certificate2 signer = QualifiedSigner(authority, "CN=Broadside signer");
        PdfTrustedList list = List(new PdfTrustService("BE", "Provider", "Non-qualified CA", "http://uri.etsi.org/TrstSvc/Svctype/CA/PKC", [authority], [new(Granted, LongAgo)], [], []));

        PdfSignatureValidation validation = ValidateSingle(Signed(signer, [authority]), new PdfSignatureValidationOptions().WithTrustedList(list));

        Assert.Equal(PdfSignatureStatus.Indeterminate, validation.Status);
        Assert.Null(validation.TrustService);
    }

    [Fact]
    public void A_service_identified_by_subject_key_identifier_anchors_the_certificate_of_that_key_the_signature_carries()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using X509Certificate2 signer = QualifiedSigner(authority, "CN=Broadside qualified signer");
        using X509Certificate2 listSigner = ListSigner("CN=Broadside test BE scheme operator");
        string xml = Xml("BE", [new TestService(PdfTrustService.QualifiedCertificateAuthorityType, authority, [(Granted, LongAgo)], Name: "Qualified CA", KeyIdentifierOnly: true)]);
        PdfTrustedList list = PdfTrustedLists.OpenSigned(new MemoryStream(Bytes(Sign(xml, listSigner))), [listSigner]);

        // ETSI TS 119 612 §5.5.3 and §5.6.3: the identifier is the SHA-1 hash of the key, so the authority's certificate in the signature is it.
        PdfTrustedList reopened = RoundTrip(list);
        PdfSignatureValidation validation = ValidateSingle(Signed(signer, [authority]), new PdfSignatureValidationOptions().WithTrustedList(reopened));

        Assert.Equal(PdfSignatureStatus.Valid, validation.Status);
        Assert.Equal("Qualified CA", validation.TrustService?.ServiceName);
        Assert.Equal(authority.Thumbprint, validation.CertificatePath[^1].Thumbprint);
        Assert.True(validation.IsQualified);

        // Without the certificate in the signature, the identifier alone has no key to anchor.
        PdfSignatureValidation alone = ValidateSingle(Signed(signer, []), new PdfSignatureValidationOptions().WithTrustedList(list));
        Assert.Equal(PdfSignatureStatus.Indeterminate, alone.Status);
    }

    [Fact]
    public void A_certificate_that_copies_the_subject_key_identifier_onto_another_key_is_not_an_anchor()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using var forgedKey = RSA.Create(2048);
        var request = new CertificateRequest(authority.SubjectName, forgedKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(KeyIdentifier(authority), critical: false));
        using X509Certificate2 forged = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddYears(1));
        using X509Certificate2 signer = QualifiedSigner(forged, "CN=Broadside forged signer");
        PdfTrustedList list = List(new PdfTrustService("BE", "Provider", "Qualified CA", PdfTrustService.QualifiedCertificateAuthorityType, [],
            [new(Granted, LongAgo)], [], [], [new PdfTrustServiceIdentity(KeyIdentifier(authority), authority.Subject)]));

        PdfSignatureValidation validation = ValidateSingle(Signed(signer, [forged]), new PdfSignatureValidationOptions().WithTrustedList(list));

        Assert.Equal(PdfSignatureStatus.Indeterminate, validation.Status);
        Assert.Null(validation.TrustService);
    }

    [Fact]
    public void A_certificate_of_the_same_key_and_subject_as_the_listed_one_is_an_anchor()
    {
        using X509Certificate2 authority = ValidationCertificates.Authority("CN=Broadside qualified CA");
        using RSA key = authority.GetRSAPrivateKey()!;
        var request = new CertificateRequest(authority.SubjectName, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        foreach (X509Extension extension in authority.Extensions)
        {
            request.CertificateExtensions.Add(extension);
        }

        // Re-issued with the same key and subject, as ETSI TS 119 612 §5.5.3 allows for one identifier.
        using X509Certificate2 renewed = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(3));
        using X509Certificate2 signer = QualifiedSigner(authority, "CN=Broadside qualified signer");

        // The path ends at the renewed certificate, an anchor of the caller's own; the list's service is still found for it.
        PdfSignatureValidation validation = ValidateSingle(Signed(signer, []), new PdfSignatureValidationOptions().WithTrustAnchors(renewed).WithTrustedList(List(Service(authority))));

        Assert.Equal(PdfSignatureStatus.Valid, validation.Status);
        Assert.Equal(renewed.Thumbprint, validation.CertificatePath[^1].Thumbprint);
        Assert.Equal("Qualified CA", validation.TrustService?.ServiceName);
        Assert.True(validation.IsQualified);
    }

    private static PdfTrustedList RoundTrip(PdfTrustedList list)
    {
        using var cache = new MemoryStream();
        list.Save(cache);
        cache.Position = 0;
        return PdfTrustedList.OpenSnapshot(cache);
    }

    private static PdfTrustService Service(X509Certificate2 authority, string[]? qualifiers = null) =>
        new("BE", "Provider", "Qualified CA", PdfTrustService.QualifiedCertificateAuthorityType, [authority], [new(Granted, LongAgo)], qualifiers ?? [], []);

    private static PdfTrustedList List(PdfTrustService service) => new("BE", LongAgo, DateTimeOffset.UtcNow.AddMonths(6), [service], []);
}
