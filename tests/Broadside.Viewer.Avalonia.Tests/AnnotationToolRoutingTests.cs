using Avalonia;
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

    private static string Blank()
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-tools-{Guid.NewGuid():N}.pdf");
        using var document = PdfDocument.Create();
        document.Save(path);
        return path;
    }
}
