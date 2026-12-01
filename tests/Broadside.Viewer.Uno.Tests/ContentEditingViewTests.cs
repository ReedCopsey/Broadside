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

    private static ContentItem Image(ContentEditing editing) => Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image);
}
