using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <content>The measurement tools' calibration prompt (#667): a sheet pushed modally that reads a length and a unit.</content>
public sealed partial class PdfView
{
    /// <summary>Gets or sets what shows the calibration sheet (tests answer it): returns once the sheet has ended.</summary>
    internal Func<CalibrationDialog, Task>? ShowCalibrationDialog { get; set; }

    private async Task<MeasureScale?> AskForCalibrationAsync(MeasureCalibrationEventArgs request)
    {
        if (MeasureTools is not { } measure)
        {
            return null;
        }

        var sheet = new CalibrationDialog(request, this);
        if (ShowCalibrationDialog is { } show)
        {
            await show(sheet).ConfigureAwait(true);
        }
        else
        {
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            sheet.Completed += (_, _) => completed.TrySetResult();
            INavigation navigation = Navigation;
            await navigation.PushModalAsync(sheet).ConfigureAwait(true);
            await completed.Task.ConfigureAwait(true);
            await navigation.PopModalAsync().ConfigureAwait(true);
        }

        return sheet.Length is { } length ? measure.Calibrate(request.PageIndex, request.Start, request.End, length.Value, length.Unit) : null;
    }
}
