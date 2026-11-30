using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Broadside.Annotations;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view routes pointer input to the annotation tools first while one is active (#637).</summary>
public sealed class AnnotationToolRoutingTests
{
    [Fact]
    public Task A_drag_with_a_tool_draws_its_preview_and_adds_the_annotation_without_panning() => Ui.RunAsync(async () =>
    {
        string path = Blank();
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            AnnotationTools tools = viewer.Viewer.Tools!;
            AnnotationLayer layer = viewer.Viewer.Annotations!;
            Viewport before = viewer.Viewport;
            tools.Active = AnnotationToolKind.Rectangle;
            Point from = viewer.ToView(0, 100, 600), to = viewer.ToView(0, 200, 500);
            viewer.Window.MouseDown(from, MouseButton.Left);
            viewer.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Assert.NotNull(tools.Preview);
            viewer.Tick();
            viewer.Window.MouseUp(to, MouseButton.Left);
            Assert.Null(tools.Preview);
            Assert.Equal(before, viewer.Viewport);
            PdfSquareAnnotation square = Assert.IsType<PdfSquareAnnotation>(layer.GetAnnotation(new AnnotationTarget(0, 0)));
            Assert.Equal(100, square.Rect.Left, 0);
            Assert.Equal(600, square.Rect.Top, 0);

            // Ctrl+Z undoes the tool's annotation; with no tool a mouse drag adds nothing.
            viewer.Viewer.Focus();
            viewer.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(0, layer.GetCount(0));
            viewer.Drag(from, to);
            Assert.Equal(0, layer.GetCount(0));

            // A polygon takes clicks; Escape abandons it and Enter finishes one.
            tools.Active = AnnotationToolKind.PolyLine;
            viewer.Click(viewer.ToView(0, 100, 100));
            viewer.Clock.Advance(TimeSpan.FromSeconds(1));
            viewer.Click(viewer.ToView(0, 200, 100));
            viewer.Key(Key.Escape);
            Assert.Null(tools.GesturePage);
            viewer.Click(viewer.ToView(0, 100, 100));
            viewer.Clock.Advance(TimeSpan.FromSeconds(1));
            viewer.Click(viewer.ToView(0, 200, 150));
            viewer.Key(Key.Enter);
            Assert.IsType<PdfPolyLineAnnotation>(layer.GetAnnotation(new AnnotationTarget(0, 0)));
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task A_free_text_opens_the_field_editor_in_place_commits_as_one_step_and_escape_cancels() => Ui.RunAsync(async () =>
    {
        string path = Blank();
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            AnnotationTools tools = viewer.Viewer.Tools!;
            AnnotationLayer layer = viewer.Viewer.Annotations!;
            tools.Active = AnnotationToolKind.FreeText;
            viewer.Click(viewer.ToView(0, 100, 600));
            await viewer.SettleAsync();
            Assert.NotNull(tools.Editing);
            TextBox editor = Assert.IsType<TextBox>(viewer.Viewer.EditorView);
            Assert.True(editor.IsVisible);
            Assert.True(editor.AcceptsReturn);
            Assert.True(editor.FontSize > 1);

            // Focus leaving the editor commits: one undo takes the box and its text.
            editor.Text = "Reviewed";
            viewer.Viewer.Focus();
            await viewer.SettleAsync();
            Assert.Null(tools.Editing);
            Assert.Null(viewer.Viewer.EditorView);
            Assert.Equal("Reviewed", layer.GetAnnotation(new AnnotationTarget(0, 0)).Contents);
            viewer.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(0, layer.GetCount(0));
            viewer.Key(Key.Y, RawInputModifiers.Control);
            Assert.Equal(1, layer.GetCount(0));

            // A double click edits an existing box when annotation editing is on; Escape keeps its text.
            viewer.Viewer.AllowAnnotationEditing = true;
            Point inside = viewer.ToView(0, 150, 580);
            viewer.Click(inside);
            viewer.Click(inside);
            await viewer.SettleAsync();
            editor = Assert.IsType<TextBox>(viewer.Viewer.EditorView);
            Assert.False(tools.Editing!.IsNew);
            editor.Text = "discarded";
            viewer.Key(Key.Escape);
            await viewer.SettleAsync();
            Assert.Null(tools.Editing);
            Assert.Equal("Reviewed", layer.GetAnnotation(new AnnotationTarget(0, 0)).Contents);

            // Escape on a box just placed, with nothing typed, removes it.
            tools.Active = AnnotationToolKind.FreeText;
            viewer.Click(viewer.ToView(0, 100, 300));
            await viewer.SettleAsync();
            Assert.Equal(2, layer.GetCount(0));
            viewer.Key(Key.Escape);
            await viewer.SettleAsync();
            Assert.Equal(1, layer.GetCount(0));
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static string Blank()
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-tools-{Guid.NewGuid():N}.pdf");
        using var document = PdfDocument.Create();
        document.Save(path);
        return path;
    }
}
