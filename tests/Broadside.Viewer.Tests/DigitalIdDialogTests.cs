using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Broadside.Signatures;

namespace Broadside.Viewer.Tests;

/// <summary>
/// The "create digital ID" form of the signature dialog (#811): what it checks, the password-protected PKCS #12 file it writes, the
/// passwords it forgets, and the signer it hands the next digital signature. Every ID is made in the test; nothing touches a store.
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class DigitalIdDialogTests
{
    private const string Password = "correct horse";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_form_names_its_first_problem_until_the_id_can_be_created()
    {
        var form = new DigitalIdDialogModel();
        int changes = 0;
        form.Changed += (_, _) => changes++;
        Assert.Equal(PdfDigitalIdKeyType.Rsa3072, form.KeyType);
        Assert.Equal(PdfDigitalIdKeyType.Rsa3072, DigitalIdDialogModel.KeyTypes[0]);
        Assert.Equal(Enum.GetValues<PdfDigitalIdKeyType>().Order(), DigitalIdDialogModel.KeyTypes.Order());
        Assert.Equal("digitalId.keyType.EcdsaP256", DigitalIdDialogModel.KeyTypeText(PdfDigitalIdKeyType.EcdsaP256));

        Assert.Equal("digitalId.problem.name", form.Problem);
        form.Name = "  Ada Lovelace ";
        form.Email = "ada at example";
        Assert.Equal("digitalId.problem.email", form.Problem);
        form.Email = "ada@example.com";
        Assert.Equal("digitalId.problem.password", form.Problem);
        form.SetPassword("short");
        Assert.Equal("digitalId.problem.password", form.Problem);
        form.SetPassword(Password);
        Assert.Equal("digitalId.problem.mismatch", form.Problem);
        form.SetConfirmation(Password);
        Assert.Null(form.Problem);
        Assert.True(form.CanCreate);
        form.Email = string.Empty; // the email address is optional
        Assert.True(form.CanCreate);
        Assert.Equal("Ada Lovelace.pfx", form.SuggestedFileName);
        form.Name = "a/b:c";
        Assert.Equal("a_b_c.pfx", form.SuggestedFileName);

        form.ClearPasswords();
        Assert.Equal("digitalId.problem.password", form.Problem);
        Assert.Equal(9, changes);
    }

    [Fact]
    public async Task Creating_writes_a_pkcs12_file_only_its_password_opens_and_forgets_the_password()
    {
        var form = new DigitalIdDialogModel { Name = "Ada Lovelace", Email = "ada@example.com", KeyType = PdfDigitalIdKeyType.EcdsaP256 };
        form.SetPassword(Password);
        form.SetConfirmation(Password);
        using var file = new MemoryStream();

        using X509Certificate2 id = await form.CreateAsync(file, Token);

        Assert.True(id.HasPrivateKey);
        Assert.Equal("Ada Lovelace", id.GetNameInfo(X509NameType.SimpleName, forIssuer: false));
        Assert.Equal(id.Subject, id.Issuer);
        Assert.NotNull(id.GetECDsaPublicKey());
        using (X509Certificate2 loaded = X509CertificateLoader.LoadPkcs12(file.ToArray(), Password))
        {
            Assert.Equal(id.Thumbprint, loaded.Thumbprint);
            Assert.True(loaded.HasPrivateKey);
        }

        Assert.ThrowsAny<CryptographicException>(() => X509CertificateLoader.LoadPkcs12(file.ToArray(), string.Empty).Dispose());
        Assert.Equal("digitalId.problem.password", form.Problem); // the passwords are gone
        Assert.False(form.IsCreating);
        await Assert.ThrowsAsync<InvalidOperationException>(() => form.CreateAsync(new MemoryStream(), Token));
    }

    [Fact]
    public async Task The_dialog_offers_the_form_only_when_enabled_and_signs_with_the_id_it_created()
    {
        await using DocumentSession session = DocumentSession.Open(SigningFlowTests.Blank(field: true), new ViewerOptions().WithThreading(ViewerThreading.Cooperative));
        var layer = new AnnotationLayer(session);
        await layer.ReadPageAsync(0, Token);
        var flow = new SigningFlow(layer);
        var model = new SignatureDialogModel(flow, new SignaturePlacement(0, new PdfRectangle(72, 600, 252, 660), "Approver")) { Reason = "Approved" };
        Assert.False(model.CanCreateDigitalId);
        Assert.False(new ViewerOptions().DigitalIdCreation);
        Assert.True(new ViewerOptions().WithDigitalIdCreation(true).DigitalIdCreation);
        await Assert.ThrowsAsync<InvalidOperationException>(() => model.CreateDigitalIdAsync(new MemoryStream(), Token));
        Assert.Null(model.CreateCertificateRequest().Signer); // without an ID the app supplies the signer, as before

        model.CanCreateDigitalId = true;
        int changes = 0;
        model.Changed += (_, _) => changes++;
        model.DigitalIdForm.Name = "Ada Lovelace";
        model.DigitalIdForm.KeyType = PdfDigitalIdKeyType.Rsa2048;
        model.DigitalIdForm.SetPassword(Password);
        model.DigitalIdForm.SetConfirmation(Password);
        using var file = new MemoryStream();
        X509Certificate2 id = await model.CreateDigitalIdAsync(file, Token);
        Assert.Same(id, model.DigitalId);
        Assert.True(changes >= 5);

        CertificateRequestedEventArgs request = model.CreateCertificateRequest();
        PdfCertificateSigner signer = Assert.IsType<PdfCertificateSigner>(request.Signer);
        Assert.Same(id, signer.Certificate);
        Assert.Equal(("Approver", "Approved"), (request.Request.FieldName, request.Request.Reason));
        using var output = new MemoryStream();
        await flow.SignAsync(output, signer, request.Request, Token);
        using PdfDocument signed = await PdfDocument.OpenAsync(output.ToArray(), Token);
        using X509Certificate2 saved = X509CertificateLoader.LoadPkcs12(file.ToArray(), Password);
        PdfSignatureValidation validation = Assert.Single(await signed.ValidateSignaturesAsync(new PdfSignatureValidationOptions().WithTrustAnchors([saved]), Token));
        Assert.Equal(("Approver", PdfSignatureStatus.Valid), (validation.FieldName, validation.Status));

        model.ReleaseDigitalId();
        Assert.Null(model.DigitalId);
        Assert.Null(model.CreateCertificateRequest().Signer);
    }
}
