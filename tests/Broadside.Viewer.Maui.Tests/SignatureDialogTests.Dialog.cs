using Broadside.Annotations;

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
}
