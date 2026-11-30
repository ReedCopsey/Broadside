using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Broadside.Security;

namespace Broadside.Viewer.Wpf;

/// <summary>
/// The modal password box a <see cref="PdfView"/> shows for an encrypted document (its default <see cref="PdfView.PasswordPrompt"/>,
/// issue #664): a message, a password field, OK and Cancel.
/// </summary>
/// <remarks>ISO 32000-2 §7.6.4.1. The password is read once (<see cref="TakePassword"/>) and the field is cleared.</remarks>
internal sealed class PasswordDialog : Window
{
    private bool _accepted;

    public PasswordDialog(string? documentName, PdfPasswordFailure failure, int attempt, IDocumentViewer viewer)
    {
        Title = viewer.GetText("password.title");
        FlowDirection = viewer.IsRightToLeft() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        Message = new TextBlock { Text = FileFlows.PasswordMessage(documentName, failure, attempt, viewer.Strings, viewer.Culture), TextWrapping = TextWrapping.Wrap, MaxWidth = 360, Margin = new Thickness(0, 0, 0, 8) };
        Box = new PasswordBox { MinWidth = 260 };
        AutomationProperties.SetName(Box, viewer.GetText("password.box.name"));
        OkButton = new Button { Content = viewer.GetText("common.ok"), Padding = new Thickness(16, 4, 16, 4), IsDefault = true };
        OkButton.Click += (_, _) => Finish(accept: true);
        var cancel = new Button { Content = viewer.GetText("common.cancel"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        cancel.Click += (_, _) => Finish(accept: false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(OkButton);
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

    /// <summary>Gets the password field (tests).</summary>
    internal PasswordBox Box { get; }

    /// <summary>Gets the OK button (tests).</summary>
    internal Button OkButton { get; }

    /// <summary>Ends the dialog as OK or Cancel does; closes it when it is shown.</summary>
    internal void Finish(bool accept)
    {
        _accepted = accept;
        if (IsVisible)
        {
            DialogResult = accept;
        }
    }

    /// <summary>Returns the password typed when OK ended the dialog, or <see langword="null"/> when it was canceled, and clears the field.</summary>
    internal string? TakePassword()
    {
        string? password = _accepted ? Box.Password : null;
        Box.Clear();
        _accepted = false;
        return password;
    }
}
