using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Broadside.Annotations;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view routes a measurement drag through the annotation tools, draws its live reading, and calibrates (#667).</summary>
public sealed class MeasureToolRoutingTests
{
    [Fact]
    public Task A_distance_drag_shows_its_reading_and_commits_a_captioned_dimension_line() => Ui.RunAsync(async () =>
    {
        string path = Blank();
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            MeasureTools measure = Assert.IsType<MeasureTools>(viewer.Viewer.MeasureTools);
            Assert.Same(viewer.Viewer.Tools, measure.Tools);
            measure.Scale = new MeasureScale(72, 1, "in");
            measure.Active = MeasureToolKind.Distance;
            Point from = viewer.ToView(0, 100, 600), to = viewer.ToView(0, 244, 600);
            viewer.Window.MouseDown(from, MouseButton.Left);
            viewer.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            viewer.Tick();
            _ = viewer.Capture();
            Assert.Equal("2 in", viewer.Controller.LastReadout);
            viewer.Window.MouseUp(to, MouseButton.Left);

            PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(viewer.Viewer.Annotations!.GetAnnotation(new AnnotationTarget(0, 0)));
            Assert.Equal("2 in", line.Contents);
            Assert.True(Measurement.IsMeasurement(line));
            viewer.Viewer.Focus();
            viewer.Key(Key.Z, RawInputModifiers.Control);
            Assert.Equal(0, viewer.Viewer.Annotations!.GetCount(0));
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task A_calibration_line_opens_the_views_dialog_and_its_length_sets_the_scale() => Ui.RunAsync(async () =>
    {
        string path = Blank();
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            MeasureTools measure = viewer.Viewer.MeasureTools!;
            CalibrationDialog? shown = null;
            viewer.Viewer.ShowCalibrationDialog = dialog =>
            {
                shown = dialog;
                Assert.Contains("72 pt", dialog.Message.Text ?? string.Empty, StringComparison.Ordinal);
                dialog.Box.Text = "ten feet";
                Assert.False(dialog.Accept());
                Assert.Equal("Type a positive length followed by a unit, such as 10 ft.", dialog.Message.Text);
                dialog.Box.Text = "10 ft";
                Assert.True(dialog.Accept());
                return Task.CompletedTask;
            };
            measure.BeginCalibration();
            viewer.Drag(viewer.ToView(0, 100, 600), viewer.ToView(0, 172, 600));
            await viewer.SettleAsync();
            Assert.NotNull(shown);
            Assert.Equal(72, measure.Scale.PagePoints, 6);
            Assert.Equal((10.0, "ft"), (measure.Scale.RealValue, measure.Scale.Unit));
            Assert.Equal(0, viewer.Viewer.Annotations!.GetCount(0));
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static string Blank()
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-measure-{Guid.NewGuid():N}.pdf");
        using var document = PdfDocument.Create();
        document.Save(path);
        return path;
    }
}
