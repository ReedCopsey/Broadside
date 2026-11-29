using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Broadside.Annotations;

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
}
