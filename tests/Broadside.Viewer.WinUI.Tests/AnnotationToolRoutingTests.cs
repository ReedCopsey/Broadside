using Broadside.Annotations;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>The WinUI shell routes pointer input to the annotation tools first while one is active, and draws their preview (#637).</summary>
public sealed class AnnotationToolRoutingTests
{
    [Fact]
    public void A_tool_takes_the_drag_before_the_pan_a_second_finger_cancels_it_and_a_pens_eraser_end_erases() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Blank());
        AnnotationTools tools = shell.Controller.Tools!;
        AnnotationLayer layer = shell.Controller.Annotations!;
        Viewport before = shell.Viewport;
        tools.Active = AnnotationToolKind.Rectangle;
        (double x0, double y0) = shell.ToView(0, 100, 600);
        (double x1, double y1) = shell.ToView(0, 200, 500);
        shell.Controller.PointerPressed(1, PointerKind.Touch, x0, y0, InputModifiers.None);
        shell.Controller.PointerMoved(1, PointerKind.Touch, x1, y1, inContact: true);
        await shell.SettleAsync();
        Assert.Equal(4, Strokes(shell)); // the rubber band's four sides, over the frame
        shell.Controller.PointerUp(1, x1, y1);
        Assert.Equal(before, shell.Viewport);
        PdfSquareAnnotation square = Assert.IsType<PdfSquareAnnotation>(layer.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.Equal(new PdfRectangle(100, 500, 200, 600), square.Rect);
        await shell.SettleAsync();
        Assert.Equal(0, Strokes(shell));

        // A second finger during an ink stroke is a pinch: the stroke goes.
        tools.Active = AnnotationToolKind.Ink;
        shell.Controller.PointerPressed(2, PointerKind.Touch, x0, y0, InputModifiers.None);
        shell.Controller.PointerMoved(2, PointerKind.Touch, x1, y1, inContact: true);
        shell.Controller.PointerPressed(3, PointerKind.Touch, x1, y0, InputModifiers.None);
        Assert.Null(tools.Preview);
        shell.Controller.PointerUp(2, x1, y1);
        shell.Controller.PointerUp(3, x1, y0);
        Assert.Equal(1, layer.GetCount(0));

        // The pen's eraser end erases whatever the tool; Ctrl+Z brings the rectangle back.
        (double ex, double ey) = shell.ToView(0, 150, 550);
        shell.Controller.PointerPressed(4, PointerKind.Pen, ex, ey, InputModifiers.None, eraser: true);
        shell.Controller.PointerUp(4, ex, ey);
        Assert.Equal(0, layer.GetCount(0));
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Equal(1, layer.GetCount(0));

        // With no tool, a drag adds nothing.
        tools.Active = AnnotationToolKind.None;
        shell.Drag(5, PointerKind.Touch, x0, y0, x1, y1);
        Assert.Equal(1, layer.GetCount(0));
    });

    private static int Strokes(Shell shell) => shell.Controller.LatestFrame.Items.ToArray().Count(item => item.Kind == ViewerFrame.ItemKind.ToolStroke);

    private static byte[] Blank()
    {
        using var document = PdfDocument.Create();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
