using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Broadside.Security;

namespace Broadside.Viewer.Avalonia;

/// <summary>
/// The modal password box a <see cref="PdfView"/> shows for an encrypted document (its default <see cref="PdfView.PasswordPrompt"/>,
/// issue #664): a message, a password field, OK and Cancel.
/// </summary>
/// <remarks>ISO 32000-2 §7.6.4.1. The password is read once (<see cref="TakePassword"/>) and the field is cleared.</remarks>
internal sealed class PasswordDialog : Window
{
    private bool _accepted;

    public PasswordDialog(string? documentName, PdfPasswordFailure failure, int attempt, IDocumentViewer? viewer = null)
    {
        Title = ShellText.Get(viewer, "password.title");
        FlowDirection = ShellText.IsRightToLeft(viewer) ? global::Avalonia.Media.FlowDirection.RightToLeft : global::Avalonia.Media.FlowDirection.LeftToRight;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        Message = new TextBlock { Text = FileFlows.PasswordMessage(documentName, failure, attempt, viewer?.Strings, viewer?.Culture), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 360 };
        Box = new TextBox { PasswordChar = '•', MinWidth = 260 };
        AutomationProperties.SetName(Box, ShellText.Get(viewer, "password.box.name"));
        OkButton = new Button { Content = ShellText.Get(viewer, "common.ok"), IsDefault = true, MinWidth = 72 };
        OkButton.Click += (_, _) => Finish(accept: true);
        var cancel = new Button { Content = ShellText.Get(viewer, "common.cancel"), IsCancel = true, MinWidth = 72 };
        cancel.Click += (_, _) => Finish(accept: false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        buttons.Children.Add(OkButton);
        buttons.Children.Add(cancel);
        Content = new StackPanel { Margin = new Thickness(12), Spacing = 8, Children = { Message, Box, buttons } };
        Opened += (_, _) => Box.Focus();
    }

    /// <summary>Gets the message (tests).</summary>
    internal TextBlock Message { get; }

    /// <summary>Gets the password field (tests).</summary>
    internal TextBox Box { get; }

    /// <summary>Gets the OK button (tests).</summary>
    internal Button OkButton { get; }

    /// <summary>Ends the dialog as OK or Cancel does, and closes it.</summary>
    internal void Finish(bool accept)
    {
        _accepted = accept;
        Close();
    }

    /// <summary>Returns the password typed when OK ended the dialog, or <see langword="null"/> when it was canceled, and clears the field.</summary>
    internal string? TakePassword()
    {
        string? password = _accepted ? Box.Text ?? string.Empty : null;
        Box.Text = string.Empty;
        _accepted = false;
        return password;
    }
}
