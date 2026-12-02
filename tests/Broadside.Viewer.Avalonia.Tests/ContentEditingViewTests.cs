using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Broadside.TestSupport;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view routes pointer and keys to the content-editing mode while it is on, and edits a text block in place (#679).</summary>
public sealed class ContentEditingViewTests
{
    [Fact]
    public Task A_drag_moves_an_image_delete_removes_a_path_and_a_double_click_edits_text_in_place() => Ui.RunAsync(async () =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-content-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, ContentEditingSamples.Page());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            ContentEditing editing = viewer.Viewer.ContentEditing!;
            editing.IsEditing = true;
            Viewport before = viewer.Viewport;

            // A drag over the image moves it, without panning; Ctrl+Z puts it back.
            PdfRectangle image = ContentEditingSamples.ImageArea;
            viewer.Drag(viewer.ToView(0, 350, 625), viewer.ToView(0, 370, 605));
            Assert.Equal(before, viewer.Viewport);
            ContentItem moved = Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image);
            Assert.Equal(image.Left + 20, moved.Bounds.Left, 0);
            Assert.Equal(image.Bottom - 20, moved.Bounds.Bottom, 0);
            viewer.Viewer.Focus();
            viewer.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(image.Left, Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image).Bounds.Left, 0);

            // A click selects the rectangle and Delete removes it.
            viewer.Click(viewer.ToView(0, 90, 410));
            Assert.Equal(ContentItemKind.Path, editing.Selected!.Kind);
            viewer.Key(Key.Delete);
            Assert.DoesNotContain(editing.GetItems(0), item => item.Kind == ContentItemKind.Path);

            // A double click on a text block opens the editor over it; focus leaving it replaces the text.
            Point footer = viewer.ToView(0, 80, 503);
            viewer.Clock.Advance(TimeSpan.FromSeconds(1));
            viewer.Click(footer);
            viewer.Click(footer);
            await viewer.SettleAsync();
            Assert.NotNull(editing.Editing);
            TextBox editor = Assert.IsType<TextBox>(viewer.Viewer.EditorView);
            Assert.Equal("Footer note", editor.Text);
            Assert.True(editor.FontSize > 1);
            editor.Text = "Paid in full";
            viewer.Viewer.Focus();
            await viewer.SettleAsync();
            Assert.Null(editing.Editing);
            Assert.Null(viewer.Viewer.EditorView);
            Assert.Contains("Paid in full", viewer.Viewer.CurrentSession!.Document.Pages[0].ExtractText().Text, StringComparison.Ordinal);

            // Leaving the mode gives presses back to the text selection.
            editing.IsEditing = false;
            viewer.Click(viewer.ToView(0, 350, 625));
            Assert.Null(editing.Selected);
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task A_drag_of_a_handle_resizes_the_selected_image_and_a_signed_document_asks_the_view_first() => Ui.RunAsync(async () =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-content-{Guid.NewGuid():N}.pdf");
        string signed = Path.Combine(Path.GetTempPath(), $"broadside-content-signed-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, ContentEditingSamples.Page());
        await File.WriteAllBytesAsync(signed, ContentEditingSamples.SignedPage());
        try
        {
            PdfRectangle image = ContentEditingSamples.ImageArea;
            using (ViewerHarness viewer = await ViewerHarness.OpenAsync(path))
            {
                // A click selects the image; a drag of its top-right handle resizes it (#807), and Ctrl+Z puts it back.
                ContentEditing editing = viewer.Viewer.ContentEditing!;
                editing.IsEditing = true;
                viewer.Click(viewer.ToView(0, 350, 625));
                Assert.True(editing.Selected!.CanResize);
                viewer.Drag(viewer.ToView(0, image.Right, image.Top), viewer.ToView(0, image.Right + 50, image.Top + 25));
                ContentItem resized = Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image);
                Assert.Equal(450, resized.Bounds.Right, 0);
                Assert.Equal(675, resized.Bounds.Top, 0);
                Assert.Equal(image.Left, resized.Bounds.Left, 0);
                viewer.Viewer.Focus();
                viewer.Key(Key.Z, RawInputModifiers.Control);
                Assert.Equal(image.Right, Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image).Bounds.Right, 0);
            }

            using (ViewerHarness viewer = await ViewerHarness.OpenAsync(signed))
            {
                // The view's event answers the warning; refused, the drag leaves the image where it was.
                var asked = new List<SignedDocumentEditingEventArgs>();
                viewer.Viewer.SignedDocumentEditing += (_, e) =>
                {
                    asked.Add(e);
                    e.Cancel = true;
                };
                ContentEditing editing = viewer.Viewer.ContentEditing!;
                editing.IsEditing = true;
                viewer.Drag(viewer.ToView(0, 350, 625), viewer.ToView(0, 370, 605));
                Assert.Single(asked);
                Assert.Equal(image.Left, Assert.Single(editing.GetItems(0), item => item.Kind == ContentItemKind.Image).Bounds.Left, 0);
            }
        }
        finally
        {
            File.Delete(path);
            File.Delete(signed);
        }
    });
}
