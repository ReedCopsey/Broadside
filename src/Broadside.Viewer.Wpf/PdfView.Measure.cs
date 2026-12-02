using System.Windows;

namespace Broadside.Viewer.Wpf;

/// <content>The measurement tools' calibration prompt (#667): a modal box over the view's window that reads a length and a unit.</content>
public sealed partial class PdfView
{
    private Task<MeasureScale?> AskForCalibrationAsync(MeasureCalibrationEventArgs request)
    {
        if (MeasureTools is not { } measure)
        {
            return Task.FromResult<MeasureScale?>(null);
        }

        var dialog = new CalibrationDialog(request, this) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.Length is not { } length)
        {
            return Task.FromResult<MeasureScale?>(null);
        }

        return Task.FromResult<MeasureScale?>(measure.Calibrate(request.PageIndex, request.Start, request.End, length.Value, length.Unit));
    }
}
