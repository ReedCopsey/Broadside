using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Entry = Microsoft.Maui.Controls.Entry;

namespace Broadside.Viewer.Maui;

/// <summary>
/// The sheet a <see cref="PdfView"/> shows after a calibration line is drawn (#667), a page shown modally (a page sheet on iOS): the
/// line's length at the current scale, a field for its real length and unit (such as <c>10 ft</c>), OK and Cancel. OK with text that is
/// not a length says so and stays open.
/// </summary>
/// <remarks>ISO 32000-2 §12.9.1.</remarks>
internal sealed class CalibrationDialog : ContentPage
{
    private readonly IViewerStrings? _strings;
    private readonly System.Globalization.CultureInfo? _culture;
    private bool _finished;

    public CalibrationDialog(MeasureCalibrationEventArgs request, IDocumentViewer? viewer = null)
    {
        _strings = viewer?.Strings;
        _culture = viewer?.Culture;
        Title = Text("measure.calibrate.title");
        FlowDirection = ViewerStrings.IsRightToLeft(_culture ?? System.Globalization.CultureInfo.CurrentUICulture) ? Microsoft.Maui.FlowDirection.RightToLeft : Microsoft.Maui.FlowDirection.LeftToRight;
        On<iOS>().SetModalPresentationStyle(UIModalPresentationStyle.PageSheet);
        Message = new Label { Text = ViewerStrings.Resolve(_strings, "measure.calibrate.message", _culture, request.Measured), LineBreakMode = Microsoft.Maui.LineBreakMode.WordWrap };
        Box = new Entry { Placeholder = Text("measure.calibrate.box.name"), AutomationId = "calibration-length", ReturnType = Microsoft.Maui.ReturnType.Done };
        SemanticProperties.SetDescription(Box, Text("measure.calibrate.box.name"));
        Box.Completed += (_, _) => Accept();
        var ok = new Button { Text = Text("common.ok"), AutomationId = "calibration-ok" };
        ok.Clicked += (_, _) => Accept();
        var cancel = new Button { Text = Text("common.cancel"), AutomationId = "calibration-cancel" };
        cancel.Clicked += (_, _) => Finish();
        var buttons = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.End, Children = { cancel, ok } };
        Content = new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { Message, Box, buttons } };
        Appearing += (_, _) => Box.Focus();
    }

    /// <summary>Raised once, when OK with a length or Cancel ends the sheet.</summary>
    public event EventHandler? Completed;

    /// <summary>Gets the message (tests).</summary>
    internal Label Message { get; }

    /// <summary>Gets the length field (tests).</summary>
    internal Entry Box { get; }

    /// <summary>Gets the length and unit OK accepted, or null.</summary>
    internal (double Value, string Unit)? Length { get; private set; }

    /// <summary>Reads the field as OK does: a length ends the sheet, anything else shows why and keeps it open.</summary>
    internal bool Accept()
    {
        if (!MeasureScale.TryParseLength(Box.Text, _culture, out double length, out string unit))
        {
            Message.Text = Text("measure.calibrate.invalid");
            return false;
        }

        Length = (length, unit);
        Finish();
        return true;
    }

    /// <inheritdoc/>
    protected override bool OnBackButtonPressed()
    {
        Finish();
        return true;
    }

    private string Text(string key) => ViewerStrings.Resolve(_strings, key, _culture);

    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Completed?.Invoke(this, EventArgs.Empty);
    }
}
