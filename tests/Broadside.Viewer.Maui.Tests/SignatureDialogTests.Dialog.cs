using System.Security.Cryptography.X509Certificates;
using Broadside.Annotations;
using Broadside.Signatures;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>The MAUI signature dialog page over its model, without a platform (#639).</summary>
public sealed partial class SignatureDialogTests
{
    [Fact]
    public void The_dialog_offers_three_tabs_and_enables_each_finish_only_when_it_can() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        await shell.Controller.Annotations!.ReadPageAsync(0, Token);
        var dialog = new SignatureDialog(new SignatureDialogModel(shell.Controller.Signing!, new SignaturePlacement(0, new PdfRectangle(300, 100, 480, 160), null)));
        int completed = 0;
        dialog.Completed += (_, _) => completed++;

        Assert.Equal(["Draw", "Type", "Image"], dialog.Tabs.Select(static tab => tab.Text));
        Assert.Equal((SignatureDialogModel.ElectronicLabel, SignatureDialogModel.DigitalLabel), (dialog.ElectronicButton.Text, dialog.DigitalButton.Text));
        Assert.False(dialog.ElectronicButton.IsEnabled); // nothing drawn yet
        Assert.True(dialog.DigitalButton.IsEnabled); // a digital signature may show the signer's details alone
        dialog.Finish(SignatureDialogResult.Electronic);
        Assert.Equal(0, completed);

        dialog.SelectTab(1);
        Assert.Equal(SignatureInputKind.Type, dialog.Model.Kind);
        dialog.Model.TypedName = "Ada Lovelace";
        Assert.True(dialog.ElectronicButton.IsEnabled);
        dialog.SelectTab(0);
        Assert.False(dialog.ElectronicButton.IsEnabled);
        dialog.Model.Pad.PointerDown(10, 10);
        dialog.Model.Pad.PointerMove(120, 60);
        dialog.Model.Pad.PointerUp();
        Assert.True(dialog.ElectronicButton.IsEnabled);

        dialog.Finish(SignatureDialogResult.Electronic);
        Assert.Equal((1, SignatureDialogResult.Electronic), (completed, dialog.Result));
        AnnotationTarget placed = Assert.NotNull(dialog.Model.AddElectronic());
        Assert.IsType<PdfInkAnnotation>(shell.Controller.Annotations.GetAnnotation(placed));
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control)); // undoable like any edit
        Assert.Equal(1, shell.Controller.Annotations.GetCount(0)); // the signature field's widget alone
    });

    [Fact]
    public void The_create_digital_id_form_is_opt_in_and_saves_a_password_protected_id_it_offers_as_the_signer() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        var placement = new SignaturePlacement(0, FieldArea, "Approver");
        Assert.False(new SignatureDialog(new SignatureDialogModel(shell.Controller.Signing!, placement)).CreateIdButton.IsVisible);

        var dialog = new SignatureDialog(new SignatureDialogModel(shell.Controller.Signing!, placement) { CanCreateDigitalId = true });
        MemoryStream? file = null;
        dialog.DigitalIdSavePicker = _ =>
        {
            file = new MemoryStream(); // the dialog closes it once the ID is written
#pragma warning disable CA2025 // the stream outlives the task: the dialog owns it
            return Task.FromResult<Stream?>(file);
#pragma warning restore CA2025
        };
        Assert.True(dialog.CreateIdButton.IsVisible);
        Assert.Equal("Create digital ID...", dialog.CreateIdButton.Text);
        Assert.Equal("Enter a name.", dialog.DigitalIdProblem.Text);
        Assert.False(dialog.CreateIdSaveButton.IsEnabled);

        DigitalIdDialogModel form = dialog.Model.DigitalIdForm;
        form.Name = "Ada Lovelace";
        form.KeyType = PdfDigitalIdKeyType.EcdsaP256;
        form.SetPassword("correct horse");
        form.SetConfirmation("correct horse");
        Assert.True(dialog.CreateIdSaveButton.IsEnabled);
        await dialog.CreateDigitalIdAsync();

        Assert.False(dialog.DigitalIdPanel.IsVisible);
        Assert.Equal("Digital ID: Ada Lovelace", dialog.DigitalIdStatus.Text);
        using X509Certificate2 saved = X509CertificateLoader.LoadPkcs12(file!.ToArray(), "correct horse");
        Assert.Equal(saved.Thumbprint, dialog.Model.DigitalId!.Thumbprint);
        Assert.Same(dialog.Model.DigitalId, Assert.IsType<PdfCertificateSigner>(dialog.Model.CreateCertificateRequest().Signer).Certificate);
        dialog.Model.ReleaseDigitalId();
        Assert.Null(dialog.Model.DigitalId);
    });
}
