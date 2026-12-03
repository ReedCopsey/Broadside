using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Broadside;
using Broadside.Objects;
using Broadside.Samples;
using Broadside.Security;

Sample.Start("Reading: passwords and certificates");

OpenWithoutAPassword();
OpenWithAPassword();
OpenWithAPasswordForEveryFile();
HandleAMissingOrWrongPassword();
OpenWithACertificate();
OpenWithACustomSecurityHandler();
DenyWithoutTheViewRight();
RefuseALicenseLayoutTheHandlerDoesNotRead();
SaveARightsManagedDocument();
InspectARealRightsManagedFile();
Sample.Finish();

static void OpenWithoutAPassword()
{
    #region empty-user-password
    using PdfDocument document = PdfDocument.Open("encrypted-aes-128.pdf"); // the user password is empty
    Console.WriteLine($"Encrypted: {document.IsEncrypted}, access: {document.Security?.Access}, may print: {document.Permissions.HasFlag(PdfPermissions.Print)}");
    #endregion
    Sample.Expect(document.IsEncrypted && document.Pages.Count == 1, "an encrypted file with an empty user password opens");
}

static void OpenWithAPassword()
{
    #region password
    var engine = new PdfEngine();
    using PdfDocument document = engine.Open("encrypted-user-password.pdf", new PdfPassword("pässwort"));
    Console.WriteLine($"{document.Properties.Title}: {document.Permissions}");
    #endregion
    Sample.Expect(document.Properties.Title == "Protected", "the decrypted title");
    Sample.Expect(document.Permissions == (PdfPermissions.Print | PdfPermissions.Extract), "the user's permissions");
}

static void OpenWithAPasswordForEveryFile()
{
    #region password-options
    PdfOptions options = new PdfOptions().WithPassword("pässwort");
    using PdfDocument document = PdfDocument.Open("encrypted-user-password.pdf", options);
    #endregion
    Sample.Expect(document.Security?.Access == PdfAccessLevel.User, "opened as the user");
}

static void HandleAMissingOrWrongPassword()
{
    #region password-failure
    try
    {
        using PdfDocument document = PdfDocument.Open("encrypted-user-password.pdf");
    }
    catch (PdfPasswordException ex) when (ex.Failure == PdfPasswordFailure.Required)
    {
        Console.WriteLine("This file needs a password.");
    }

    try
    {
        using PdfDocument document = new PdfEngine().Open("encrypted-user-password.pdf", new PdfPassword("wrong"));
    }
    catch (PdfPasswordException ex) when (ex.Failure == PdfPasswordFailure.Incorrect)
    {
        Console.WriteLine("That password does not open this file.");
    }
    #endregion
}

static void OpenWithACertificate()
{
    // A certificate with its private key. A real application loads its own, for instance from the certificate store or a .pfx file.
    using RSA key = RSA.Create(2048);
    var request = new CertificateRequest("CN=Broadside sample recipient", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

    // A file encrypted for that certificate.
    using (PdfDocument created = PdfDocument.Create())
    {
        var encryption = new PdfPublicKeyEncryptionOptions().AddRecipient(certificate, PdfPermissions.Print);
        created.Save("for-recipient.pdf", new PdfSaveOptions().WithPublicKeyEncryption(encryption));
    }

    #region certificate
    var engine = new PdfEngine();
    try
    {
        using PdfDocument document = engine.Open("for-recipient.pdf", new PdfCertificateCredentials(certificate));
        Console.WriteLine($"Opened for {certificate.Subject}: {document.Permissions}");
    }
    catch (PdfCertificateException ex)
    {
        Console.WriteLine($"Not for this certificate ({ex.Failure}); recipients: {ex.Recipients.Count}");
    }
    #endregion

    using (PdfDocument document = engine.Open("for-recipient.pdf", new PdfCertificateCredentials(certificate)))
    {
        Sample.Expect(document.Permissions == PdfPermissions.Print, "the recipient's permissions");
    }

    bool required = false;
    try
    {
        PdfDocument.Open("for-recipient.pdf").Dispose();
    }
    catch (PdfCertificateException ex) when (ex.Failure == PdfCertificateFailure.Required)
    {
        required = true;
    }

    Sample.Expect(required, "a certificate is required");
}

static void OpenWithACustomSecurityHandler()
{
    #region custom-handler
    // The application's MIP SDK calls go behind IIrmLicenseDecryptor; the fake one stands in for them here.
    IIrmLicenseDecryptor decryptor = new FakeIrmLicenseDecryptor();
    PdfOptions options = new PdfOptions().UseSecurityHandler(new MicrosoftIrmSecurityHandler(decryptor));

    using PdfDocument document = PdfDocument.Open("encrypted-custom-handler.pdf", options);
    Console.WriteLine($"{document.Security?.Handler.Value}: {document.Properties.Title}, {document.Permissions}");
    #endregion
    Sample.Expect(document.Properties.Title == "Rights-managed", "the decrypted title");
    Sample.Expect(document.Permissions == (PdfPermissions.Print | PdfPermissions.PrintHighQuality | PdfPermissions.Extract), "the license's rights as permissions");
    Sample.Expect(document.Diagnostics.Count == 0, "no repairs");
}

static void DenyWithoutTheViewRight()
{
    // The same file with a license that grants nothing to view: the handler denies it the way a wrong password is denied.
    string text = Encoding.Latin1.GetString(File.ReadAllBytes("encrypted-custom-handler.pdf"))
        .Replace(Convert.ToHexStringLower("VIEW"u8), Convert.ToHexStringLower("NONE"u8), StringComparison.Ordinal);
    PdfOptions options = new PdfOptions().UseSecurityHandler(new MicrosoftIrmSecurityHandler(new FakeIrmLicenseDecryptor()));

    bool denied = false;
    try
    {
        PdfDocument.Open(Encoding.Latin1.GetBytes(text), options).Dispose();
    }
    catch (PdfPasswordException)
    {
        denied = true;
    }

    Sample.Expect(denied, "a license without VIEW opens nothing");
}

static void RefuseALicenseLayoutTheHandlerDoesNotRead()
{
    // The license under an entry name the handler does not look in: it reports what the dictionary has and refuses the file.
    string text = Encoding.Latin1.GetString(File.ReadAllBytes("encrypted-custom-handler.pdf"))
        .Replace("/PublishingLicense ", "/LicenseOtherPlace ", StringComparison.Ordinal);
    PdfOptions options = new PdfOptions().UseSecurityHandler(new MicrosoftIrmSecurityHandler(new FakeIrmLicenseDecryptor()));

    PdfEncryptionNotSupportedReason? reason = null;
    try
    {
        PdfDocument.Open(Encoding.Latin1.GetBytes(text), options).Dispose();
    }
    catch (PdfEncryptionNotSupportedException ex)
    {
        reason = ex.Reason;
    }

    Sample.Expect(reason == PdfEncryptionNotSupportedReason.Handler, "a license the handler cannot find is not supported");
}

static void SaveARightsManagedDocument()
{
    PdfOptions options = new PdfOptions().UseSecurityHandler(new MicrosoftIrmSecurityHandler(new FakeIrmLicenseDecryptor()));
    using PdfDocument document = PdfDocument.Open("encrypted-custom-handler.pdf", options);

    #region custom-handler-save
    // Saved as it is, the file keeps its encryption and its license: only the same handler opens it again.
    document.Save("rights-managed-copy.pdf");

    // Where the license allows extracting the content, the application may save a copy without protection.
    if (document.Permissions.HasFlag(PdfPermissions.Extract))
    {
        document.Save("rights-removed.pdf", new PdfSaveOptions().WithRemoveEncryption(true));
    }
    #endregion

    using (PdfDocument copy = PdfDocument.Open("rights-managed-copy.pdf", options))
    {
        Sample.Expect(copy.Properties.Title == "Rights-managed" && copy.Security?.Handler == MicrosoftIrmSecurityHandler.HandlerName, "the saved copy keeps its protection");
    }

    using PdfDocument removed = PdfDocument.Open("rights-removed.pdf");
    Sample.Expect(!removed.IsEncrypted && removed.Properties.Title == "Rights-managed", "the unprotected copy opens anywhere");
}

static void InspectARealRightsManagedFile()
{
    // Checking the handler against a real protected file needs a tenant, so it runs only when BROADSIDE_IRM_FILE names one. With
    // BROADSIDE_IRM_CONTENT_KEY (hex) and BROADSIDE_IRM_RIGHTS (comma-separated) from the MIP SDK, it also decrypts the file.
    string? path = Environment.GetEnvironmentVariable("BROADSIDE_IRM_FILE");
    if (string.IsNullOrEmpty(path))
    {
        Console.WriteLine("BROADSIDE_IRM_FILE is not set: no real rights-managed file to inspect.");
        return;
    }

    PdfOptions options = new PdfOptions().UseSecurityHandler(new MicrosoftIrmSecurityHandler(new EnvironmentIrmLicenseDecryptor()));
    using PdfDocument outer = PdfDocument.Open(path, options);

    // A file in Microsoft's PDF 2.0 format may be an unencrypted wrapper (ISO 32000-2 §7.6.7) around the protected payload.
    using PdfDocument? payload = outer.EncryptedPayload?.Open();
    PdfDocument document = payload ?? outer;
    Console.WriteLine($"Wrapper: {payload is not null}, handler: {document.Security?.Handler.Value}, V {document.Security?.Version}");
    foreach (KeyValuePair<CosName, CosObject> entry in document.Security?.EncryptionDictionary ?? [])
    {
        Console.WriteLine($"  /{entry.Key.Value}: {entry.Value.GetType().Name}");
    }

    Console.WriteLine($"Pages: {document.Pages.Count}, permissions: {document.Permissions}, diagnostics: {document.Diagnostics.Count}");
}
