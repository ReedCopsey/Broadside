using Broadside.TestSupport;

namespace Broadside.Viewer.Uno.Tests;

/// <summary>The Uno shell routes pointer and keys to the content-editing mode while it is on, and edits a text block in place (#679).</summary>
public sealed class ContentEditingViewTests
{
    [Fact]
    public void A_drag_moves_an_image_delete_removes_a_path_and_a_double_click_edits_text_in_place() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ContentEditingSamples.Page());
        ContentEditing editing = shell.Controller.ContentEditing!;
        editing.IsEditing = true;
        Viewport before = shell.Viewport;

        // A drag over the image moves it, without panning; Ctrl+Z puts it back.
        (double x0, double y0) = shell.ToView(0, 350, 625);
        (double x1, double y1) = shell.ToView(0, 370, 605);
        shell.Controller.PointerDown(1, PointerKind.Mouse, x0, y0, InputModifiers.None);
        shell.Controller.PointerMove(1, PointerKind.Mouse, x1, y1, inContact: true);
        Assert.True(editing.IsDragging);
        shell.Controller.PointerUp(1, x1, y1);
        Assert.Equal(before, shell.Viewport);
        Assert.Equal(320, Image(editing).Bounds.Left, 0);
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Equal(300, Image(editing).Bounds.Left, 0);

        // A click selects the rectangle and Delete removes it.
        (double px, double py) = shell.ToView(0, 90, 410);
        shell.Controller.PointerDown(2, PointerKind.Mouse, px, py, InputModifiers.None);
        shell.Controller.PointerUp(2, px, py);
        Assert.Equal(ContentItemKind.Path, editing.Selected!.Kind);
        Assert.True(shell.Controller.KeyDown("Delete", InputModifiers.None));
        Assert.DoesNotContain(editing.GetItems(0), item => item.Kind == ContentItemKind.Path);

        // A double click on a text block opens the field editor over it; committing replaces the text.
        (double fx, double fy) = shell.ToView(0, 80, 503);
        shell.Controller.PointerDown(3, PointerKind.Mouse, fx, fy, InputModifiers.None);
        shell.Controller.PointerUp(3, fx, fy);
        shell.Controller.PointerDown(4, PointerKind.Mouse, fx, fy, InputModifiers.None);
        shell.Controller.PointerUp(4, fx, fy);
        await shell.SettleAsync();
        FieldEditor editor = Assert.IsType<FieldEditor>(shell.Editors[^1]);
        Assert.Equal(FieldEditorKind.ContentText, editor.Kind);
        Assert.Equal("Footer note", editor.Text);
        Assert.Same(editing.Editing, editor.Content);
        shell.Controller.EditorInput("Paid in full");
        Assert.True(shell.Controller.CommitFieldText("Paid in full"));
        shell.Controller.EndFieldEdit();
        Assert.Null(shell.Editors[^1]);
        Assert.Null(editing.Editing);
        Assert.Contains("Paid in full", shell.Controller.Session!.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);
    });

    [Fact]
    public void A_drag_of_a_handle_resizes_the_selected_image_in_one_step() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ContentEditingSamples.Page());
        ContentEditing editing = shell.Controller.ContentEditing!;
        editing.IsEditing = true;
        PdfRectangle image = ContentEditingSamples.ImageArea;
        await shell.SettleAsync();
        int chrome = Chrome(shell.Controller.LatestFrame);

        // A click selects the image: its frame and its eight resize handles are drawn over the tiles (#807).
        (double x0, double y0) = shell.ToView(0, 350, 625);
        shell.Controller.PointerDown(1, PointerKind.Mouse, x0, y0, InputModifiers.None);
        shell.Controller.PointerUp(1, x0, y0);
        await shell.SettleAsync();
        Assert.Equal(chrome + 1 + ContentEditing.HandleCount, Chrome(shell.Controller.LatestFrame)); // the frame and eight handles

        // The top-right handle dragged out by (50, 25) resizes the image; Ctrl+Z puts it back.
        (double hx, double hy) = shell.ToView(0, image.Right, image.Top);
        (double tx, double ty) = shell.ToView(0, image.Right + 50, image.Top + 25);
        shell.Controller.PointerDown(2, PointerKind.Mouse, hx, hy, InputModifiers.None);
        shell.Controller.PointerMove(2, PointerKind.Mouse, tx, ty, inContact: true);
        Assert.True(editing.IsResizing);
        shell.Controller.PointerUp(2, tx, ty);
        Assert.Equal(450, Image(editing).Bounds.Right, 0);
        Assert.Equal(675, Image(editing).Bounds.Top, 0);
        Assert.Equal(image.Left, Image(editing).Bounds.Left, 0);
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Equal(image.Right, Image(editing).Bounds.Right, 0);
    });

    [Fact]
    public void The_first_change_to_a_signed_document_asks_the_view_first() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ContentEditingSamples.SignedPage());
        ContentEditing editing = shell.Controller.ContentEditing!;
        editing.IsEditing = true;
        var asked = new List<SignedDocumentEditingEventArgs>();
        shell.Controller.SignedDocumentEditing += (_, e) =>
        {
            asked.Add(e);
            e.Cancel = true;
        };

        // A drag of the image asks (#807); refused, the image stays where it was.
        (double x0, double y0) = shell.ToView(0, 350, 625);
        (double x1, double y1) = shell.ToView(0, 370, 605);
        shell.Controller.PointerDown(1, PointerKind.Mouse, x0, y0, InputModifiers.None);
        shell.Controller.PointerMove(1, PointerKind.Mouse, x1, y1, inContact: true);
        shell.Controller.PointerUp(1, x1, y1);
        SignedDocumentEditingEventArgs warning = Assert.Single(asked);
        Assert.False(string.IsNullOrEmpty(warning.Message));
        Assert.Equal(ContentEditingSamples.ImageArea.Left, Image(editing).Bounds.Left, 0);
        await shell.SettleAsync();
    });

    private static ContentItem Image(ContentEditing editing) => Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image);

    private static int Chrome(ViewerFrame frame)
    {
        int count = 0;
        foreach (FrameItem item in frame.Items)
        {
            count += item.Kind == FrameItemKind.Chrome ? 1 : 0;
        }

        return count;
    }
}
