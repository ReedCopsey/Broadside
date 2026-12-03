using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Broadside.Viewer.Blazor;

/// <content>The redaction mode (#653): marks made with the Redact tool or the search panel, a preview, and applying them with a confirmation, the redacted file opened in place.</content>
public sealed partial class PdfViewer
{
    private (RedactionConfirmation Confirmation, TaskCompletionSource<bool> Answer)? _redactionConfirmation;

    /// <summary>
    /// Gets or sets what runs before redaction marks are applied: answer with <see cref="RedactionConfirmationEventArgs.Confirmed"/>, or
    /// with <see cref="RedactionConfirmationEventArgs.PendingConfirmation"/> for the app's own dialog. Without it the viewer shows its own
    /// confirmation over the view, which states that applying cannot be undone, the pages affected, and the signature and form-field
    /// warnings.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    [Parameter]
    public EventCallback<RedactionConfirmationEventArgs> OnRedactionConfirmationRequested { get; set; }

    /// <summary>
    /// Gets the redaction mode of the open document, or <see langword="null"/> while nothing is open: the marks, their style and the
    /// preview (<see cref="RedactionSession.IsPreviewing"/>). The <see cref="AnnotationToolKind.Redact"/> tool marks through it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public RedactionSession? Redaction => _controller?.Redaction;

    /// <summary>
    /// Asks for confirmation, then applies every redaction mark: the content under them is removed, the redacted file is written to
    /// <paramref name="output"/> as a full save, and the viewer shows it in place of the document, at the same page and zoom. Applying
    /// cannot be undone. A failure goes to <see cref="OnError"/> and leaves the document as it was.
    /// </summary>
    /// <param name="output">The stream the redacted file is written to (the app hands it to the user as a download).</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>What was removed, or <see langword="null"/> when there were no marks, the user declined, or applying failed.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.23 and §7.5.6: never an incremental update, which would keep the removed content in the file.</remarks>
    public async Task<RedactionResult?> ApplyRedactionsAsync(System.IO.Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_controller is null || Redaction is not { } redaction)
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

            RedactionResult result = await _controller.ApplyRedactionsAsync(output, Options, cancellationToken).ConfigureAwait(true);
            RequestRender();
            return result;
        }
#pragma warning disable CA1031 // the host hears why the redaction was not applied
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            ReportError(exception);
            return null;
        }
    }

    private async Task<bool> ConfirmRedactionAsync(RedactionConfirmation confirmation)
    {
        if (OnRedactionConfirmationRequested.HasDelegate)
        {
            var e = new RedactionConfirmationEventArgs(confirmation);
            await OnRedactionConfirmationRequested.InvokeAsync(e).ConfigureAwait(true);
            return e.PendingConfirmation is { } pending ? await pending.ConfigureAwait(true) : e.Confirmed;
        }

        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _redactionConfirmation = (confirmation, answer);
        RequestRender();
        return await answer.Task.ConfigureAwait(true);
    }

    private void AnswerRedaction(bool confirmed)
    {
        if (_redactionConfirmation is { } pending)
        {
            _redactionConfirmation = null;
            RequestRender();
            pending.Answer.TrySetResult(confirmed);
        }
    }

    private void RenderRedactionConfirmation(RenderTreeBuilder builder)
    {
        if (_redactionConfirmation is not { } pending)
        {
            return;
        }

        builder.OpenElement(40, "div");
        builder.AddAttribute(41, "class", "bs-dialog bs-redaction-dialog"); // bs-dialog: the viewer leaves its pointer and key input alone (#810)
        builder.AddAttribute(42, "role", "alertdialog");
        builder.AddAttribute(43, "aria-modal", "true");
        builder.AddAttribute(44, "aria-label", pending.Confirmation.TitleFor(Strings, Culture));
        builder.AddAttribute(59, "dir", RightToLeft ? "rtl" : null); // the dialog follows the culture (#665)
        builder.AddAttribute(45, "style", "position:absolute;inset:0;margin:auto;max-width:420px;height:fit-content;background:var(--broadside-chrome,#f3f3f5);color:var(--broadside-chrome-text,#1f1f23);padding:12px;border:1px solid #888;box-shadow:0 4px 16px rgba(0,0,0,.3);z-index:10;font:14px system-ui,sans-serif");
        builder.OpenElement(46, "p");
        builder.AddContent(47, pending.Confirmation.MessageFor(Strings, Culture));
        builder.CloseElement();
        builder.OpenElement(48, "div");
        builder.AddAttribute(49, "style", "display:flex;gap:8px;justify-content:flex-end");
        builder.OpenElement(50, "button");
        builder.AddAttribute(51, "type", "button");
        builder.AddAttribute(52, "autofocus", true);
        builder.AddAttribute(53, "onclick", EventCallback.Factory.Create(this, () => AnswerRedaction(false)));
        builder.AddContent(54, Text("common.cancel"));
        builder.CloseElement();
        builder.OpenElement(55, "button");
        builder.AddAttribute(56, "type", "button");
        builder.AddAttribute(57, "onclick", EventCallback.Factory.Create(this, () => AnswerRedaction(true)));
        builder.AddContent(58, Text("common.apply"));
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}
