using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Broadside.Viewer.Avalonia;

/// <content>The content-editing mode's warning before the first change to a signed document (#807).</content>
public sealed partial class PdfView
{
    /// <summary>
    /// Raised before the first change to a signed document's content in the content-editing mode: changing the content invalidates
    /// the signatures. Set <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> to refuse the change, or
    /// <see cref="SignedDocumentEditingEventArgs.PendingConfirmation"/> for the app's own dialog. With no handler the view asks with a
    /// modal window over the view's window, Cancel being the default.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    public event EventHandler<SignedDocumentEditingEventArgs>? SignedDocumentEditing;

    private void InitializeContentEditing() => Controller.SignedDocumentEditing += OnSignedDocumentEditing;

    private void OnSignedDocumentEditing(object? sender, SignedDocumentEditingEventArgs e)
    {
        if (SignedDocumentEditing is { } handler)
        {
            handler(this, e);
            return;
        }

        e.PendingConfirmation = ShowSignedDocumentWarningAsync(e);
    }

    private async Task<bool> ShowSignedDocumentWarningAsync(SignedDocumentEditingEventArgs warning)
    {
        // A small modal window: the warning, then Cancel (the default) and the button that edits anyway. It opens after the input
        // that asked has been handled, not from inside it.
        await Task.Yield();
        var dialog = new Window
        {
            Title = warning.Title,
            FlowDirection = ShellText.IsRightToLeft(this) ? global::Avalonia.Media.FlowDirection.RightToLeft : global::Avalonia.Media.FlowDirection.LeftToRight,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        bool confirmed = false;
        var edit = new Button { Content = warning.ConfirmText, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = ShellText.Get(this, "common.cancel"), IsDefault = true, IsCancel = true };
        edit.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(edit);
        var text = new TextBlock { Text = warning.Message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 420 };
        AutomationProperties.SetName(text, warning.Message);
        var content = new StackPanel { Margin = new Thickness(16) };
        content.Children.Add(text);
        content.Children.Add(buttons);
        dialog.Content = content;
        if (TopLevel.GetTopLevel(this) is Window owner)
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

        return confirmed;
    }
}
