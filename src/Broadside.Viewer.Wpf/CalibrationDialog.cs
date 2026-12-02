using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Broadside.Viewer.Wpf;

/// <summary>
/// The modal box a <see cref="PdfView"/> shows after a calibration line is drawn (#667): the line's length at the current scale, a
/// field for its real length and unit (such as <c>10 ft</c>), OK and Cancel. OK with text that is not a length says so and stays open.
/// </summary>
/// <remarks>ISO 32000-2 §12.9.1.</remarks>
internal sealed class CalibrationDialog : Window
{
    private readonly IDocumentViewer _viewer;

    public CalibrationDialog(MeasureCalibrationEventArgs request, IDocumentViewer viewer)
    {
        _viewer = viewer;
        Title = viewer.GetText("measure.calibrate.title");
        FlowDirection = viewer.IsRightToLeft() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        Message = new TextBlock { Text = viewer.GetText("measure.calibrate.message", request.Measured), TextWrapping = TextWrapping.Wrap, MaxWidth = 360, Margin = new Thickness(0, 0, 0, 8) };
        Box = new TextBox { MinWidth = 260 };
        AutomationProperties.SetName(Box, viewer.GetText("measure.calibrate.box.name"));
        var ok = new Button { Content = viewer.GetText("common.ok"), Padding = new Thickness(16, 4, 16, 4), IsDefault = true };
        ok.Click += (_, _) => Accept();
        var cancel = new Button { Content = viewer.GetText("common.cancel"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(Message);
        root.Children.Add(Box);
        root.Children.Add(buttons);
        Content = root;
        Loaded += (_, _) => Box.Focus();
    }

    /// <summary>Gets the message (tests).</summary>
    internal TextBlock Message { get; }

    /// <summary>Gets the length field (tests).</summary>
    internal TextBox Box { get; }

    /// <summary>Gets the length and unit OK accepted, or null.</summary>
    internal (double Value, string Unit)? Length { get; private set; }

    /// <summary>Reads the field as OK does: a length closes the dialog, anything else shows why and keeps it open.</summary>
    internal bool Accept()
    {
        if (!MeasureScale.TryParseLength(Box.Text, _viewer.Culture, out double length, out string unit))
        {
            Message.Text = _viewer.GetText("measure.calibrate.invalid");
            return false;
        }

        Length = (length, unit);
        if (IsVisible)
        {
            DialogResult = true;
        }

        return true;
    }
}
