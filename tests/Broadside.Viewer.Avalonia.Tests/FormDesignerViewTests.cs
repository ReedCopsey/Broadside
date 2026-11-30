using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Broadside.Forms;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view routes pointer and key input to the form designer while it designs, and binds its properties pane (#678).</summary>
public sealed class FormDesignerViewTests
{
    [Fact]
    public Task Design_mode_places_with_a_rubber_band_nudges_with_arrows_and_the_pane_applies_an_edit() => Ui.RunAsync(async () =>
    {
        string path = Blank();
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            FormDesigner designer = viewer.Viewer.FormDesigner!;
            AnnotationLayer layer = viewer.Viewer.Annotations!;
            Viewport before = viewer.Viewport;
            designer.Placing = FormFieldKind.Text;
            Point from = viewer.ToView(0, 100, 600), to = viewer.ToView(0, 250, 570);
            viewer.Window.MouseDown(from, MouseButton.Left);
            viewer.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            viewer.Tick();
            viewer.Window.MouseUp(to, MouseButton.Left);
            Assert.Equal(before, viewer.Viewport);
            AnnotationTarget placed = Assert.NotNull(designer.Selected);
            Assert.Equal(new PdfRectangle(100, 570, 250, 600), Round(layer.GetRectangle(placed)));

            // A click on the field selects it for design: the form filling takes no focus; Shift+Right nudges it 10 points.
            viewer.Click(viewer.ToView(0, 150, 585));
            Assert.Null(viewer.Viewer.Forms!.Field);
            viewer.Viewer.Focus();
            viewer.Key(Key.Right, RawInputModifiers.Shift);
            Assert.Equal(new PdfRectangle(110, 570, 260, 600), Round(layer.GetRectangle(designer.Selected!.Value)));

            var pane = new PdfFormDesignerPane { Viewer = viewer.Viewer };
            Assert.Equal("Text1", pane.Shown!.Name);
            pane.NameBox.Text = "City";
            pane.RequiredBox.IsChecked = true;
            Assert.True(pane.Apply());
            Assert.True(Assert.IsType<PdfTextField>(viewer.Viewer.CurrentSession!.Document.AcroForm!.FindField("City")).IsRequired);
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static PdfRectangle Round(PdfRectangle r) => new(Math.Round(r.Left), Math.Round(r.Bottom), Math.Round(r.Right), Math.Round(r.Top));

    private static string Blank()
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-designer-{Guid.NewGuid():N}.pdf");
        using var document = PdfDocument.Create();
        document.Save(path);
        return path;
    }
}
