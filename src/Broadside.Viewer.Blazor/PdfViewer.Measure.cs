using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Broadside.Viewer.Blazor;

/// <content>The measurement tools' calibration prompt (#667): an in-component box that reads a length and a unit.</content>
public sealed partial class PdfViewer
{
    private CalibrationRequest? _calibration;

    /// <summary>Gets a value indicating whether the calibration box is showing (tests).</summary>
    internal bool IsAskingForCalibration => _calibration is not null;

    /// <summary>Gets the calibration box's message (tests).</summary>
    internal string? CalibrationMessage => _calibration?.Message;

    /// <summary>Types into the calibration box (tests and its input event).</summary>
    internal void TypeCalibration(string? text)
    {
        if (_calibration is { } request)
        {
            request.Text = text;
        }
    }

    /// <summary>Ends the calibration box as OK or Cancel does: OK with a length sets the scale; OK with anything else says why and stays.</summary>
    internal void FinishCalibration(bool accept)
    {
        if (_calibration is { } request)
        {
            FinishCalibration(request, accept);
        }
    }

    private Task<MeasureScale?> AskForCalibrationAsync(MeasureCalibrationEventArgs args)
    {
        _calibration?.Answer.TrySetResult(null);
        var request = new CalibrationRequest(args, Text("measure.calibrate.message", args.Measured));
        _calibration = request;
        RequestRender();
        return request.Answer.Task;
    }

    private void FinishCalibration(CalibrationRequest request, bool accept)
    {
        if (accept)
        {
            if (MeasureTools is not { } measure || !MeasureScale.TryParseLength(request.Text, Culture, out double length, out string unit))
            {
                request.Message = Text("measure.calibrate.invalid");
                RequestRender();
                return;
            }

            MeasureCalibrationEventArgs args = request.Args;
            request.Answer.TrySetResult(measure.Calibrate(args.PageIndex, args.Start, args.End, length, unit));
        }
        else
        {
            request.Answer.TrySetResult(null);
        }

        if (ReferenceEquals(_calibration, request))
        {
            _calibration = null;
            RequestRender();
        }
    }

    private void RenderCalibrationPrompt(RenderTreeBuilder builder)
    {
        if (_calibration is not { } request)
        {
            return;
        }

        builder.OpenRegion(60);
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "bs-dialog bs-calibration");
        builder.AddAttribute(2, "role", "dialog");
        builder.AddAttribute(3, "aria-modal", "true");
        builder.AddAttribute(4, "aria-label", Text("measure.calibrate.title"));
        builder.AddAttribute(5, "dir", RightToLeft ? "rtl" : null);
        builder.OpenElement(6, "p");
        builder.AddAttribute(7, "role", "status");
        builder.AddContent(8, request.Message);
        builder.CloseElement();
        builder.OpenElement(9, "input");
        builder.AddAttribute(10, "type", "text");
        builder.AddAttribute(11, "aria-label", Text("measure.calibrate.box.name"));
        builder.AddAttribute(12, "autocomplete", "off");
        builder.AddAttribute(13, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => TypeCalibration(e.Value as string)));
        builder.AddAttribute(14, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, e =>
        {
            if (e.Key is "Enter" or "Escape")
            {
                FinishCalibration(request, accept: e.Key == "Enter");
            }
        }));
        builder.CloseElement();
        builder.OpenElement(15, "div");
        builder.OpenElement(16, "button");
        builder.AddAttribute(17, "type", "button");
        builder.AddAttribute(18, "data-action", "calibration-cancel");
        builder.AddAttribute(19, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => FinishCalibration(request, accept: false)));
        builder.AddContent(20, Text("common.cancel"));
        builder.CloseElement();
        builder.OpenElement(21, "button");
        builder.AddAttribute(22, "type", "button");
        builder.AddAttribute(23, "data-action", "calibration-ok");
        builder.AddAttribute(24, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => FinishCalibration(request, accept: true)));
        builder.AddContent(25, Text("common.ok"));
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }

    /// <summary>One question of the calibration box: the line drawn, its message (the reason when OK was refused), what was typed, and the answer.</summary>
    private sealed class CalibrationRequest(MeasureCalibrationEventArgs args, string message)
    {
        public MeasureCalibrationEventArgs Args { get; } = args;

        public string Message { get; set; } = message;

        public string? Text { get; set; }

        public TaskCompletionSource<MeasureScale?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
