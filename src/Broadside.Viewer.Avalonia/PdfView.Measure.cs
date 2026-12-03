using Avalonia.Controls;

namespace Broadside.Viewer.Avalonia;

/// <content>The measurement tools' calibration prompt (#667): a modal box over the view's window that reads a length and a unit.</content>
public sealed partial class PdfView
{
    /// <summary>Gets or sets the dialog the calibration prompt shows modally (tests answer it): returns once the dialog has ended.</summary>
    internal Func<CalibrationDialog, Task>? ShowCalibrationDialog { get; set; }

    private async Task<MeasureScale?> AskForCalibrationAsync(MeasureCalibrationEventArgs request)
    {
        if (MeasureTools is not { } measure)
        {
            return null;
        }

        var dialog = new CalibrationDialog(request, this);
        if (ShowCalibrationDialog is { } show)
        {
            await show(dialog).ConfigureAwait(true);
        }
        else if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await dialog.ShowDialog(owner).ConfigureAwait(true);
        }
        else
        {
            var closed = new TaskCompletionSource();
            dialog.Closed += (_, _) => closed.TrySetResult();
            dialog.Show();
            await closed.Task.ConfigureAwait(true);
        }

        return dialog.Length is { } length ? measure.Calibrate(request.PageIndex, request.Start, request.End, length.Value, length.Unit) : null;
    }
}
