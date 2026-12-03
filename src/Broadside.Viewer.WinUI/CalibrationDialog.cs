using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Broadside.Viewer.WinUI;

/// <summary>
/// The content dialog a <see cref="PdfView"/> shows after a calibration line is drawn (#667): the line's length at the current scale, a
/// field for its real length and unit (such as <c>10 ft</c>), OK and Cancel. OK with text that is not a length says so and stays open.
/// </summary>
/// <remarks>ISO 32000-2 §12.9.1.</remarks>
internal sealed partial class CalibrationDialog : ContentDialog
{
    private readonly IDocumentViewer _viewer;

    public CalibrationDialog(MeasureCalibrationEventArgs request, IDocumentViewer viewer)
    {
        _viewer = viewer;
        Title = viewer.GetText("measure.calibrate.title");
        PrimaryButtonText = viewer.GetText("common.ok");
        CloseButtonText = viewer.GetText("common.cancel");
        FlowDirection = viewer.IsRightToLeft() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        DefaultButton = ContentDialogButton.Primary;
        Message = new TextBlock { Text = viewer.GetText("measure.calibrate.message", request.Measured), TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
        Box = new TextBox { MinWidth = 260 };
        AutomationProperties.SetName(Box, viewer.GetText("measure.calibrate.box.name"));
        var root = new StackPanel { Spacing = 8 };
        root.Children.Add(Message);
        root.Children.Add(Box);
        Content = root;
        PrimaryButtonClick += (_, e) => e.Cancel = !Accept();
        Opened += (_, _) => Box.Focus(FocusState.Programmatic);
    }

    /// <summary>Gets the message.</summary>
    internal TextBlock Message { get; }

    /// <summary>Gets the length field.</summary>
    internal TextBox Box { get; }

    /// <summary>Gets the length and unit OK accepted, or null.</summary>
    internal (double Value, string Unit)? Length { get; private set; }

    /// <summary>Reads the field as OK does: a length is kept, anything else shows why (and OK keeps the dialog open).</summary>
    internal bool Accept()
    {
        if (!MeasureScale.TryParseLength(Box.Text, _viewer.Culture, out double length, out string unit))
        {
            Message.Text = _viewer.GetText("measure.calibrate.invalid");
            return false;
        }

        Length = (length, unit);
        return true;
    }
}
