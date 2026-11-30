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

    [Fact]
    public void A_free_text_opens_the_field_editor_in_place_commits_as_one_step_and_escape_cancels() => UiThread.Run(async () =>
    {
        // #752: the tool's box opens the field editor overlay as a free text editor; its commit is one step, Escape cancels.
        using Shell shell = await Shell.OpenAsync(Blank());
        AnnotationTools tools = shell.Controller.Tools!;
        AnnotationLayer layer = shell.Controller.Annotations!;
        tools.Active = AnnotationToolKind.FreeText;
        (double x, double y) = shell.ToView(0, 100, 600);
        shell.Controller.PointerDown(1, PointerKind.Touch, x, y, 1, InputModifiers.None);
        shell.Controller.PointerUp(1, x, y);
        await shell.SettleAsync();
        FieldEditor? editor = shell.Editors[^1];
        Assert.NotNull(editor);
        Assert.Equal(FieldEditorKind.FreeText, editor.Kind);
        Assert.True(editor.IsMultiline);
        Assert.Same(tools.Editing, editor.FreeText);

        shell.Controller.EditorInput("Reviewed");
        Assert.True(shell.Controller.CommitFieldText("Reviewed"));
        shell.Controller.EndFieldEdit();
        Assert.Null(shell.Editors[^1]);
        Assert.Equal("Reviewed", layer.GetAnnotation(new AnnotationTarget(0, 0)).Contents);
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Equal(0, layer.GetCount(0));
        Assert.True(shell.Controller.KeyDown("y", InputModifiers.Control));
        Assert.Equal(1, layer.GetCount(0));

        // A double click edits an existing box when annotation editing is on; Escape keeps its text.
        shell.Controller.AllowAnnotationEditing = true;
        (double ix, double iy) = shell.ToView(0, 150, 580);
        for (int click = 1; click <= 2; click++)
        {
            shell.Controller.PointerDown(1 + click, PointerKind.Mouse, ix, iy, click, InputModifiers.None);
            shell.Controller.PointerUp(1 + click, ix, iy);
        }
        await shell.SettleAsync();
        Assert.Equal(FieldEditorKind.FreeText, shell.Editors[^1]?.Kind);
        Assert.False(tools.Editing!.IsNew);
        shell.Controller.EditorInput("discarded");
        Assert.True(shell.Controller.KeyDown("Escape", InputModifiers.None));
        Assert.Null(tools.Editing);
        Assert.Null(shell.Editors[^1]);
        Assert.Equal("Reviewed", layer.GetAnnotation(new AnnotationTarget(0, 0)).Contents);

        // Canceling a box just placed, with nothing typed, removes it.
        tools.Active = AnnotationToolKind.FreeText;
        (double nx, double ny) = shell.ToView(0, 100, 300);
        shell.Controller.PointerDown(3, PointerKind.Touch, nx, ny, 1, InputModifiers.None);
        shell.Controller.PointerUp(3, nx, ny);
        Assert.Equal(2, layer.GetCount(0));
        Assert.True(shell.Controller.CancelFieldEdit());
        Assert.Equal(1, layer.GetCount(0));
    });

    private static byte[] Blank()
    {
        using var document = PdfDocument.Create();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
