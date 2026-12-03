using System.Drawing;
using System.Windows.Forms;
using Broadside.Security;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// The modal password box a <see cref="PdfView"/> shows for an encrypted document (its default <see cref="PdfView.PasswordPrompt"/>,
/// issue #664): a message, a password field, OK and Cancel.
/// </summary>
/// <remarks>ISO 32000-2 §7.6.4.1. The password is read once (<see cref="TakePassword"/>) and the field is cleared.</remarks>
internal sealed class PasswordDialog : Form
{
    private bool _accepted;

    public PasswordDialog(string? documentName, PdfPasswordFailure failure, int attempt, IDocumentViewer viewer)
    {
        Text = viewer.GetText("password.title");
        RightToLeft = viewer.IsRightToLeft() ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = viewer.IsRightToLeft();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new Padding(12);

        Message = new Label
        {
            Text = FileFlows.PasswordMessage(documentName, failure, attempt, viewer.Strings, viewer.Culture),
            AutoSize = true,
            MaximumSize = new Size(360, 0),
            Margin = new Padding(0, 0, 0, 8),
        };
        Box = new TextBox { UseSystemPasswordChar = true, Width = 260, AccessibleName = viewer.GetText("password.box.name"), Margin = new Padding(0) };
        OkButton = new Button { Text = viewer.GetText("common.ok"), AutoSize = true, DialogResult = DialogResult.OK };
        OkButton.Click += (_, _) => _accepted = true;
        var cancel = new Button { Text = viewer.GetText("common.cancel"), AutoSize = true, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
        cancel.Click += (_, _) => _accepted = false;
        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 0),
            WrapContents = false,
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(OkButton);

        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        root.Controls.Add(Message, 0, 0);
        root.Controls.Add(Box, 0, 1);
        root.Controls.Add(buttons, 0, 2);
        Controls.Add(root);
        AcceptButton = OkButton;
        CancelButton = cancel;
        Shown += (_, _) => Box.Focus();
    }

    /// <summary>Gets the message (tests).</summary>
    internal Label Message { get; }

    /// <summary>Gets the password field (tests).</summary>
    internal TextBox Box { get; }

    /// <summary>Gets the OK button (tests).</summary>
    internal Button OkButton { get; }

    /// <summary>Ends the dialog as OK or Cancel does; closes it when it is shown.</summary>
    internal void Finish(bool accept)
    {
        _accepted = accept;
        if (Visible)
        {
            DialogResult = accept ? DialogResult.OK : DialogResult.Cancel;
        }
    }

    /// <summary>Returns the password typed when OK ended the dialog, or <see langword="null"/> when it was canceled, and clears the field.</summary>
    internal string? TakePassword()
    {
        string? password = _accepted ? Box.Text : null;
        Box.Clear();
        _accepted = false;
        return password;
    }
}
