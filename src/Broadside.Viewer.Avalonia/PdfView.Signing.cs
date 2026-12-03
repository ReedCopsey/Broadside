using Avalonia.Controls;
using Avalonia.Threading;
using Broadside.Signatures;

namespace Broadside.Viewer.Avalonia;

/// <content>The signing flow (#639): the signature dialog, placement, and digital signing with the signed file opened in place.</content>
public sealed partial class PdfView
{
    private (SignatureDialogModel Model, bool Digital)? _pendingSignature;

    /// <summary>
    /// Raised when the user activates an unsigned signature field, or a placement the app started with
    /// <see cref="SigningFlow.BeginPlacement"/> ends. With no handler, the view shows its <see cref="SignatureDialog"/> for the field.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.5.5.</remarks>
    public event EventHandler<SignaturePlacementEventArgs>? SignatureRequested;

    /// <summary>
    /// Raised before a digital signature is made from the signature dialog: supply the signer (<see cref="CertificateRequestedEventArgs.Signer"/>),
    /// such as a <see cref="PdfCertificateSigner"/> for a certificate the app let the user pick. The view never reads a certificate store. When the user created a digital ID in the dialog
    /// (<see cref="ViewerOptions.DigitalIdCreation"/>), the signer is already a <see cref="PdfCertificateSigner"/> over it, which the
    /// handler may replace, or clear to cancel.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    public event EventHandler<CertificateRequestedEventArgs>? CertificateRequested;

    /// <summary>Gets the signing flow of the open document, or <see langword="null"/> while nothing is open.</summary>
    /// <remarks>ISO 32000-2 §12.8.1 and §12.7.5.5.</remarks>
    public SigningFlow? Signing => Controller.Signing;

    /// <summary>
    /// Shows the signature dialog, modal over the view's window (or as a window of its own when the view is not in one), and carries out its result: an electronic signature is placed as an
    /// annotation (undoable), a digital one is signed after <see cref="CertificateRequested"/> supplies the signer. Without a
    /// placement the user places the signature on a page after the dialog closes (a click, or a drag for the area).
    /// </summary>
    /// <param name="placement">Where the signature goes (an unsigned field), or <see langword="null"/> to place it afterwards.</param>
    /// <param name="cancellationToken">Closes the dialog, as Cancel does.</param>
    /// <returns>A task that completes when the dialog has closed and its result is carried out (or a placement started).</returns>
    /// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1.</remarks>
    public async Task ShowSignatureDialogAsync(SignaturePlacement? placement = null, CancellationToken cancellationToken = default)
    {
        if (Signing is not { } signing)
        {
            return;
        }

        var dialog = new SignatureDialog(new SignatureDialogModel(signing, placement) { CanCreateDigitalId = Options?.DigitalIdCreation == true })
        {
            ViewTheme = Controller.EffectiveTheme,
        };
        using CancellationTokenRegistration closing = cancellationToken.Register(() => dialog.Close());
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

        if (dialog.Result != SignatureDialogResult.Canceled)
        {
            await CompleteSignatureAsync(dialog.Model, dialog.Result == SignatureDialogResult.Digital).ConfigureAwait(true);
        }
        else
        {
            dialog.Model.ReleaseDigitalId();
        }
    }

    /// <summary>
    /// Signs the open document digitally and shows the signed file in its place, at the same page and zoom. A failure, such as a signer
    /// that throws or a document whose signatures permit no changes, is raised as <see cref="Error"/> and leaves the document as it was.
    /// </summary>
    /// <param name="signer">The signer; the view never sees its private key.</param>
    /// <param name="request">The field or new area, the appearance and the signature's properties.</param>
    /// <param name="cancellationToken">Cancels the signing.</param>
    /// <returns>Whether the document was signed.</returns>
    /// <remarks>ISO 32000-2 §12.8.1: the signature is a new incremental revision; the view then owns the session over the signed file.</remarks>
    public async Task<bool> SignAsync(IPdfSigner signer, SigningRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            ++_openGeneration;
            await Controller.SignAsync(signer, request, Options, cancellationToken).ConfigureAwait(true);
            return true;
        }
#pragma warning disable CA1031 // the host hears why the document was not signed
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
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

            CertificateRequestedEventArgs request = model.CreateCertificateRequest();
            CertificateRequested?.Invoke(this, request);
            if ((request.PendingSigner is { } pending ? await pending.ConfigureAwait(true) : request.Signer) is { } signer)
            {
                await SignAsync(signer, request.Request).ConfigureAwait(true);
            }
        }
#pragma warning disable CA1031 // the host hears why the signature was not placed
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
        }
        finally
        {
            model.ReleaseDigitalId();
        }
    }

    private void InitializeSigning()
    {
        Controller.SignatureFieldRequested += (_, e) =>
        {
            if (SignatureRequested is { } requested)
            {
                requested(this, e);
            }
            else
            {
                Dispatcher.UIThread.Post(() => _ = ShowSignatureDialogAsync(e.Placement, CancellationToken.None));
            }
        };
        Controller.SignaturePlaced += (_, e) =>
        {
            if (_pendingSignature is { } pending)
            {
                _pendingSignature = null;
                pending.Model.Placement = e.Placement;
                _ = CompleteSignatureAsync(pending.Model, pending.Digital);
            }
            else
            {
                SignatureRequested?.Invoke(this, e);
            }
        };
    }
}
