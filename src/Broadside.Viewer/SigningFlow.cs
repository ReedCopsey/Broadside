using System.Security.Cryptography.X509Certificates;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Images;
using Broadside.Objects;
using Broadside.Signatures;

namespace Broadside.Viewer;

/// <summary>
/// The viewer's signing flow, independent of any UI framework: an electronic signature (a drawn, typed or image signature placed
/// on the page as an annotation, undoable and saved like any edit), or a digital signature made with a certificate, into an unsigned
/// signature field or a new visible area. Each shell's signature dialog drives it.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.8.1 (digital signatures), §12.7.5.5 (signature fields), §12.5.6.13 (ink annotations, for electronic signatures)
/// and §12.8.2.2 (DocMDP: a certified document refuses what its permissions do not allow). The algorithms are the library's (ISO/TS
/// 32002), unchanged.
/// </para>
/// <para>
/// The flow never reads a certificate store and never touches a private key: the app passes an <see cref="IPdfSigner"/>,
/// such as a <see cref="PdfCertificateSigner"/> for a certificate it picked, or prepares the signature with
/// <see cref="PrepareSignature"/> when the key lives outside the process (#640). Signing writes a new incremental revision to a
/// separate stream; the shell then opens that stream as a new session at the same page and zoom.
/// </para>
/// <para>
/// Like the annotation layer, the flow is single-threaded: call it from the UI thread. <see cref="SignAsync(Stream, IPdfSigner, SigningRequest, CancellationToken)"/>
/// holds the session's edit gate (<see cref="DocumentSession.BeginEdit"/>) and signs off the UI thread; nothing else may edit the
/// document until it completes (<see cref="IsSigning"/>).
/// </para>
/// </remarks>
public sealed class SigningFlow
{
    /// <summary>The width, in default user space units, of a signature placed with a click rather than a drag.</summary>
    public const double DefaultWidth = 180;

    /// <summary>The height, in default user space units, of a signature placed with a click rather than a drag.</summary>
    public const double DefaultHeight = 60;

    /// <summary>How far, in default user space units, a placement press must travel to drag out an area instead of placing the default size.</summary>
    public const double DragThreshold = 4;

    private static readonly CosName ApName = new("AP");
    private static readonly CosName NName = new("N");
    private static readonly CosName PermsName = new("Perms");
    private static readonly CosName DocMdpName = new("DocMDP");
    private static readonly CosName ReferenceName = new("Reference");
    private static readonly CosName TransformMethodName = new("TransformMethod");
    private static readonly CosName TransformParamsName = new("TransformParams");
    private static readonly CosName PName = new("P");

    private PagePoint? _placementPress;
    private bool _signing;

    /// <summary>Initializes a new instance of the <see cref="SigningFlow"/> class.</summary>
    /// <param name="layer">The annotation layer electronic signatures are placed through.</param>
    /// <param name="history">
    /// The history placements are recorded in; <see langword="null"/> for the layer's own <see cref="AnnotationLayer.History"/>. When
    /// the layer has none, this one becomes it.
    /// </param>
    /// <exception cref="ArgumentException">The history is for another session, or the layer already records into another history.</exception>
    public SigningFlow(AnnotationLayer layer, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (history is not null)
        {
            if (layer.History is null)
            {
                layer.History = history;
            }
            else if (!ReferenceEquals(layer.History, history))
            {
                throw new ArgumentException("The layer already records its edits into another history.", nameof(history));
            }
        }

        Layer = layer;
        layer.WidgetActivated += OnWidgetActivated;
    }

    /// <summary>Raised when the fields, the permissions, <see cref="IsPlacing"/> or <see cref="IsSigning"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when the user activates an unsigned signature field (a click or Enter on its widget): open the signature dialog for it.</summary>
    public event EventHandler<SignaturePlacementEventArgs>? FieldRequested;

    /// <summary>Raised when a placement started with <see cref="BeginPlacement"/> ends: place or sign the signature there.</summary>
    public event EventHandler<SignaturePlacementEventArgs>? Placed;

    /// <summary>Gets the annotation layer.</summary>
    public AnnotationLayer Layer { get; }

    /// <summary>Gets the session.</summary>
    public DocumentSession Session => Layer.Session;

    /// <summary>Gets the history placements are recorded in, or <see langword="null"/> when the layer records nothing.</summary>
    public EditHistory? History => Layer.History;

    /// <summary>
    /// Gets or sets a callback that adjusts the options of each digital signature before it is made, such as
    /// <see cref="PdfSignatureOptions.WithTimestampClient"/> or <see cref="PdfSignatureOptions.WithSignerName"/>.
    /// </summary>
    public Action<PdfSignatureOptions>? ConfigureOptions { get; set; }

    /// <summary>Gets a value indicating whether a digital signature is being made.</summary>
    public bool IsSigning => _signing;

    /// <summary>Gets a value indicating whether the next press on a page places a signature (<see cref="BeginPlacement"/>).</summary>
    public bool IsPlacing { get; private set; }

    /// <summary>
    /// Gets the document's unsigned signature fields, in field order; those that cannot be signed are listed with
    /// <see cref="SignatureFieldItem.IsLocked"/>. Read again on each call.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.5.5 and Table 236 (the field locks of signatures already made).</remarks>
    public IReadOnlyList<SignatureFieldItem> Fields
    {
        get
        {
            PdfDocument document = Session.Document;
            if (Session.IsClosed || document.AcroForm is not { } form)
            {
                return [];
            }

            PdfSignatureField[] signatures = [.. form.TerminalFields.OfType<PdfSignatureField>()];
            PdfSignatureFieldLock[] locks = [.. signatures.Where(static signature => signature.IsSigned).Select(static signature => signature.Lock).OfType<PdfSignatureFieldLock>()];
            var items = new List<SignatureFieldItem>();
            foreach (PdfSignatureField signature in signatures)
            {
                if (signature.IsSigned)
                {
                    continue;
                }

                string name = signature.FullyQualifiedName;
                PdfWidgetAnnotation? widget = signature.Widgets.FirstOrDefault(static candidate => candidate.Page is not null) ?? (signature.Widgets.Count > 0 ? signature.Widgets[0] : null);
                int pageIndex = widget?.Page is { } page ? document.Pages.IndexOf(page) : -1;
                bool locked = signature.IsReadOnly || locks.Any(fieldLock => Locks(fieldLock, name));
                items.Add(new SignatureFieldItem(name, pageIndex, widget?.Rect ?? default, locked));
            }

            return items;
        }
    }

    /// <summary>
    /// Gets a value indicating whether an electronic signature may be placed: no certification signature or signed field lock permits
    /// less than annotations (<c>P</c> 3). A placed annotation would invalidate a signature that permits only form filling or no
    /// changes.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.8.2.2, Table 257 (<c>P</c>), and §12.7.5.5, Table 236.</remarks>
    public bool CanPlaceElectronic => !Session.IsClosed && !_signing && (LeastPermissions() ?? PdfCertificationPermissions.FormFillingAndAnnotations) >= PdfCertificationPermissions.FormFillingAndAnnotations;

    /// <summary>Gets a value indicating whether a digital signature may be made: no certification signature or signed field lock permits no changes (<c>P</c> 1).</summary>
    /// <remarks>ISO 32000-2 §12.8.2.2, Table 257, and Table 263: processors enforce the permissions.</remarks>
    public bool CanSign => !Session.IsClosed && !_signing && LeastPermissions() != PdfCertificationPermissions.NoChanges;

    /// <summary>
    /// Places a drawn signature as an ink annotation in <paramref name="area"/>, scaled to fit and centered, or a typed one as a stamp
    /// annotation showing the name in its font. One undoable step, "Add signature"; the annotation is selected and can be moved.
    /// </summary>
    /// <param name="pageIndex">The zero-based page, loaded in the layer (<see cref="AnnotationLayer.ReadPageAsync"/>).</param>
    /// <param name="area">The area in the page's default user space.</param>
    /// <param name="pad">The signature.</param>
    /// <param name="color">The ink.</param>
    /// <returns>The new annotation.</returns>
    /// <exception cref="ArgumentException">The pad is empty, or the area has no width or height.</exception>
    /// <exception cref="InvalidOperationException">The document's signatures permit no annotations (<see cref="CanPlaceElectronic"/>), or a digital signature is being made.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page is not loaded.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.13 (Table 185, <c>InkList</c>) for a drawn pad; §12.5.6.12 (stamps) and §12.5.5 (appearance streams) for a typed one.</remarks>
    public AnnotationTarget? PlaceInk(int pageIndex, PdfRectangle area, SignaturePad pad, PdfDeviceColor color)
    {
        ArgumentNullException.ThrowIfNull(pad);
        ArgumentNullException.ThrowIfNull(color);
        if (pad.IsEmpty)
        {
            throw new ArgumentException("The pad holds no signature.", nameof(pad));
        }

        area = CheckArea(area);
        RequireElectronic();
        if (pad.Text is { } text)
        {
            Fonts.PdfCanvasFont font = pad.Font!;
            return Place(pageIndex, page =>
            {
                double scale = Math.Min(area.Width / pad.Width, area.Height / pad.Height);
                double left = (area.Width - (pad.Width * scale)) / 2;
                double top = area.Height - ((area.Height - (pad.Height * scale)) / 2);
                PdfFormXObject form = Session.Document.CreateFormXObject(new PdfRectangle(0, 0, area.Width, area.Height));
                using (PdfCanvas canvas = form.CreateCanvas())
                {
                    canvas.SetFillColor(ToColor(color));
                    canvas.BeginText();
                    canvas.SetFont(font, pad.FontSize * scale);
                    canvas.MoveText(left + (pad.TextOrigin.X * scale), top - (pad.TextOrigin.Y * scale));
                    canvas.ShowText(text);
                    canvas.EndText();
                }

                return Stamp(page, area, form, text);
            });
        }

        (IReadOnlyList<IReadOnlyList<PathPoint>> strokes, double strokeScale) = pad.MapInto(area);
        PdfAnnotationOptions options = new PdfAnnotationOptions()
            .WithColor(color)
            .WithBorderWidth(Math.Max(pad.StrokeWidth * strokeScale, 0.1))
            .WithSubject("Signature");
        return Place(pageIndex, page => page.AddInkAnnotation(strokes, options));
    }

    /// <summary>Places an image signature as a stamp annotation in <paramref name="area"/>, scaled to fit and centered. One undoable step, "Add signature".</summary>
    /// <param name="pageIndex">The zero-based page, loaded in the layer.</param>
    /// <param name="area">The area in the page's default user space.</param>
    /// <param name="png">The image, a PNG file (a transparent background shows the page through).</param>
    /// <returns>The new annotation.</returns>
    /// <exception cref="ArgumentException">The area has no width or height, or the PNG cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The document's signatures permit no annotations, or a digital signature is being made.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page is not loaded.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.12 (stamps), §12.5.5 (appearance streams) and §8.9.5 (image XObjects).</remarks>
    public AnnotationTarget? PlaceImage(int pageIndex, PdfRectangle area, ReadOnlyMemory<byte> png)
    {
        area = CheckArea(area);
        RequireElectronic();
        return Place(pageIndex, page =>
        {
            PdfImage image = Session.Document.CreateImageFromPng(png.Span);
            PdfFormXObject form = Session.Document.CreateFormXObject(new PdfRectangle(0, 0, area.Width, area.Height));
            using (PdfCanvas canvas = form.CreateCanvas())
            {
                double scale = Math.Min(area.Width / image.Width, area.Height / image.Height);
                double width = image.Width * scale, height = image.Height * scale;
                canvas.DrawImage(image, (area.Width - width) / 2, (area.Height - height) / 2, width, height);
            }

            return Stamp(page, area, form, "Signature");
        });
    }

    /// <summary>
    /// Makes a digital signature and writes the signed file to <paramref name="output"/>: the document followed by a new incremental
    /// revision. The appearance shows the request's pad (a drawn one rendered to an image, a typed one as its text) or image, or
    /// the signer's name and the date when it has neither.
    /// </summary>
    /// <param name="output">Where to write the signed file; open it as the new session afterwards. It is not disposed.</param>
    /// <param name="signer">Signs the digest; a <see cref="PdfCertificateSigner"/> for a certificate the app picked.</param>
    /// <param name="request">The field or new area, the appearance and the signature's properties.</param>
    /// <param name="cancellationToken">Cancels the signing.</param>
    /// <returns>A task that completes when the signed file is written.</returns>
    /// <exception cref="ArgumentException">The request names a field the document has no unsigned signature field for.</exception>
    /// <exception cref="InvalidOperationException">
    /// The field is locked (<see cref="SignatureFieldItem.IsLocked"/>), the document's signatures permit no changes
    /// (<see cref="CanSign"/>), or a signature is already being made.
    /// </exception>
    /// <exception cref="HttpRequestException">The session reads a remote document and fetching it failed.</exception>
    /// <exception cref="IOException">The session reads a remote document that changed on the server since it was opened.</exception>
    /// <remarks>
    /// <para>
    /// ISO 32000-2 §12.8.1 and §12.8.3; through <see cref="PdfDocument.SignAsync"/>, which writes the revision and leaves the
    /// document as it was when the signer throws (the exception is rethrown: a shell reports it through its <c>Error</c> event).
    /// Validation problems of signatures already made do not block signing. An encrypted document is signed with its own encryption.
    /// The appearance's image, created before the signer is asked, stays in the document as an unreachable object if the signer
    /// fails, until a save with <see cref="PdfSaveOptions.RemoveUnreachableObjects"/>.
    /// </para>
    /// <para>
    /// A remote document, read through HTTP range requests, is fetched whole first (<see cref="PdfDocument.PrefetchAllAsync"/>, one
    /// request, while <see cref="IsSigning"/> is set), then signed as a local one: the revision is appended to the server's file, byte
    /// for byte, so its earlier signatures stay valid, and edits not saved yet are in it. <paramref name="output"/> receives the whole
    /// signed file; saving it or uploading it is the app's choice (issue #753).
    /// </para>
    /// </remarks>
    public async Task SignAsync(Stream output, IPdfSigner signer, SigningRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(request);
        if (Session.IsRemote)
        {
            await FetchRemoteAsync(request, cancellationToken).ConfigureAwait(true);
        }
        else
        {
            BeginSigning(request);
        }

        try
        {
            using (Session.BeginEdit())
            {
                PdfDocument document = Session.Document;
                if (Session.IsCooperative)
                {
                    await document.SignAsync(output, signer, CreateOptions(request), cancellationToken).ConfigureAwait(true);
                }
                else
                {
                    await Task.Run(() => document.SignAsync(output, signer, CreateOptions(request), cancellationToken), cancellationToken).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            EndSigning();
        }
    }

    /// <summary>
    /// Prepares a digital signature whose key lives outside the process (deferred signing, #640): writes the prepared file to
    /// <paramref name="output"/> and returns what the remote signer signs; finish it with
    /// <see cref="PdfDocument.CompleteSignature(Stream, PdfPreparedSignature, ReadOnlySpan{byte}, PdfTimestampClient?)"/>.
    /// </summary>
    /// <param name="output">Where to write the prepared file.</param>
    /// <param name="certificate">The signer's certificate; its private key is not needed.</param>
    /// <param name="request">The field or new area, the appearance and the signature's properties.</param>
    /// <param name="chain">The rest of the signer's chain to embed, or <see langword="null"/>.</param>
    /// <returns>The prepared signature.</returns>
    /// <exception cref="ArgumentException">The request names a field the document has no unsigned signature field for.</exception>
    /// <exception cref="InvalidOperationException">The field is locked, the document's signatures permit no changes, or a signature is being made.</exception>
    /// <exception cref="NotSupportedException">
    /// The session reads a remote document through range requests: sign it with <see cref="SignAsync(Stream, IPdfSigner, SigningRequest, CancellationToken)"/>,
    /// which fetches it first.
    /// </exception>
    /// <remarks>ISO 32000-2 §12.8.1 and §12.8.3; through <see cref="PdfDocument.PrepareSignature"/>, inside the session's edit gate.</remarks>
    public PdfPreparedSignature PrepareSignature(Stream output, X509Certificate2 certificate, SigningRequest request, IReadOnlyList<X509Certificate2>? chain = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(request);
        if (Session.IsRemote)
        {
            throw new NotSupportedException("A document read through range requests is fetched whole before it is signed: sign it with SignAsync.");
        }

        BeginSigning(request);
        try
        {
            using (Session.BeginEdit())
            {
                return Session.Document.PrepareSignature(output, certificate, chain, CreateOptions(request));
            }
        }
        finally
        {
            EndSigning();
        }
    }

    /// <summary>
    /// Starts a placement: the next press on a page (<see cref="PlacementPointerDown"/>) places the signature. A press on an unsigned
    /// signature field places it there; a drag drags out an area; a click places a <see cref="DefaultWidth"/> by <see cref="DefaultHeight"/> area centered on the point.
    /// <see cref="Placed"/> is raised when the press ends.
    /// </summary>
    public void BeginPlacement()
    {
        IsPlacing = true;
        _placementPress = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Abandons a placement.</summary>
    public void CancelPlacement()
    {
        if (!IsPlacing)
        {
            return;
        }

        IsPlacing = false;
        _placementPress = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Starts the placement press; the shell sends it before its own pointer handling while <see cref="IsPlacing"/>.</summary>
    /// <param name="point">Where the press is.</param>
    /// <returns>Whether the press is the placement's (<see cref="IsPlacing"/>).</returns>
    public bool PlacementPointerDown(in PagePoint point)
    {
        if (!IsPlacing)
        {
            return false;
        }

        _placementPress = point;
        return true;
    }

    /// <summary>Ends the placement press and raises <see cref="Placed"/>.</summary>
    /// <param name="point">Where the press ended.</param>
    /// <returns>The placement, or <see langword="null"/> when no placement press was in progress.</returns>
    public SignaturePlacement? PlacementPointerUp(in PagePoint point)
    {
        if (!IsPlacing || _placementPress is not { } press)
        {
            return null;
        }

        _placementPress = null;
        IsPlacing = false;
        SignatureFieldItem? field = null;
        PdfRectangle area;
        if (point.PageIndex == press.PageIndex && Math.Abs(point.X - press.X) >= DragThreshold && Math.Abs(point.Y - press.Y) >= DragThreshold)
        {
            area = new PdfRectangle(Math.Min(press.X, point.X), Math.Min(press.Y, point.Y), Math.Max(press.X, point.X), Math.Max(press.Y, point.Y));
        }
        else if ((field = FieldAt(press)) is { } hit)
        {
            area = hit.Rectangle;
        }
        else
        {
            const double width = DefaultWidth, height = DefaultHeight;
            area = new PdfRectangle(press.X - (width / 2), press.Y - (height / 2), press.X + (width / 2), press.Y + (height / 2));
            if (Session.TryGetPageMetrics(press.PageIndex, out PageMetrics metrics))
            {
                PdfRectangle crop = metrics.CropBox;
                double dx = Math.Max(crop.Left - area.Left, 0) + Math.Min(crop.Right - area.Right, 0);
                double dy = Math.Max(crop.Bottom - area.Bottom, 0) + Math.Min(crop.Top - area.Top, 0);
                area = new PdfRectangle(area.Left + dx, area.Bottom + dy, area.Right + dx, area.Top + dy);
            }
        }

        var placement = new SignaturePlacement(press.PageIndex, area, field?.Name);
        Changed?.Invoke(this, EventArgs.Empty);
        Placed?.Invoke(this, new SignaturePlacementEventArgs(placement, field));
        return placement;
    }

    /// <summary>The options a request signs with: the field or the new area, the appearance, the properties, then <see cref="ConfigureOptions"/>.</summary>
    internal PdfSignatureOptions CreateOptions(SigningRequest request)
    {
        PdfDocument document = Session.Document;
        var options = new PdfSignatureOptions()
            .WithFieldName(request.FieldName)
            .WithReason(request.Reason)
            .WithLocation(request.Location);
        if (request.Certify)
        {
            options.WithCertification(PdfCertificationPermissions.FormFilling);
        }

        (int pageIndex, PdfRectangle area) = request.FieldName is { } name
            ? Fields.FirstOrDefault(field => field.Name == name) is { } field ? (field.PageIndex, field.Rectangle) : (-1, default)
            : (request.PageIndex, request.Area);
        if (area.Width > 0 && area.Height > 0 && pageIndex >= 0)
        {
            var appearance = new PdfSignatureAppearance(pageIndex, area);
            if (request.Pad is { IsEmpty: false } pad)
            {
                if (pad.Text is { } text)
                {
                    appearance.WithText(text).WithFont(pad.Font);
                }
                else
                {
                    double scale = Math.Clamp(Math.Max(area.Width / pad.Width, area.Height / pad.Height) * 4, 1, 8);
                    appearance.WithImage(document.CreateImageFromPng(pad.ToPng(scale, PdfColor.FromGray(0)))).WithText(string.Empty);
                }
            }
            else if (request.Image is { } image)
            {
                appearance.WithImage(document.CreateImageFromPng(image.Span)).WithText(string.Empty);
            }

            options.WithAppearance(appearance);
        }

        ConfigureOptions?.Invoke(options);
        return options;
    }

    private static bool Locks(PdfSignatureFieldLock fieldLock, string name)
    {
        bool listed = fieldLock.FieldNames.Any(locked => name == locked || name.StartsWith(locked + ".", StringComparison.Ordinal));
        return fieldLock.Action switch
        {
            PdfSignatureFieldLockAction.All => true,
            PdfSignatureFieldLockAction.Include => listed,
            PdfSignatureFieldLockAction.Exclude => !listed,
            _ => false,
        };
    }

    private static PdfColor ToColor(PdfDeviceColor color) => color.Components switch
    {
        [double gray] => PdfColor.FromGray((float)gray),
        [double red, double green, double blue] => PdfColor.FromRgb((float)red, (float)green, (float)blue),
        [double cyan, double magenta, double yellow, double black] => PdfColor.FromCmyk((float)cyan, (float)magenta, (float)yellow, (float)black),
        _ => PdfColor.FromGray(0),
    };

    private static PdfRectangle CheckArea(PdfRectangle area)
    {
        PdfRectangle normalized = new(Math.Min(area.Left, area.Right), Math.Min(area.Bottom, area.Top), Math.Max(area.Left, area.Right), Math.Max(area.Bottom, area.Top));
        if (!double.IsFinite(normalized.Left) || !double.IsFinite(normalized.Right) || !double.IsFinite(normalized.Bottom) || !double.IsFinite(normalized.Top)
            || !(normalized.Width > 0) || !(normalized.Height > 0))
        {
            throw new ArgumentException("A signature's area has finite coordinates, a width and a height.", nameof(area));
        }

        return normalized;
    }

    private static PdfStampAnnotation Stamp(PdfPage page, PdfRectangle area, PdfFormXObject form, string contents)
    {
        PdfStampAnnotation stamp = page.AddStampAnnotation(area, "Signature", new PdfAnnotationOptions().WithContents(contents).WithSubject("Signature"));
        stamp.Dictionary[ApName] = new CosDictionary { [NName] = form.Reference! };
        return stamp;
    }

    private AnnotationTarget? Place(int pageIndex, Func<PdfPage, PdfAnnotation> create)
    {
        AnnotationTarget? placed;
        using (History?.BeginGroup("Add signature"))
        {
            placed = Layer.Add(pageIndex, create);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return placed;
    }

    private void RequireElectronic()
    {
        if (_signing)
        {
            throw new InvalidOperationException("A digital signature is being made.");
        }

        if (!CanPlaceElectronic)
        {
            throw new InvalidOperationException(
                "The document's certification signature or a signed field lock permits no new annotations (ISO 32000-2 §12.8.2.2, Table 257): a placed signature would invalidate it.");
        }
    }

    private void BeginSigning(SigningRequest request)
    {
        ThrowIfSigning();
        CheckRequest(request);
        _signing = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Begins signing a remote document (issue #753): fetches the whole file under the signing flag, so nothing else edits or signs
    /// meanwhile, then checks the request against the document, all of whose bytes are now at hand.
    /// </summary>
    private async Task FetchRemoteAsync(SigningRequest request, CancellationToken cancellationToken)
    {
        ThrowIfSigning();
        ObjectDisposedException.ThrowIf(Session.IsClosed, Session);
        _signing = true;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            await Session.Document.PrefetchAllAsync(cancellationToken).ConfigureAwait(true);
            CheckRequest(request);
        }
        catch
        {
            EndSigning();
            throw;
        }
    }

    private void ThrowIfSigning()
    {
        if (_signing)
        {
            throw new InvalidOperationException("A digital signature is already being made.");
        }
    }

    private void CheckRequest(SigningRequest request)
    {
        if (request.FieldName is { } name)
        {
            SignatureFieldItem field = Fields.FirstOrDefault(field => field.Name == name)
                ?? throw new ArgumentException($"The document has no unsigned signature field '{name}'.", nameof(request));
            if (field.IsLocked)
            {
                throw new InvalidOperationException($"The signature field '{name}' is locked: it is read-only, or a signature already made locks it (ISO 32000-2 §12.7.5.5, Table 236).");
            }
        }

        if (Session.IsClosed || LeastPermissions() == PdfCertificationPermissions.NoChanges)
        {
            throw new InvalidOperationException("The document's certification signature or a signed field lock permits no changes (ISO 32000-2 §12.8.2.2, P 1).");
        }
    }

    private void EndSigning()
    {
        _signing = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private SignatureFieldItem? FieldAt(in PagePoint point)
    {
        foreach (SignatureFieldItem field in Fields)
        {
            PdfRectangle rect = field.Rectangle;
            if (!field.IsLocked && field.PageIndex == point.PageIndex && rect.Width > 0 && rect.Height > 0
                && point.X >= rect.Left && point.X <= rect.Right && point.Y >= rect.Bottom && point.Y <= rect.Top)
            {
                return field;
            }
        }

        return null;
    }

    // Table 263: the catalog's Perms names the certification signature (DocMDP, Table 257 P, default 2); Table 236: a signed field's lock P.
    private PdfCertificationPermissions? LeastPermissions()
    {
        PdfDocument document = Session.Document;
        PdfCertificationPermissions? least = null;
        if (document.Resolve(document.Catalog.GetValueOrDefault(PermsName)) is CosDictionary perms
            && document.Resolve(perms.GetValueOrDefault(DocMdpName)) is CosDictionary certification
            && document.Resolve(certification.GetValueOrDefault(ReferenceName)) is CosArray references)
        {
            foreach (CosObject element in references)
            {
                if (document.Resolve(element) is CosDictionary reference && DocMdpName.Equals(document.Resolve(reference.GetValueOrDefault(TransformMethodName))))
                {
                    least = document.Resolve(reference.GetValueOrDefault(TransformParamsName)) is CosDictionary parameters && parameters.TryGetValue(PName, out CosObject? value)
                        ? document.Resolve(value) is CosInteger { Value: >= 1 and <= 3 } p ? (PdfCertificationPermissions)p.Value : PdfCertificationPermissions.NoChanges
                        : PdfCertificationPermissions.FormFilling;
                    break;
                }
            }
        }

        if (document.AcroForm is { } form)
        {
            foreach (PdfSignatureField field in form.TerminalFields.OfType<PdfSignatureField>())
            {
                if (field.IsSigned && field.Lock?.Permissions is int p && (least is null || p < (int)least))
                {
                    least = (PdfCertificationPermissions)p;
                }
            }
        }

        return least;
    }

    private void OnWidgetActivated(AnnotationTarget target, PdfWidgetAnnotation widget)
    {
        if (widget.Field is not PdfSignatureField { IsSigned: false } signature || FieldRequested is not { } requested)
        {
            return;
        }

        string name = signature.FullyQualifiedName;
        SignatureFieldItem? field = Fields.FirstOrDefault(item => item.Name == name);
        if (field is null)
        {
            return;
        }

        requested(this, new SignaturePlacementEventArgs(new SignaturePlacement(target.PageIndex, widget.Rect, name), field));
    }
}
