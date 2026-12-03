namespace Broadside.Viewer.WinUI;

/// <content>The measurement tools' calibration prompt (#667): a content dialog that reads a length and a unit.</content>
public sealed partial class PdfView
{
    private async Task<MeasureScale?> AskForCalibrationAsync(MeasureCalibrationEventArgs request)
    {
        if (MeasureTools is not { } measure || XamlRoot is not { } root)
        {
            return null;
        }

        var dialog = new CalibrationDialog(request, this) { XamlRoot = root };
        await dialog.ShowAsync();
        return dialog.Length is { } length ? measure.Calibrate(request.PageIndex, request.Start, request.End, length.Value, length.Unit) : null;
    }
}
