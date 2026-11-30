using Broadside.Security;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Broadside.Viewer.Uno;

/// <summary>
/// The password box a <see cref="PdfView"/> shows for an encrypted document (its default <see cref="PdfView.PasswordPrompt"/>,
/// issue #664), a content dialog: a message, a password field, OK and Cancel.
/// </summary>
/// <remarks>ISO 32000-2 §7.6.4.1. The password is read once (<see cref="TakePassword"/>) and the field is cleared.</remarks>
internal sealed partial class PasswordDialog : ContentDialog
{
    private bool _accepted;

    public PasswordDialog(string? documentName, PdfPasswordFailure failure, int attempt, IDocumentViewer? viewer = null)
    {
        Title = ShellText.Get(viewer, "password.title");
        PrimaryButtonText = ShellText.Get(viewer, "common.ok");
        CloseButtonText = ShellText.Get(viewer, "common.cancel");
        FlowDirection = ShellText.IsRightToLeft(viewer) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        DefaultButton = ContentDialogButton.Primary;
        Box = new PasswordBox { MinWidth = 260 };
        AutomationProperties.SetName(Box, ShellText.Get(viewer, "password.box.name"));
        var root = new StackPanel { Spacing = 8 };
        root.Children.Add(new TextBlock { Text = FileFlows.PasswordMessage(documentName, failure, attempt, viewer?.Strings, viewer?.Culture), TextWrapping = TextWrapping.Wrap, MaxWidth = 360 });
        root.Children.Add(Box);
        Content = root;
        PrimaryButtonClick += (_, _) => _accepted = true;
        Opened += (_, _) => Box.Focus(FocusState.Programmatic);
    }

    /// <summary>Gets the password field.</summary>
    internal PasswordBox Box { get; }

    /// <summary>Returns the password typed when OK ended the dialog, or <see langword="null"/> when it was canceled, and clears the field.</summary>
    internal string? TakePassword()
    {
        string? password = _accepted ? Box.Password : null;
        Box.Password = string.Empty;
        _accepted = false;
        return password;
    }
}
