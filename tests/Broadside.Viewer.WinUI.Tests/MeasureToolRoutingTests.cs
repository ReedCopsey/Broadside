using Broadside.Annotations;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>The WinUI shell routes a measurement drag through the annotation tools, draws its live reading, and asks its calibration prompt (#667).</summary>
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
        shell.Controller.PointerPressed(1, PointerKind.Mouse, x0, y0, InputModifiers.None);
        shell.Controller.PointerMoved(1, PointerKind.Mouse, x1, y1, inContact: true);
        await shell.SettleAsync();
        Assert.Equal(["2 in"], Readouts(shell));
        shell.Controller.PointerUp(1, x1, y1);
        await shell.SettleAsync();
        Assert.Empty(Readouts(shell));

        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(shell.Controller.Annotations!.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.Equal("2 in", line.Contents);
        Assert.True(Measurement.IsMeasurement(line));
        Assert.True(shell.Controller.KeyDown("z", InputModifiers.Control));
        Assert.Equal(0, shell.Controller.Annotations!.GetCount(0));
    });

    [Fact]
    public void A_calibration_line_asks_the_views_prompt_for_its_real_length() => UiThread.Run(async () =>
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
        shell.Controller.PointerPressed(1, PointerKind.Mouse, x0, y0, InputModifiers.None);
        shell.Controller.PointerMoved(1, PointerKind.Mouse, x1, y1, inContact: true);
        shell.Controller.PointerUp(1, x1, y1);
        Assert.NotNull(asked);
        Assert.Equal("72 pt", asked.Measured);
        Assert.Equal(72, measure.Scale.PagePoints, 6);
        Assert.Equal((10.0, "ft"), (measure.Scale.RealValue, measure.Scale.Unit));
        Assert.Equal(0, shell.Controller.Annotations!.GetCount(0));
    });

    private static string[] Readouts(Shell shell) =>
        [.. shell.Controller.LatestFrame.Items.ToArray().Where(item => item.Kind == ViewerFrame.ItemKind.Readout).Select(item => item.Text!)];

    private static byte[] Blank()
    {
        using var document = PdfDocument.Create();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
