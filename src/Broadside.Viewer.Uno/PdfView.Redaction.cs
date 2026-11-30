using Microsoft.UI.Xaml.Controls;

namespace Broadside.Viewer.Uno;

/// <content>The redaction mode (#653): marks made with the Redact tool or the search panel, a preview, and applying them with a confirmation, the redacted file opened in place.</content>
public sealed partial class PdfView
{
    /// <summary>
    /// Raised before redaction marks are applied: answer with <see cref="RedactionConfirmationEventArgs.Confirmed"/>, or with
    /// <see cref="RedactionConfirmationEventArgs.PendingConfirmation"/> for the app's own dialog. With no handler the view asks with
    /// a content dialog, which states that applying cannot be undone, the pages affected, and the signature and form-field warnings.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public event EventHandler<RedactionConfirmationEventArgs>? RedactionConfirmationRequested;

    /// <summary>
    /// Gets the redaction mode of the open document, or <see langword="null"/> while nothing is open: the marks, their style and the
    /// preview (<see cref="RedactionSession.IsPreviewing"/>). The <see cref="AnnotationToolKind.Redact"/> tool marks through it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public RedactionSession? Redaction => _controller.Redaction;

    /// <summary>
    /// Asks for confirmation, then applies every redaction mark: the content under them is removed, the redacted file is written to
    /// <paramref name="output"/> as a full save, and the view shows it in place of the document, at the same page and zoom. Applying
    /// cannot be undone. A failure is raised as <see cref="Error"/> and leaves the document as it was.
    /// </summary>
    /// <param name="output">The stream the redacted file is written to (the app saves it where the user chooses).</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>What was removed, or <see langword="null"/> when there were no marks, the user declined, or applying failed.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.23 and §7.5.6: never an incremental update, which would keep the removed content in the file.</remarks>
    public async Task<RedactionResult?> ApplyRedactionsAsync(System.IO.Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (Redaction is not { } redaction)
        {
            return null;
        }

        try
        {
            RedactionConfirmation confirmation = redaction.GetConfirmation();
            if (confirmation.MarkCount == 0 || !await ConfirmRedactionAsync(confirmation).ConfigureAwait(true))
            {
                return null;
            }
            ++_openGeneration;

            RedactionResult result = await _controller.ApplyRedactionsAsync(output, Options, cancellationToken).ConfigureAwait(true);
            return result;
        }
#pragma warning disable CA1031 // the host hears why the redaction was not applied
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
            return null;
        }
    }

    private async Task<bool> ConfirmRedactionAsync(RedactionConfirmation confirmation)
    {
        if (RedactionConfirmationRequested is { } requested)
        {
            var e = new RedactionConfirmationEventArgs(confirmation);
            requested(this, e);
            return e.PendingConfirmation is { } pending ? await pending.ConfigureAwait(true) : e.Confirmed;
        }

        return await ShowRedactionConfirmationAsync(confirmation).ConfigureAwait(true);
    }

    private async Task<bool> ShowRedactionConfirmationAsync(RedactionConfirmation confirmation)
    {
        if (XamlRoot is not { } root)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = confirmation.TitleFor(TextTable, TextCulture),
            Content = new TextBlock { Text = confirmation.MessageFor(TextTable, TextCulture), TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap },
            PrimaryButtonText = ShellText.Get(this, "common.apply"),
            CloseButtonText = ShellText.Get(this, "common.cancel"),
            FlowDirection = ShellText.IsRightToLeft(this) ? Microsoft.UI.Xaml.FlowDirection.RightToLeft : Microsoft.UI.Xaml.FlowDirection.LeftToRight,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = root,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
