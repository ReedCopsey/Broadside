using Broadside.Forms;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>The WPF shell routes pointer and key input to the form designer while it designs, draws its chrome, and binds its properties pane (#678).</summary>
public sealed class FormDesignerViewTests
{
    [Fact]
    public void Design_mode_places_with_a_rubber_band_nudges_with_arrows_deletes_and_undoes() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Blank());
        FormDesigner designer = shell.Controller.Designer!;
        AnnotationLayer layer = shell.Controller.Annotations!;
        Viewport before = shell.Viewport;
        designer.Placing = FormFieldKind.Text;
        (double x0, double y0) = shell.ToView(0, 100, 600);
        (double x1, double y1) = shell.ToView(0, 250, 570);
        shell.Controller.PointerDown(1, PointerKind.Mouse, x0, y0, 1, InputModifiers.None);
        shell.Controller.PointerMove(1, x1, y1);
        await shell.SettleAsync();
        Assert.True(shell.Count(ViewerFrame.ItemKind.Selection) >= 4); // the rubber band, over the frame
        shell.Controller.PointerUp(1, x1, y1);
        Assert.Equal(before, shell.Viewport);
        AnnotationTarget placed = Assert.NotNull(designer.Selected);
        Assert.Equal(new PdfRectangle(100, 570, 250, 600), Round(layer.GetRectangle(placed)));
        await shell.SettleAsync();
        Assert.Equal(4 + 8, shell.Count(ViewerFrame.ItemKind.Selection)); // the selected outline and its eight handles

        // A click on the field selects it for design: the form filling takes no focus.
        (double cx, double cy) = shell.ToView(0, 150, 585);
        shell.Controller.PointerDown(2, PointerKind.Mouse, cx, cy, 1, InputModifiers.None);
        shell.Controller.PointerUp(2, cx, cy);
        Assert.Null(shell.Controller.Forms!.Field);

        Assert.True(shell.Controller.KeyDown("ArrowRight", InputModifiers.Shift));
        Assert.Equal(new PdfRectangle(110, 570, 260, 600), Round(layer.GetRectangle(designer.Selected!.Value)));
        Assert.True(shell.Controller.KeyDown("Delete", InputModifiers.None));
        Assert.Empty(shell.Controller.Session!.Document.AcroForm!.AllFields);
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Single(shell.Controller.Session!.Document.AcroForm!.AllFields);

        // Leaving design mode removes the chrome.
        designer.IsDesigning = false;
        await shell.SettleAsync();
        Assert.Equal(0, shell.Count(ViewerFrame.ItemKind.Selection));
    });

    [Fact]
    public void The_properties_pane_shows_the_selected_field_and_applies_an_edit() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(Blank(), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        var pane = new PdfFormDesignerPane { Viewer = view };
        Assert.Null(pane.Shown);

        AnnotationTarget placed = Assert.NotNull(view.FormDesigner!.Place(0, new PdfRectangle(100, 600, 250, 630), FormFieldKind.Text));
        Assert.Equal("Text1", pane.Shown!.Name);
        pane.NameBox.Text = "City";
        pane.RequiredBox.IsChecked = true;
        Assert.True(pane.Apply());

        PdfTextField field = Assert.IsType<PdfTextField>(session.Document.AcroForm!.FindField("City"));
        Assert.True(field.IsRequired);
        Assert.Equal("City", view.FormDesigner.GetProperties(view.FormDesigner.Selected!.Value)!.Name);
        _ = placed;
    });

    private static PdfRectangle Round(PdfRectangle r) => new(Math.Round(r.Left), Math.Round(r.Bottom), Math.Round(r.Right), Math.Round(r.Top));

    private static byte[] Blank()
    {
        using var document = PdfDocument.Create();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
