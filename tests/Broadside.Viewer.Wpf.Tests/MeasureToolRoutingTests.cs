using Broadside.Annotations;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>The WPF shell routes a measurement drag through the annotation tools, draws its live reading, and calibrates (#667).</summary>
public sealed class MeasureToolRoutingTests
{
    [Fact]
    public void A_distance_drag_shows_its_reading_and_commits_a_captioned_dimension_line() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Blank());
        MeasureTools measure = Assert.IsType<MeasureTools>(shell.Controller.Measure);
        Assert.Same(shell.Controller.Tools, measure.Tools);
        measure.Scale = new MeasureScale(72, 1, "in");
        measure.Active = MeasureToolKind.Distance;
        (double x0, double y0) = shell.ToView(0, 100, 600);
        (double x1, double y1) = shell.ToView(0, 244, 600);
        shell.Controller.PointerDown(1, PointerKind.Mouse, x0, y0, 1, InputModifiers.None);
        shell.Controller.PointerMove(1, x1, y1);
        await shell.SettleAsync();
        Assert.Equal(1, shell.Count(ViewerFrame.ItemKind.Readout));
        Assert.Contains(shell.Frame.Items.ToArray(), item => item.Kind == ViewerFrame.ItemKind.Readout && Equals(item.Image, "2 in"));
        shell.Controller.PointerUp(1, x1, y1);
        await shell.SettleAsync();
        Assert.Equal(0, shell.Count(ViewerFrame.ItemKind.Readout));

        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(shell.Controller.Annotations!.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.Equal("2 in", line.Contents);
        Assert.True(Measurement.IsMeasurement(line));
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Equal(0, shell.Controller.Annotations!.GetCount(0));
    });

    [Fact]
    public void A_calibration_line_asks_the_views_prompt_and_the_dialog_reads_a_length() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Blank());
        MeasureTools measure = shell.Controller.Measure!;
        MeasureCalibrationEventArgs? asked = null;
        shell.Controller.CalibrationPrompt = request =>
        {
            asked = request;
            return Task.FromResult<MeasureScale?>(measure.Calibrate(request.PageIndex, request.Start, request.End, 10, "ft"));
        };
        measure.BeginCalibration();
        (double x0, double y0) = shell.ToView(0, 100, 600);
        (double x1, double y1) = shell.ToView(0, 172, 600);
        shell.Drag(1, PointerKind.Mouse, x0, y0, x1, y1);
        Assert.NotNull(asked);
        Assert.Equal(72, measure.Scale.PagePoints, 6);
        Assert.Equal((10.0, "ft"), (measure.Scale.RealValue, measure.Scale.Unit));
        Assert.Equal(0, shell.Controller.Annotations!.GetCount(0));

        MeasureCalibrationEventArgs request = asked;
        Sta.Run(() =>
        {
            // The dialog is a window: it needs an STA thread.
            var dialog = new CalibrationDialog(request, new PdfView());
            Assert.Contains("72 pt", dialog.Message.Text, StringComparison.Ordinal);
            dialog.Box.Text = "ten feet";
            Assert.False(dialog.Accept());
            Assert.Equal("Type a positive length followed by a unit, such as 10 ft.", dialog.Message.Text);
            dialog.Box.Text = "12.5 m";
            Assert.True(dialog.Accept());
            Assert.Equal((12.5, "m"), dialog.Length);
            return Task.CompletedTask;
        });
    });

    private static byte[] Blank()
    {
        using var document = PdfDocument.Create();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
