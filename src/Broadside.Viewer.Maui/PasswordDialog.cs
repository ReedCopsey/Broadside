using Broadside.Security;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Entry = Microsoft.Maui.Controls.Entry;

namespace Broadside.Viewer.Maui;

/// <summary>
/// The password sheet a <see cref="PdfView"/> shows for an encrypted document (its default <see cref="PdfView.PasswordPrompt"/>,
/// issue #664), a page shown modally (a page sheet on iOS): a message, a password field, OK and Cancel.
/// </summary>
/// <remarks>ISO 32000-2 §7.6.4.1. The password is read once (<see cref="TakePassword"/>) and the field is cleared.</remarks>
internal sealed class PasswordDialog : ContentPage
{
    private bool _accepted;
    private bool _finished;

    public PasswordDialog(string? documentName, PdfPasswordFailure failure, int attempt, IDocumentViewer? viewer = null)
    {
        IViewerStrings? strings = viewer?.Strings;
        System.Globalization.CultureInfo? culture = viewer?.Culture;
        string Text(string key) => ViewerStrings.Resolve(strings, key, culture);
        Title = Text("password.title");
        FlowDirection = ViewerStrings.IsRightToLeft(culture ?? System.Globalization.CultureInfo.CurrentUICulture) ? Microsoft.Maui.FlowDirection.RightToLeft : Microsoft.Maui.FlowDirection.LeftToRight;
        On<iOS>().SetModalPresentationStyle(UIModalPresentationStyle.PageSheet);
        Message = new Label { Text = FileFlows.PasswordMessage(documentName, failure, attempt, strings, culture), LineBreakMode = Microsoft.Maui.LineBreakMode.WordWrap };
        Box = new Entry { IsPassword = true, Placeholder = Text("password.box.name"), AutomationId = "password", ReturnType = Microsoft.Maui.ReturnType.Done };
        SemanticProperties.SetDescription(Box, Text("password.box.name"));
        Box.Completed += (_, _) => Finish(accept: true);
        OkButton = new Button { Text = Text("common.ok"), AutomationId = "password-ok" };
        OkButton.Clicked += (_, _) => Finish(accept: true);
        var cancel = new Button { Text = Text("common.cancel"), AutomationId = "password-cancel" };
        cancel.Clicked += (_, _) => Finish(accept: false);
        var buttons = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.End, Children = { cancel, OkButton } };
        Content = new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { Message, Box, buttons } };
        Appearing += (_, _) => Box.Focus();
    }

    /// <summary>Raised once, when OK or Cancel ends the sheet.</summary>
    public event EventHandler? Completed;

    /// <summary>Gets the message (tests).</summary>
    internal Label Message { get; }

    /// <summary>Gets the password field (tests).</summary>
    internal Entry Box { get; }

    /// <summary>Gets the OK button (tests).</summary>
    internal Button OkButton { get; }

    /// <summary>Ends the sheet as OK or Cancel does.</summary>
    internal void Finish(bool accept)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        _accepted = accept;
        Completed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Returns the password typed when OK ended the sheet, or <see langword="null"/> when it was canceled, and clears the field.</summary>
    internal string? TakePassword()
    {
        string? password = _accepted ? Box.Text ?? string.Empty : null;
        Box.Text = string.Empty;
        _accepted = false;
        return password;
    }

    /// <inheritdoc/>
    protected override bool OnBackButtonPressed()
    {
        Finish(accept: false);
        return true;
    }
}
