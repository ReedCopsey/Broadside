using Microsoft.UI.Xaml.Controls;

namespace Broadside.Viewer.Uno;

/// <content>The content-editing mode's warning before the first change to a signed document (#807).</content>
public sealed partial class PdfView
{
    /// <summary>
    /// Raised before the first change to a signed document's content in the content-editing mode: changing the content invalidates
    /// the signatures. Set <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> to refuse the change, or
    /// <see cref="SignedDocumentEditingEventArgs.PendingConfirmation"/> for the app's own dialog. With no handler the view asks with a
    /// content dialog, Cancel being the default.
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
        // The dialog opens after the input that asked has been handled, not from inside it.
        await Task.Yield();
        if (XamlRoot is not { } root)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = warning.Title,
            Content = new TextBlock { Text = warning.Message, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap },
            PrimaryButtonText = warning.ConfirmText,
            CloseButtonText = ShellText.Get(this, "common.cancel"),
            FlowDirection = ShellText.IsRightToLeft(this) ? Microsoft.UI.Xaml.FlowDirection.RightToLeft : Microsoft.UI.Xaml.FlowDirection.LeftToRight,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = root,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
