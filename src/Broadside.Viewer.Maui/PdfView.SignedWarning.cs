using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <content>The content-editing mode's warning before the first change to a signed document (#807).</content>
public sealed partial class PdfView
{
    /// <summary>
    /// Raised before the first change to a signed document's content in the content-editing mode: changing the content invalidates
    /// the signatures. Set <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> to refuse the change, or
    /// <see cref="SignedDocumentEditingEventArgs.PendingConfirmation"/> for the app's own dialog. With no handler the view asks with
    /// its page's alert.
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
        // The alert opens after the input that asked has been handled, not from inside it.
        await Task.Yield();
        Element? element = this;
        while (element is not null and not Page)
        {
            element = element.Parent;
        }

        return element is Page page
            && await page.DisplayAlertAsync(warning.Title, warning.Message, warning.ConfirmText, Text("common.cancel")).ConfigureAwait(true);
    }
}
