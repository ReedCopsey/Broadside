using Broadside.Signatures;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Broadside.Viewer.Blazor;

/// <content>The signing flow (#639): the signature dialog, placement, and digital signing with the signed file opened in place.</content>
public sealed partial class PdfViewer
{
    private SignatureDialogModel? _signatureDialog;
    private (SignatureDialogModel Model, bool Digital)? _pendingSignature;

    /// <summary>
    /// Gets or sets what runs when the user activates an unsigned signature field, or a placement the app started with
    /// <see cref="SigningFlow.BeginPlacement"/> ends. Without it, the viewer shows its <see cref="SignatureDialog"/> for the field.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.5.5.</remarks>
    [Parameter]
    public EventCallback<SignaturePlacementEventArgs> OnSignatureRequested { get; set; }

    /// <summary>
    /// Gets or sets what runs before a digital signature is made from the signature dialog: supply the signer
    /// (<see cref="CertificateRequestedEventArgs.Signer"/>). The viewer never reads a certificate store; a browser app signs through a
    /// remote <see cref="IPdfSigner"/>, or prepares the signature with <see cref="SigningFlow.PrepareSignature"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    [Parameter]
    public EventCallback<CertificateRequestedEventArgs> OnCertificateRequested { get; set; }

    /// <summary>Gets the signing flow of the open document, or <see langword="null"/> while nothing is open.</summary>
    /// <remarks>ISO 32000-2 §12.8.1 and §12.7.5.5.</remarks>
    public SigningFlow? Signing => _controller?.Signing;

    /// <summary>
    /// Shows the signature dialog over the viewer and carries out its result: an electronic signature is placed as an annotation
    /// (undoable), a digital one is signed after <see cref="OnCertificateRequested"/> supplies the signer. Without a placement the user
    /// places the signature on a page after the dialog closes (a click, or a drag for the area).
    /// </summary>
    /// <param name="placement">Where the signature goes (an unsigned field), or <see langword="null"/> to place it afterwards.</param>
    /// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1.</remarks>
    public void ShowSignatureDialog(SignaturePlacement? placement = null)
    {
        if (Signing is not { } signing)
        {
            return;
        }

        _signatureDialog = new SignatureDialogModel(signing, placement);
        RequestRender();
    }

    /// <summary>
    /// Signs the open document digitally and shows the signed file in its place, at the same page and zoom. A failure, such as a signer
    /// that throws or a document whose signatures permit no changes, goes to <see cref="OnError"/> and leaves the document as it was.
    /// </summary>
    /// <param name="signer">The signer; the view never sees its private key.</param>
    /// <param name="request">The field or new area, the appearance and the signature's properties.</param>
    /// <param name="cancellationToken">Cancels the signing.</param>
    /// <returns>Whether the document was signed.</returns>
    /// <remarks>ISO 32000-2 §12.8.1: the signature is a new incremental revision; the viewer then owns the session over the signed file.</remarks>
    public async Task<bool> SignAsync(IPdfSigner signer, SigningRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(request);
        if (_controller is null)
        {
            return false;
        }

        try
        {
            await _controller.SignAsync(signer, request, Options, cancellationToken).ConfigureAwait(true);
            RequestRender();
            return true;
        }
#pragma warning disable CA1031 // the host hears why the document was not signed
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            ReportError(exception);
            return false;
        }
    }

    /// <summary>Carries out a finished dialog: places, or starts a placement first when the signature has no place yet.</summary>
    internal async Task CompleteSignatureAsync(SignatureDialogModel model, bool digital)
    {
        if (model.Placement is null && (!digital || model.HasSignature))
        {
            _pendingSignature = (model, digital);
            model.Flow.BeginPlacement();
            return;
        }

        try
        {
            if (!digital)
            {
                model.AddElectronic();
                return;
            }

            var request = new CertificateRequestedEventArgs(model.CreateRequest());
            await OnCertificateRequested.InvokeAsync(request).ConfigureAwait(true);
            if ((request.PendingSigner is { } pending ? await pending.ConfigureAwait(true) : request.Signer) is { } signer)
            {
                await SignAsync(signer, request.Request).ConfigureAwait(true);
            }
        }
#pragma warning disable CA1031 // the host hears why the signature was not placed
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            ReportError(exception);
        }
    }

    private void InitializeSigning(ViewerController controller)
    {
        controller.SignatureFieldRequested += (_, e) =>
        {
            if (OnSignatureRequested.HasDelegate)
            {
                _ = InvokeAsync(() => OnSignatureRequested.InvokeAsync(e));
            }
            else
            {
                _ = InvokeAsync(() => ShowSignatureDialog(e.Placement));
            }
        };
        controller.SignaturePlaced += (_, e) =>
        {
            if (_pendingSignature is { } pending)
            {
                _pendingSignature = null;
                pending.Model.Placement = e.Placement;
                _ = InvokeAsync(() => CompleteSignatureAsync(pending.Model, pending.Digital));
            }
            else if (OnSignatureRequested.HasDelegate)
            {
                _ = InvokeAsync(() => OnSignatureRequested.InvokeAsync(e));
            }
        };
    }

    private void RenderSignatureDialog(RenderTreeBuilder builder)
    {
        if (_signatureDialog is not { } model)
        {
            return;
        }

        builder.OpenComponent<SignatureDialog>(30);
        builder.AddAttribute(31, nameof(SignatureDialog.Model), model);
        builder.AddAttribute(33, nameof(SignatureDialog.Viewer), (IDocumentViewer)this);
        builder.AddAttribute(32, nameof(SignatureDialog.OnCompleted), EventCallback.Factory.Create<SignatureDialogResult>(this, async result =>
        {
            _signatureDialog = null;
            RequestRender();
            if (result != SignatureDialogResult.Canceled)
            {
                await CompleteSignatureAsync(model, result == SignatureDialogResult.Digital).ConfigureAwait(true);
            }
        }));
        builder.CloseComponent();
    }
}
