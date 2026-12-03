using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Broadside.Viewer.Blazor;

/// <content>The content-editing mode's warning before the first change to a signed document (#807).</content>
public sealed partial class PdfViewer
{
    private (SignedDocumentEditingEventArgs Warning, TaskCompletionSource<bool> Answer)? _signedWarning;

    /// <summary>
    /// Gets or sets what runs before the first change to a signed document's content in the content-editing mode: changing the
    /// content invalidates the signatures. Set <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> to refuse the change, or
    /// <see cref="SignedDocumentEditingEventArgs.PendingConfirmation"/> for the app's own dialog. Without it the viewer shows its own
    /// warning over the view, Cancel being focused.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    [Parameter]
    public EventCallback<SignedDocumentEditingEventArgs> OnSignedDocumentEditing { get; set; }

    private void InitializeContentEditing(ViewerController controller) =>
        controller.SignedDocumentEditing += (_, e) => e.PendingConfirmation = AskSignedDocumentEditingAsync(e);

    private async Task<bool> AskSignedDocumentEditingAsync(SignedDocumentEditingEventArgs warning)
    {
        if (OnSignedDocumentEditing.HasDelegate)
        {
            var e = new SignedDocumentEditingEventArgs(warning.Title, warning.Message, warning.ConfirmText);
            await OnSignedDocumentEditing.InvokeAsync(e).ConfigureAwait(true);
            return !e.Cancel && (e.PendingConfirmation is not { } pending || await pending.ConfigureAwait(true));
        }

        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _signedWarning?.Answer.TrySetResult(false);
        _signedWarning = (warning, answer);
        RequestRender();
        return await answer.Task.ConfigureAwait(true);
    }

    private void AnswerSignedWarning(bool confirmed)
    {
        if (_signedWarning is { } pending)
        {
            _signedWarning = null;
            RequestRender();
            pending.Answer.TrySetResult(confirmed);
        }
    }

    private void RenderSignedWarning(RenderTreeBuilder builder)
    {
        if (_signedWarning is not { } pending)
        {
            return;
        }

        // The theme's chrome colors (ViewerTheme, through the CSS custom properties the view sets), like the redaction confirmation.
        builder.OpenRegion(60);
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "bs-signed-warning");
        builder.AddAttribute(2, "role", "alertdialog");
        builder.AddAttribute(3, "aria-modal", "true");
        builder.AddAttribute(4, "aria-label", pending.Warning.Title);
        builder.AddAttribute(5, "dir", RightToLeft ? "rtl" : null);
        builder.AddAttribute(6, "style", "position:absolute;inset:0;margin:auto;max-width:420px;height:fit-content;background:var(--broadside-chrome,#f3f3f5);color:var(--broadside-chrome-text,#1f1f23);padding:12px;border:1px solid var(--broadside-accent,#888);box-shadow:0 4px 16px rgba(0,0,0,.3);z-index:10;font:14px system-ui,sans-serif");
        builder.OpenElement(7, "p");
        builder.AddAttribute(8, "style", "font-weight:600;margin:0 0 8px");
        builder.AddContent(9, pending.Warning.Title);
        builder.CloseElement();
        builder.OpenElement(10, "p");
        builder.AddContent(11, pending.Warning.Message);
        builder.CloseElement();
        builder.OpenElement(12, "div");
        builder.AddAttribute(13, "style", "display:flex;gap:8px;justify-content:flex-end");
        builder.OpenElement(14, "button");
        builder.AddAttribute(15, "type", "button");
        builder.AddAttribute(16, "autofocus", true);
        builder.AddAttribute(17, "onclick", EventCallback.Factory.Create(this, () => AnswerSignedWarning(false)));
        builder.AddContent(18, Text("common.cancel"));
        builder.CloseElement();
        builder.OpenElement(19, "button");
        builder.AddAttribute(20, "type", "button");
        builder.AddAttribute(21, "onclick", EventCallback.Factory.Create(this, () => AnswerSignedWarning(true)));
        builder.AddContent(22, pending.Warning.ConfirmText);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }
}
