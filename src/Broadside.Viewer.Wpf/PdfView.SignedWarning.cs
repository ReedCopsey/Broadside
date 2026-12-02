using System.Windows;

namespace Broadside.Viewer.Wpf;

/// <content>The content-editing mode's warning before the first change to a signed document (#807).</content>
public sealed partial class PdfView
{
    /// <summary>
    /// Raised before the first change to a signed document's content in the content-editing mode: changing the content invalidates
    /// the signatures. Set <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> to refuse the change, or
    /// <see cref="SignedDocumentEditingEventArgs.PendingConfirmation"/> for the app's own dialog. With no handler the view asks with a
    /// message box over the view's window, Cancel being the default.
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
        // The message box opens after the input that asked has been handled, not from inside it.
        await Task.Yield();
        Window? owner = Window.GetWindow(this);
        IDocumentViewer viewer = this;
        string message = warning.Message; // the title asks the question; the message box's own OK and Cancel answer it
        MessageBoxOptions flow = viewer.IsRightToLeft() ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None;
        MessageBoxResult answer = owner is null
            ? MessageBox.Show(message, warning.Title, MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel, flow)
            : MessageBox.Show(owner, message, warning.Title, MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel, flow);
        return answer == MessageBoxResult.OK;
    }
}
