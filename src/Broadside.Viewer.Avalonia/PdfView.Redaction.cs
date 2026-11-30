using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Broadside.Viewer.Avalonia;

/// <content>The redaction mode (#653): marks made with the Redact tool or the search panel, a preview, and applying them with a confirmation, the redacted file opened in place.</content>
public sealed partial class PdfView
{
    /// <summary>
    /// Raised before redaction marks are applied: answer with <see cref="RedactionConfirmationEventArgs.Confirmed"/>, or with
    /// <see cref="RedactionConfirmationEventArgs.PendingConfirmation"/> for the app's own dialog. With no handler the view asks with
    /// a modal window over the view's window, which states that applying cannot be undone, the pages affected, and the signature and form-field warnings.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public event EventHandler<RedactionConfirmationEventArgs>? RedactionConfirmationRequested;

    /// <summary>
    /// Gets the redaction mode of the open document, or <see langword="null"/> while nothing is open: the marks, their style and the
    /// preview (<see cref="RedactionSession.IsPreviewing"/>). The <see cref="AnnotationToolKind.Redact"/> tool marks through it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public RedactionSession? Redaction => Controller.Redaction;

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

            RedactionResult result = await Controller.ApplyRedactionsAsync(output, Options, cancellationToken).ConfigureAwait(true);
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
        // A small modal window: the message, then Cancel (the default) and Apply.
        var dialog = new Window
        {
            Title = confirmation.TitleFor(TextTable, TextCulture),
            FlowDirection = ShellText.IsRightToLeft(this) ? global::Avalonia.Media.FlowDirection.RightToLeft : global::Avalonia.Media.FlowDirection.LeftToRight,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        bool confirmed = false;
        var apply = new Button { Content = ShellText.Get(this, "common.apply"), Margin = new Thickness(8, 0, 0, 0) };
        var cancel = new Button { Content = ShellText.Get(this, "common.cancel"), IsDefault = true, IsCancel = true };
        apply.Click += (_, _) =>
        {
            confirmed = true;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(apply);
        string message = confirmation.MessageFor(TextTable, TextCulture);
        var text = new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 420 };
        AutomationProperties.SetName(text, message);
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
