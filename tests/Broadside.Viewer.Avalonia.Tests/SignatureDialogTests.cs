using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia.Controls;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Signatures;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>
/// The Avalonia signing flow through real (headless) input (#639): an unsigned field asks for the dialog, the dialog's tabs and
/// buttons, a placement after the dialog, and a digital signature with the signed file opened in place. Certificates are made in
/// the test; nothing is read from a store.
/// </summary>
public sealed class SignatureDialogTests
{
    private static readonly PdfRectangle FieldArea = new(72, 600, 252, 660);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Clicking_an_unsigned_signature_field_asks_for_the_signature_dialog() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(SignableDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            await viewer.Viewer.Annotations!.ReadPageAsync(0, Token);
            SignaturePlacementEventArgs? requested = null;
            viewer.Viewer.SignatureRequested += (_, e) => requested = e;

            viewer.Click(viewer.ToView(0, 160, 630));

            Assert.NotNull(requested);
            Assert.Equal(new SignaturePlacement(0, FieldArea, "Approver"), requested.Placement);
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task The_dialog_offers_three_tabs_and_enables_each_finish_only_when_it_can() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(SignableDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            var dialog = new SignatureDialog(new SignatureDialogModel(viewer.Viewer.Signing!, new SignaturePlacement(0, FieldArea, "Approver")));
            int completed = 0;
            dialog.Completed += (_, _) => completed++;

            Assert.Equal(["Draw", "Type", "Image"], dialog.Tabs.Items.Cast<TabItem>().Select(static tab => (string)tab.Header!));
            Assert.Equal((SignatureDialogModel.ElectronicLabel, SignatureDialogModel.DigitalLabel), ((string)dialog.ElectronicButton.Content!, (string)dialog.DigitalButton.Content!));
            Assert.False(dialog.ElectronicButton.IsEnabled);
            Assert.True(dialog.DigitalButton.IsEnabled);
            dialog.Tabs.SelectedIndex = 1;
            Assert.Equal(SignatureInputKind.Type, dialog.Model.Kind);
            dialog.Model.TypedName = "Ada Lovelace";
            Assert.True(dialog.ElectronicButton.IsEnabled);

            dialog.Finish(SignatureDialogResult.Digital);
            Assert.Equal((1, SignatureDialogResult.Digital), (completed, dialog.Result));
            Assert.Equal("Ada Lovelace", dialog.Model.CreateRequest().Pad!.Text);
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task A_signature_without_a_place_is_placed_by_the_next_click_and_undone_with_ctrl_z() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(SignableDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            AnnotationLayer layer = viewer.Viewer.Annotations!;
            await layer.ReadPageAsync(0, Token);
            var model = new SignatureDialogModel(viewer.Viewer.Signing!) { Kind = SignatureInputKind.Type, TypedName = "Ada Lovelace" };

            await viewer.Viewer.CompleteSignatureAsync(model, digital: false);
            Assert.True(viewer.Viewer.Signing!.IsPlacing);
            viewer.Click(viewer.ToView(0, 400, 300));
            await viewer.SettleAsync();

            Assert.Equal(2, layer.GetCount(0));
            PdfStampAnnotation stamp = Assert.Single(Enumerable.Range(0, 2).Select(i => layer.GetAnnotation(new AnnotationTarget(0, i))).OfType<PdfStampAnnotation>());
            Assert.Equal(400, (stamp.Rect.Left + stamp.Rect.Right) / 2, 0);
            Assert.Equal(300, (stamp.Rect.Bottom + stamp.Rect.Top) / 2, 0);
            Assert.True(layer.History!.Undo());
            Assert.Equal(1, layer.GetCount(0));
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task Signing_with_a_certificate_the_app_supplies_opens_the_signed_file_in_place() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(SignableDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            using X509Certificate2 certificate = SelfSigned();
            viewer.Viewer.CertificateRequested += (_, e) => e.Signer = new PdfCertificateSigner(certificate);
            var model = new SignatureDialogModel(viewer.Viewer.Signing!, new SignaturePlacement(0, FieldArea, "Approver")) { Reason = "Approved" };
            model.Pad.PointerDown(20, 100);
            model.Pad.PointerMove(200, 40);
            model.Pad.PointerUp();

            await viewer.Viewer.CompleteSignatureAsync(model, digital: true);
            await viewer.SettleAsync();

            PdfSignatureField field = Assert.IsType<PdfSignatureField>(viewer.Viewer.CurrentSession!.Document.AcroForm!.FindField("Approver"));
            Assert.True(field.IsSigned);
            Assert.Empty(viewer.Viewer.Signing!.Fields);
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task A_digital_id_created_in_the_dialog_is_saved_password_protected_and_signs_the_field() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(SignableDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            var placement = new SignaturePlacement(0, FieldArea, "Approver");
            Assert.False(new SignatureDialog(new SignatureDialogModel(viewer.Viewer.Signing!, placement)).CreateIdButton.IsVisible); // opt-in

            var dialog = new SignatureDialog(new SignatureDialogModel(viewer.Viewer.Signing!, placement) { CanCreateDigitalId = true });
            MemoryStream? file = null;
            string? suggested = null;
            dialog.DigitalIdSavePicker = name =>
            {
                suggested = name;
                file = new MemoryStream(); // the dialog closes it once the ID is written
#pragma warning disable CA2025 // the stream outlives the task: the dialog owns it
                return Task.FromResult<Stream?>(file);
#pragma warning restore CA2025
            };
            Assert.True(dialog.CreateIdButton.IsVisible);
            Assert.Equal("Create digital ID...", (string)dialog.CreateIdButton.Content!);
            dialog.CreateIdButton.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(dialog.DigitalIdPanel.IsVisible);
            Assert.False(dialog.CreateIdSaveButton.IsEnabled);
            Assert.Equal("Enter a name.", dialog.DigitalIdProblem.Text);

            DigitalIdDialogModel form = dialog.Model.DigitalIdForm;
            form.Name = "Ada Lovelace";
            form.KeyType = PdfDigitalIdKeyType.EcdsaP256;
            form.SetPassword("correct horse");
            Assert.Equal("The passwords do not match.", dialog.DigitalIdProblem.Text);
            form.SetConfirmation("correct horse");
            Assert.True(dialog.CreateIdSaveButton.IsEnabled);

            await dialog.CreateDigitalIdAsync();

            Assert.Equal("Ada Lovelace.pfx", suggested);
            Assert.False(dialog.DigitalIdPanel.IsVisible);
            Assert.Equal("Digital ID: Ada Lovelace", dialog.DigitalIdStatus.Text);
            Assert.Equal("digitalId.problem.password", form.Problem); // the password is forgotten
            using X509Certificate2 saved = X509CertificateLoader.LoadPkcs12(file!.ToArray(), "correct horse");

            // No CertificateRequested handler: the created ID signs.
            await viewer.Viewer.CompleteSignatureAsync(dialog.Model, digital: true);
            await viewer.SettleAsync();

            PdfSignatureField field = Assert.IsType<PdfSignatureField>(viewer.Viewer.CurrentSession!.Document.AcroForm!.FindField("Approver"));
            Assert.True(field.IsSigned);
            Assert.Null(dialog.Model.DigitalId); // released once signed
            PdfSignatureValidation validation = Assert.Single(await viewer.Viewer.CurrentSession.Document.ValidateSignaturesAsync(
                new PdfSignatureValidationOptions().WithTrustAnchors([saved]), Token));
            Assert.Equal(PdfSignatureStatus.Valid, validation.Status);
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static async Task<string> WriteAsync(byte[] file)
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-sign-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, file, Token);
        return path;
    }

    private static byte[] SignableDocument()
    {
        using PdfDocument document = PdfDocument.Create();
        document.CreateAcroForm().AddSignatureField("Approver", document.Pages[0], FieldArea);
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static X509Certificate2 SelfSigned()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Broadside shell signer", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }
}
