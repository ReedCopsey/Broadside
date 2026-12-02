using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Broadside.Annotations;
using Broadside.Signatures;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>The WPF signature dialog on an STA thread, over its model (#639).</summary>
public sealed partial class SignatureDialogTests
{
    [Fact]
    public void The_dialog_offers_three_tabs_draws_the_pad_and_enables_each_finish_only_when_it_can() => Sta.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        await shell.Controller.Annotations!.ReadPageAsync(0, Token);
        var dialog = new SignatureDialog(new SignatureDialogModel(shell.Controller.Signing!, new SignaturePlacement(0, new PdfRectangle(300, 100, 480, 160), null)));
        int completed = 0;
        dialog.Completed += (_, _) => completed++;

        Assert.Equal(["Draw", "Type", "Image"], dialog.Tabs.Items.Cast<TabItem>().Select(static tab => (string)tab.Header));
        Assert.Equal((SignatureDialogModel.ElectronicLabel, SignatureDialogModel.DigitalLabel), ((string)dialog.ElectronicButton.Content, (string)dialog.DigitalButton.Content));
        Assert.False(dialog.ElectronicButton.IsEnabled); // nothing drawn yet
        Assert.True(dialog.DigitalButton.IsEnabled); // a digital signature may show the signer's details alone

        dialog.Tabs.SelectedIndex = 1;
        Assert.Equal(SignatureInputKind.Type, dialog.Model.Kind);
        dialog.Model.TypedName = "Ada Lovelace";
        Assert.True(dialog.ElectronicButton.IsEnabled);
        dialog.Tabs.SelectedIndex = 0;
        Assert.False(dialog.ElectronicButton.IsEnabled);
        dialog.Model.Pad.PointerDown(10, 10);
        dialog.Model.Pad.PointerMove(120, 60);
        dialog.Model.Pad.PointerUp();
        Assert.IsType<Polyline>(Assert.Single(dialog.Pad.Children)); // the stroke is drawn
        Assert.True(dialog.ElectronicButton.IsEnabled);

        dialog.ElectronicButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((1, SignatureDialogResult.Electronic), (completed, dialog.Result));
        AnnotationTarget placed = Assert.NotNull(dialog.Model.AddElectronic());
        Assert.IsType<PdfInkAnnotation>(shell.Controller.Annotations.GetAnnotation(placed));
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control)); // undoable like any edit
        Assert.Equal(1, shell.Controller.Annotations.GetCount(0)); // the signature field's widget alone
        dialog.Close();
    });

    [Fact]
    public void The_create_digital_id_form_is_opt_in_and_saves_a_password_protected_id_it_offers_as_the_signer() => Sta.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        var placement = new SignaturePlacement(0, FieldArea, "Approver");
        Assert.Equal(Visibility.Collapsed, new SignatureDialog(new SignatureDialogModel(shell.Controller.Signing!, placement)).CreateIdButton.Visibility);

        var dialog = new SignatureDialog(new SignatureDialogModel(shell.Controller.Signing!, placement) { CanCreateDigitalId = true });
        MemoryStream? file = null;
        dialog.DigitalIdSavePicker = _ =>
        {
            file = new MemoryStream(); // the dialog closes it once the ID is written
#pragma warning disable CA2025 // the stream outlives the task: the dialog owns it
            return Task.FromResult<Stream?>(file);
#pragma warning restore CA2025
        };
        Assert.Equal(Visibility.Visible, dialog.CreateIdButton.Visibility);
        dialog.CreateIdButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Visible, dialog.DigitalIdPanel.Visibility);
        Assert.Equal("Enter a name.", dialog.DigitalIdProblem.Text);
        Assert.False(dialog.CreateIdSaveButton.IsEnabled);

        DigitalIdDialogModel form = dialog.Model.DigitalIdForm;
        form.Name = "Ada Lovelace";
        form.KeyType = PdfDigitalIdKeyType.EcdsaP256;
        form.SetPassword("correct horse");
        form.SetConfirmation("correct horse");
        Assert.True(dialog.CreateIdSaveButton.IsEnabled);
        await dialog.CreateDigitalIdAsync();

        Assert.Equal(Visibility.Collapsed, dialog.DigitalIdPanel.Visibility);
        Assert.Equal("Digital ID: Ada Lovelace", dialog.DigitalIdStatus.Text);
        using X509Certificate2 saved = X509CertificateLoader.LoadPkcs12(file!.ToArray(), "correct horse");
        Assert.Equal(saved.Thumbprint, dialog.Model.DigitalId!.Thumbprint);
        Assert.Same(dialog.Model.DigitalId, Assert.IsType<PdfCertificateSigner>(dialog.Model.CreateCertificateRequest().Signer).Certificate);
        dialog.Model.ReleaseDigitalId();
        dialog.Close();
    });
}
