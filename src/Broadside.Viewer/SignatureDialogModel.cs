using System.Security.Cryptography.X509Certificates;
using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Signatures;

namespace Broadside.Viewer;

/// <summary>How the user gives a signature in the signature dialog: one tab each.</summary>
/// <remarks>ISO 32000-2 §12.5.6.13 (a drawn signature as ink) and §12.7.5.5 (a signature field's appearance).</remarks>
public enum SignatureInputKind
{
    /// <summary>Drawn with the pointer on a <see cref="SignaturePad"/>.</summary>
    Draw,

    /// <summary>A typed name shown in a script font.</summary>
    Type,

    /// <summary>An image of a signature (a PNG file).</summary>
    Image,
}

/// <summary>
/// The state of a shell's signature dialog, independent of any UI framework: the Draw, Type and Image tabs, what they hold, where the
/// signature goes, and the two ways to finish (<see cref="ElectronicLabel"/>, <see cref="DigitalLabel"/>). Each shell's
/// <c>SignatureDialog</c> is a view over one.
/// </summary>
/// <remarks>
/// ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1. The two buttons are labelled apart on purpose: an electronic signature is only an
/// annotation anyone can add, a digital one is made with a certificate. Single-threaded: use it from the UI thread.
/// </remarks>
public sealed class SignatureDialogModel
{
    /// <summary>The label of the button that places the signature as an annotation (an electronic signature).</summary>
    public const string ElectronicLabel = "Add signature image";

    /// <summary>The label of the button that signs the document with a certificate (a digital signature).</summary>
    public const string DigitalLabel = "Sign with certificate";

    private SignatureInputKind _kind;
    private string _typedName = string.Empty;
    private ReadOnlyMemory<byte>? _image;
    private SignaturePlacement? _placement;
    private bool _canCreateDigitalId;
    private X509Certificate2? _digitalId;

    /// <summary>Initializes a new instance of the <see cref="SignatureDialogModel"/> class.</summary>
    /// <param name="flow">The signing flow of the view's document.</param>
    /// <param name="placement">Where the signature goes (an activated field), or <see langword="null"/> to place it after the dialog.</param>
    /// <param name="padWidth">The width of the dialog's drawing area.</param>
    /// <param name="padHeight">The height of the dialog's drawing area.</param>
    public SignatureDialogModel(SigningFlow flow, SignaturePlacement? placement = null, double padWidth = 400, double padHeight = 150)
    {
        ArgumentNullException.ThrowIfNull(flow);
        Flow = flow;
        _placement = placement;
        Pad = new SignaturePad(padWidth, padHeight);
        Pad.Changed += (_, _) => OnChanged();
        DigitalIdForm.Changed += (_, _) => OnChanged();
    }

    /// <summary>Raised when the tab, what it holds or the placement changed: update the buttons.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the signing flow.</summary>
    public SigningFlow Flow { get; }

    /// <summary>Gets the drawing pad of the Draw tab.</summary>
    public SignaturePad Pad { get; }

    /// <summary>Gets or sets where the signature goes; <see langword="null"/> until the user places it.</summary>
    public SignaturePlacement? Placement
    {
        get => _placement;
        set
        {
            _placement = value;
            OnChanged();
        }
    }

    /// <summary>Gets the signature field the placement is, or <see langword="null"/>.</summary>
    public SignatureFieldItem? Field => _placement?.FieldName is { } name ? Flow.Fields.FirstOrDefault(item => item.Name == name) : null;

    /// <summary>Gets or sets the tab.</summary>
    public SignatureInputKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            OnChanged();
        }
    }

    /// <summary>Gets or sets the name of the Type tab.</summary>
    public string TypedName
    {
        get => _typedName;
        set
        {
            _typedName = value ?? string.Empty;
            OnChanged();
        }
    }

    /// <summary>
    /// Gets or sets how the Type tab's font is made in the document; <see langword="null"/> (the default) for Times Italic of the
    /// Standard 14 fonts. An app with a script font returns <c>document.EmbedTrueTypeFont(bytes)</c>.
    /// </summary>
    public Func<PdfDocument, PdfCanvasFont>? TypedFont { get; set; }

    /// <summary>Gets or sets the PNG of the Image tab, or <see langword="null"/>.</summary>
    public ReadOnlyMemory<byte>? Image
    {
        get => _image;
        set
        {
            _image = value;
            OnChanged();
        }
    }

    /// <summary>Gets or sets the reason a digital signature records, or <see langword="null"/>.</summary>
    public string? Reason { get; set; }

    /// <summary>Gets or sets where a digital signature records it was made, or <see langword="null"/>.</summary>
    public string? Location { get; set; }

    /// <summary>Gets or sets the ink of a drawn or typed electronic signature (dark blue by default).</summary>
    public PdfDeviceColor Color { get; set; } = new(0, 0, 0.45);

    /// <summary>
    /// Gets or sets a value indicating whether the dialog offers its "create digital ID" form (<see cref="DigitalIdForm"/>). A view sets
    /// it from <see cref="ViewerOptions.DigitalIdCreation"/>; it stays <see langword="false"/> where <see cref="DigitalIdDialogModel.IsSupported"/> is not.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.3.3. Off by default: the app opts in.</remarks>
    public bool CanCreateDigitalId
    {
        get => _canCreateDigitalId;
        set
        {
            _canCreateDigitalId = value && DigitalIdDialogModel.IsSupported;
            OnChanged();
        }
    }

    /// <summary>Gets the state of the "create digital ID" form.</summary>
    public DigitalIdDialogModel DigitalIdForm { get; } = new();

    /// <summary>
    /// Gets the digital ID the user created in the dialog (<see cref="CreateDigitalIdAsync"/>), or <see langword="null"/>. The dialog
    /// model owns it: <see cref="ReleaseDigitalId"/> disposes it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.3.3.</remarks>
    public X509Certificate2? DigitalId => _digitalId;

        /// <summary>Gets a value indicating whether the current tab holds a signature.</summary>
    public bool HasSignature => _kind switch
    {
        SignatureInputKind.Draw => !Pad.IsEmpty,
        SignatureInputKind.Type => !string.IsNullOrWhiteSpace(_typedName),
        _ => _image is not null,
    };

    /// <summary>Gets a value indicating whether <see cref="ElectronicLabel"/> is enabled: a signature, and a document that permits annotations.</summary>
    public bool CanAddElectronic => HasSignature && Flow.CanPlaceElectronic;

    /// <summary>
    /// Gets a value indicating whether <see cref="DigitalLabel"/> is enabled: the document permits another signature and the field is
    /// not locked. A remote document is fetched whole when it is signed (issue #753).
    /// </summary>
    public bool CanSignDigitally => Flow.CanSign && Field is not { IsLocked: true };

    /// <summary>Clears the current tab.</summary>
    public void Clear()
    {
        switch (_kind)
        {
            case SignatureInputKind.Draw:
                Pad.Clear();
                break;
            case SignatureInputKind.Type:
                TypedName = string.Empty;
                break;
            default:
                Image = null;
                break;
        }
    }

    /// <summary>Places the current tab's signature at <see cref="Placement"/> as an annotation (<see cref="SigningFlow.PlaceInk"/>, <see cref="SigningFlow.PlaceImage"/>).</summary>
    /// <returns>The new annotation.</returns>
    /// <exception cref="InvalidOperationException">There is no placement or no signature, or the document permits no annotations.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The placement's page is not loaded in the layer.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.13 and §12.5.6.12.</remarks>
    public AnnotationTarget? AddElectronic()
    {
        SignaturePlacement placement = _placement ?? throw new InvalidOperationException("The signature has not been placed.");
        if (!HasSignature)
        {
            throw new InvalidOperationException("The dialog holds no signature.");
        }

        return _kind == SignatureInputKind.Image
            ? Flow.PlaceImage(placement.PageIndex, placement.Area, _image!.Value)
            : Flow.PlaceInk(placement.PageIndex, placement.Area, CreatePad(), Color);
    }

    /// <summary>The request a digital signature is made with: the placement, the current tab's signature (if any), the reason and location.</summary>
    /// <returns>The request; an invisible signature when there is no placement.</returns>
    /// <remarks>ISO 32000-2 §12.8.1 and §12.7.5.5.</remarks>
    public SigningRequest CreateRequest()
    {
        SignaturePad? pad = HasSignature && _kind != SignatureInputKind.Image ? CreatePad() : null;
        ReadOnlyMemory<byte>? image = HasSignature && _kind == SignatureInputKind.Image ? _image : null;
        return _placement is { } placement
            ? new SigningRequest(placement.FieldName, placement.PageIndex, placement.Area, pad, image, Reason, Location)
            : new SigningRequest(null, 0, default, null, null, Reason, Location);
    }

    /// <summary>
    /// Creates a self-signed digital ID from <see cref="DigitalIdForm"/>, writes it to <paramref name="output"/> as a password-protected
    /// PKCS #12 file (<see cref="DigitalIdDialogModel.CreateAsync"/>) and keeps it as <see cref="DigitalId"/>, which the next digital
    /// signature offers as its signer (<see cref="CreateCertificateRequest"/>). An ID created before is disposed.
    /// </summary>
    /// <param name="output">The file the user picked; it is not closed.</param>
    /// <param name="cancellationToken">Cancels before the key is generated.</param>
    /// <returns>The new ID.</returns>
    /// <exception cref="InvalidOperationException">The dialog does not offer the form (<see cref="CanCreateDigitalId"/>), or the form has a problem.</exception>
    /// <remarks>ISO 32000-2 §12.8.3.3; RFC 7292.</remarks>
    public async Task<X509Certificate2> CreateDigitalIdAsync(Stream output, CancellationToken cancellationToken = default)
    {
        if (!_canCreateDigitalId)
        {
            throw new InvalidOperationException("The dialog does not offer creating a digital ID (CanCreateDigitalId).");
        }

        X509Certificate2 id = await DigitalIdForm.CreateAsync(output, cancellationToken).ConfigureAwait(true);
        _digitalId?.Dispose();
        _digitalId = id;
        OnChanged();
        return id;
    }

    /// <summary>
    /// The arguments of the view's <c>CertificateRequested</c> event for a digital signature: <see cref="CreateRequest"/>, and as its
    /// signer a <see cref="PdfCertificateSigner"/> over <see cref="DigitalId"/> when the user created one, which the app may replace or
    /// clear to cancel.
    /// </summary>
    /// <returns>The arguments.</returns>
    /// <remarks>ISO 32000-2 §12.8.1.</remarks>
    public CertificateRequestedEventArgs CreateCertificateRequest() =>
        new(CreateRequest()) { Signer = _digitalId is { } id ? new PdfCertificateSigner(id) : null };

    /// <summary>Disposes <see cref="DigitalId"/> and forgets it, with the form's passwords: a view calls it once the dialog's result is carried out.</summary>
    public void ReleaseDigitalId()
    {
        DigitalIdForm.ClearPasswords();
        if (_digitalId is { } id)
        {
            _digitalId = null;
            id.Dispose();
            OnChanged();
        }
    }

        private SignaturePad CreatePad()
    {
        if (_kind != SignatureInputKind.Type)
        {
            return Pad;
        }

        PdfCanvasFont font;
        using (Flow.Session.BeginEdit())
        {
            PdfDocument document = Flow.Session.Document;
            font = TypedFont?.Invoke(document) ?? document.GetStandard14Font(Standard14Font.TimesItalic);
        }

        return SignaturePad.FromText(_typedName.Trim(), font, Pad.Width, Pad.Height);
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// A digital signature is about to be made: supply the signer, as an <see cref="IPdfSigner"/> the app built from a certificate it picked
/// (<see cref="PdfCertificateSigner"/>), or leave it unset to cancel. The viewer never reads a certificate store.
/// </summary>
/// <remarks>ISO 32000-2 §12.8.1.</remarks>
public sealed class CertificateRequestedEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="CertificateRequestedEventArgs"/> class.</summary>
    /// <param name="request">What is about to be signed.</param>
    public CertificateRequestedEventArgs(SigningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Request = request;
    }

    /// <summary>Gets or sets what is signed; the app may change the reason or location.</summary>
    public SigningRequest Request { get; set; }

    /// <summary>Gets or sets the signer, or <see langword="null"/> to cancel.</summary>
    public IPdfSigner? Signer { get; set; }

    /// <summary>Gets or sets the signer when the app asks the user asynchronously (a certificate picker); it wins over <see cref="Signer"/>.</summary>
    public Task<IPdfSigner?>? PendingSigner { get; set; }
}
