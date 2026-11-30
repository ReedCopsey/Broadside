using System.Globalization;
using Broadside.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Broadside.Viewer.Blazor;

/// <content>Opening a picked file, downloading, the password overlay and the closing guard (issue #664).</content>
public sealed partial class PdfViewer : IDocumentFiles
{
    private readonly FileFlows _files = new();
    private OverlayPrompt? _overlayPrompt;
    private PasswordRequest? _password;
    private ElementReference _passwordInput;
    private bool _focusPassword;
    private TaskCompletionSource<bool>? _filePicked;
    private string? _pickedName;

    /// <summary>
    /// Gets or sets the callback raised before the viewer closes or replaces its open document, with whether it has unsaved edits: when
    /// <see cref="Source"/> or <see cref="Session"/> changes (too late to cancel), and when <see cref="OpenFileAsync"/> is about to show
    /// the browser's file picker (setting <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> keeps the document).
    /// </summary>
    /// <remarks>Not a spec feature (issue #664).</remarks>
    [Parameter]
    public EventCallback<DocumentClosingEventArgs> OnClosing { get; set; }

    /// <summary>
    /// Gets or sets what asks for the password of an encrypted document when <see cref="Options"/> name no
    /// <see cref="ViewerOptions.PasswordPrompt"/> (the viewer sets it on them); <see langword="null"/>, the default, shows a password box
    /// over the viewer. A canceled prompt fails the open through <see cref="OnError"/> with a <see cref="PdfPasswordException"/>.
    /// </summary>
    /// <remarks>
    /// ISO 32000-2 §7.6.4.1. A remote <see cref="Source"/> is prompted for only when the options name no engine (the password goes
    /// into the engine built from <see cref="ViewerOptions.DocumentOptions"/>). A document encrypted for certificate recipients is
    /// never prompted for.
    /// </remarks>
    [Parameter]
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>Gets a value indicating whether the password box is showing (tests).</summary>
    internal bool IsAskingForPassword => _password is not null;

    /// <summary>
    /// Shows the browser's file picker for a PDF file, after <see cref="OnClosing"/> (which may cancel), reads the chosen file into
    /// memory and shows it in place of the open document; the viewer owns that session. Its password is prompted for.
    /// </summary>
    /// <param name="cancellationToken">Unused: the picker cannot be closed from code.</param>
    /// <returns>Whether a file was chosen and opened; a failed open is reported through <see cref="OnError"/>.</returns>
    /// <remarks>Not a spec feature (issue #664). Call it from a user gesture (a click): browsers open pickers only then.</remarks>
    public async Task<bool> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        if (_controller is null || !_attached || !await AnnounceClosingAsync(canCancel: true).ConfigureAwait(true))
        {
            return false;
        }

        var picked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _filePicked = picked;
        if (!await ViewerInterop.PickFile(_controller.ElementId).ConfigureAwait(true))
        {
            picked.TrySetResult(false);
        }

        bool opened = await picked.Task.ConfigureAwait(true);
        if (!opened)
        {
            _files.Reset();
        }

        return opened;
    }

    /// <summary>
    /// Saves the open document (<see cref="DocumentSession.SaveAsync(Stream, CancellationToken)"/>: an incremental
    /// update by default, a complete file for a remote document) and hands it to the browser as a download named
    /// <paramref name="fileName"/>, through a <c>Blob</c>. <see cref="DocumentSession.IsModified"/> is <see langword="false"/> after.
    /// </summary>
    /// <param name="fileName">The download's file name, such as <c>report.pdf</c>.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved; a failed save is reported through <see cref="OnError"/> and leaves the document modified.</returns>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is empty.</exception>
    /// <remarks>ISO 32000-2 §7.5.6. The file is built in memory before the download starts.</remarks>
    public async Task<bool> DownloadAsync(string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        if (_controller?.Session is not { } session)
        {
            return false;
        }

        try
        {
            using var buffer = new MemoryStream();
            await session.SaveAsync(buffer, cancellationToken).ConfigureAwait(true);
            ViewerInterop.Download(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), fileName, "application/pdf");
            return true;
        }
#pragma warning disable CA1031 // reported to the host
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            ReportError(exception);
            return false;
        }
    }

    /// <summary>Downloads the open document (<see cref="DownloadAsync"/>) under its own file name, or <c>document.pdf</c>.</summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>Whether the document was saved.</returns>
    /// <remarks>ISO 32000-2 §7.5.6. Issue #664.</remarks>
    public Task<bool> SaveAsAsync(CancellationToken cancellationToken = default) =>
        DownloadAsync(FileFlows.SuggestedFileName(_pickedName ?? (_controller?.Session is null ? null : Source?.OriginalString)), cancellationToken);

    /// <summary>Raises <see cref="OnClosing"/> for the open document once; <see langword="false"/> when a cancelable close was canceled.</summary>
    private async Task<bool> AnnounceClosingAsync(bool canCancel)
    {
        DocumentClosingEventArgs? raised = null;
        bool keep = _files.AnnounceClosing(_controller?.Session, canCancel, args => raised = args);
        if (raised is null)
        {
            return keep;
        }

        if (OnClosing.HasDelegate)
        {
            await OnClosing.InvokeAsync(raised).ConfigureAwait(true); // the guard has recorded the close: undo that when it is canceled
        }

        if (canCancel && raised.Cancel)
        {
            _files.Reset();
            return false;
        }

        return true;
    }

    private void RenderFileInput(RenderTreeBuilder builder)
    {
        builder.OpenRegion(40);
        builder.OpenComponent<InputFile>(0);
        builder.AddAttribute(1, "class", "bs-file-input");
        builder.AddAttribute(2, "accept", ".pdf,application/pdf");
        builder.AddAttribute(3, "hidden", true);
        builder.AddAttribute(4, "tabindex", "-1");
        builder.AddAttribute(5, "aria-hidden", "true");
        builder.AddAttribute(6, nameof(InputFile.OnChange), EventCallback.Factory.Create<InputFileChangeEventArgs>(this, OnFilePickedAsync));
        builder.CloseComponent();
        builder.CloseRegion();
    }

    private async Task OnFilePickedAsync(InputFileChangeEventArgs e)
    {
        TaskCompletionSource<bool>? waiting = _filePicked;
        _filePicked = null;
        bool opened = false;
        if (_controller is not null && e.FileCount > 0)
        {
            IBrowserFile file = e.File;
            try
            {
                var bytes = new MemoryStream();
                Stream stream = file.OpenReadStream(file.Size);
                await using (stream.ConfigureAwait(true))
                {
                    await stream.CopyToAsync(bytes).ConfigureAwait(true);
                }

                bytes.Position = 0;
                ViewerOptions options = await OpenOptionsAsync().ConfigureAwait(true);
                _error = null;
                _pickedName = file.Name;
                await _controller.OpenAsync(token => DocumentSession.OpenAsync(bytes, options, token), ownsSession: true, LayoutOptions).ConfigureAwait(true);
                opened = true;
            }
#pragma warning disable CA1031 // shown in the viewer and reported to the host
            catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
            {
                _pickedName = null;
                _error = Text("files.openError", exception.Message);
                ReportError(exception);
            }

            RequestRender();
        }

        waiting?.TrySetResult(opened);
    }

    // ---- The password box ----

    private Task<string?> AskForPasswordAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken)
    {
        _password?.Finish(accept: false);
        var request = new PasswordRequest(FileFlows.PasswordMessage(documentName ?? _pickedName, failure, attempt, Strings, Culture));
        _password = request;
        _focusPassword = true;
        CancellationTokenRegistration canceled = cancellationToken.Register(() => _ = InvokeAsync(() => FinishPassword(request, accept: false)));
        _ = request.Answer.Task.ContinueWith(_ => canceled.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        RequestRender();
        return request.Answer.Task;
    }

    /// <summary>Ends the password box as OK or Cancel does (the buttons, Enter, Escape and tests).</summary>
    internal void FinishPassword(bool accept)
    {
        if (_password is { } request)
        {
            FinishPassword(request, accept);
        }
    }

    /// <summary>Types into the password box (tests and its input event).</summary>
    internal void TypePassword(string? text)
    {
        if (_password is { } request)
        {
            request.Text = text;
        }
    }

    private void FinishPassword(PasswordRequest request, bool accept)
    {
        if (ReferenceEquals(_password, request))
        {
            _password = null;
            RequestRender();
        }

        request.Finish(accept);
    }

    private async Task FocusPasswordAsync()
    {
        if (_focusPassword && _password is not null)
        {
            _focusPassword = false;
            await _passwordInput.FocusAsync().ConfigureAwait(true);
        }
    }

    private void RenderPasswordPrompt(RenderTreeBuilder builder)
    {
        if (_password is not { } request)
        {
            return;
        }

        builder.OpenRegion(50);
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "bs-dialog bs-password");
        builder.AddAttribute(2, "role", "dialog");
        builder.AddAttribute(3, "aria-modal", "true");
        builder.AddAttribute(4, "aria-label", Text("password.title"));
        builder.AddAttribute(25, "dir", RightToLeft ? "rtl" : null); // the dialog follows the culture; the pages never do (#665)

        builder.OpenElement(5, "p");
        builder.AddContent(6, request.Message);
        builder.CloseElement();
        builder.OpenElement(7, "input");
        builder.AddAttribute(8, "type", "password");
        builder.AddAttribute(9, "aria-label", Text("password.box.name"));
        builder.AddAttribute(10, "autocomplete", "off");
        builder.AddAttribute(11, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => TypePassword(e.Value as string)));
        builder.AddAttribute(12, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, e =>
        {
            if (e.Key is "Enter" or "Escape")
            {
                FinishPassword(request, accept: e.Key == "Enter");
            }
        }));
        builder.AddElementReferenceCapture(13, element => _passwordInput = element);
        builder.CloseElement();
        builder.OpenElement(14, "div");
        builder.OpenElement(15, "button");
        builder.AddAttribute(16, "type", "button");
        builder.AddAttribute(17, "data-action", "password-cancel");
        builder.AddAttribute(18, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => FinishPassword(request, accept: false)));
        builder.AddContent(19, Text("common.cancel"));
        builder.CloseElement();
        builder.OpenElement(20, "button");
        builder.AddAttribute(21, "type", "button");
        builder.AddAttribute(22, "data-action", "password-ok");
        builder.AddAttribute(23, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => FinishPassword(request, accept: true)));
        builder.AddContent(24, Text("common.ok"));
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }

    /// <summary>One question of the password box: its message, what was typed (dropped once answered), and the answer.</summary>
    private sealed class PasswordRequest(string message)
    {
        public string Message { get; } = message;

        public string? Text { get; set; }

        public TaskCompletionSource<string?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Finish(bool accept)
        {
            string? answer = accept ? Text ?? string.Empty : null;
            Text = null;
            Answer.TrySetResult(answer);
        }
    }

    /// <summary>The viewer's default password prompt: its in-component password box.</summary>
    private sealed class OverlayPrompt(PdfViewer viewer) : IPasswordPrompt
    {
        public ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken) =>
            new(viewer.AskForPasswordAsync(documentName, failure, attempt, cancellationToken));
    }
}
